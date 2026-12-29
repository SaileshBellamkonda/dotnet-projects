// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.InteropServices;
using System.Security.Cryptography;

using GoldBull.Ssh.Protocol.Packets;
using GoldBull.Ssh.Server.Handlers;
using GoldBull.Ssh.Server.Separation.Protocol;

namespace GoldBull.Ssh.Server.Separation.Dispatch;

// Session resume: the keeper of the sessions runs here, over an open request that stands for the channel the network
// process is about to accept. The secrets, the logins, the counts and what is sent again stay in this process.
// Specification: RFC 4254 sections 5.1 and 5.2.
internal sealed partial class SshMonitorDispatcher
{
	private async ValueTask OpenResumableAsync(SshMonitorResumableOpen request, CancellationToken cancellationToken)
	{
		uint size = request.ReplaySize;

		await ResumeAsync(
			request.Correlation,
			(keeper, open) => keeper.StartAsync(open, size, cancellationToken),
			(id, data, _) =>
			{
				// The reply holds the copy that is sent, and is erased once it is.
				SshMonitorResumable reply = new() { SessionId = id, Secret = new SshDataReader(data.Span).ReadString().ToArray() };
				Erase(data);

				return reply;
			},
			erase: null,
			cancellationToken).ConfigureAwait(false);
	}

	private async ValueTask AttachAsync(SshMonitorAttach request, CancellationToken cancellationToken)
	{
		// The message is erased once it is dispatched.
		SshServerResumeAttach attach = new()
		{
			Secrets = [.. request.Secrets.Select(static secret => (ReadOnlyMemory<byte>)secret.ToArray())],
			NextSecret = request.NextSecret.ToArray(),
			ClientRead = request.ClientRead,
		};

		await ResumeAsync(
			request.Correlation,
			(keeper, open) => keeper.AttachAsync(open, attach, cancellationToken),
			(id, data, window) => new SshMonitorAttached { SessionId = id, Accepted = new SshDataReader(data.Span).ReadUInt64(), ReplaySize = window },
			() =>
			{
				foreach (ReadOnlyMemory<byte> secret in attach.Secrets)
				{
					Erase(secret);
				}

				Erase(attach.NextSecret);
			},
			cancellationToken).ConfigureAwait(false);
	}

	private static void Erase(ReadOnlyMemory<byte> secret)
	{
		if (MemoryMarshal.TryGetArray(secret, out ArraySegment<byte> array))
		{
			CryptographicOperations.ZeroMemory(array);
		}
	}

	// The keeper runs as long as the session is on this connection; it answers when it accepts the channel.
	private async ValueTask ResumeAsync(
		uint correlation,
		Func<ISshServerResumeStore, ISshServerSessionOpenRequest, ValueTask> serve,
		Func<uint, ReadOnlyMemory<byte>, uint, SshMonitorMessage> accepted,
		Action? erase,
		CancellationToken cancellationToken)
	{
		if (_host is not { } host || host.Settings.ResumeStore is not { } keeper)
		{
			erase?.Invoke();
			await RefuseAsync(correlation, SshMonitorRefusal.Unsupported, cancellationToken).ConfigureAwait(false);
		}
		else if (host.Draining || Interlocked.Increment(ref _pending) > MAXIMUM_PENDING)
		{
			erase?.Invoke();
			await RefuseAsync(correlation, SshMonitorRefusal.Shortage, cancellationToken).ConfigureAwait(false);
		}
		else
		{
			// The keeper has read the secrets by the time it accepts, and runs on for as long as the session is here.
			ResumeOpen open = new(this, host, correlation, (id, data, window) =>
			{
				erase?.Invoke();

				return accepted(id, data, window);
			});
			Track(ServeResumeAsync(open, () => serve(keeper, new SshServerSessionOpen(host, open)), erase, cancellationToken));
		}
	}

	[System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "What a plug-in throws refuses the request.")]
	private async Task ServeResumeAsync(ResumeOpen open, Func<ValueTask> serve, Action? erase, CancellationToken cancellationToken)
	{
		// The read loop goes on.
		await Task.Yield();
		SshMonitorRefused refusal = Refused(SshMonitorRefusal.Failed);

		try
		{
			await serve().ConfigureAwait(false);
		}
		catch (SshChannelOpenException exception)
		{
			refusal = new SshMonitorRefused
			{
				Reason = exception.FailureReason switch
				{
					SshChannelOpenFailureReason.AdministrativelyProhibited => SshMonitorRefusal.Denied,
					SshChannelOpenFailureReason.ResourceShortage => SshMonitorRefusal.Shortage,
					SshChannelOpenFailureReason.ConnectFailed => SshMonitorRefusal.Unreachable,
					_ => SshMonitorRefusal.Failed,
				},
				Description = Cut(exception.Message, SshMonitorMaximum.TEXT / 4),
			};
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			if (!cancellationToken.IsCancellationRequested && _host is { } host)
			{
				SshServerLog.ProgramFailed(host.Settings.Logger, SshServerTelemetry.ErrorType(exception));
			}
		}
		finally
		{
			// What a refused open offered is erased as well.
			erase?.Invoke();
		}

		if (open.Answered)
		{
			return;
		}

		_ = Interlocked.Decrement(ref _pending);
		refusal.Correlation = open.Correlation;

		try
		{
			await SendAsync(refusal, cancellationToken).ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is IOException or OperationCanceledException)
		{
			// The connection is ending.
		}
	}

	private static async Task<(SshMonitorMessage Reply, Action? Sent)> AskHandlerAsync(Held held, SshRequest request, CancellationToken cancellationToken)
	{
		ISshChannelRequestHandler? handler = held.Handlers?.FirstOrDefault(candidate => candidate.RequestName == request.Name);
		bool done = false;

		try
		{
			done = handler is not null && await handler.HandleAsync(held.Channel, request, cancellationToken).ConfigureAwait(false);
		}
		finally
		{
			held.Asking = false;
		}

		Action? sent = handler is ISshChannelRequestReplyHandler replying ? () => replying.Replied(held.Channel, request, done) : null;

		return (done ? new SshMonitorDone() : Refused(SshMonitorRefusal.Denied), sent);
	}

	// The network process has given the client's channel up without it being closed by anyone.
	private ValueTask DropAsync()
	{
		Left = true;
		// Before the channel closes, so that the process has no word left to tell the client.
		Kill?.Invoke();
		_host?.NetworkLost();
		_host?.NetworkEnded(keepLoss: true);
		_states.Abandon();
		_authority.Close();

		try
		{
			return new ValueTask(_ending.CancelAsync());
		}
		catch (ObjectDisposedException)
		{
			// The dispatcher has finished, so there is nothing left to stop.
			return ValueTask.CompletedTask;
		}
	}

	/// <summary>The open of a session channel that the network process asks about.</summary>
	/// <remarks>Specification: RFC 4254 sections 5.1 and 5.2.</remarks>
	private sealed class ResumeOpen(
		SshMonitorDispatcher owner,
		SshServerConnection host,
		uint correlation,
		Func<uint, ReadOnlyMemory<byte>, uint, SshMonitorMessage> accepted) : ISshChannelOpenRequest
	{
		public uint Correlation => correlation;

		public bool Answered { get; private set; }

		public ISshConnection Connection => owner._connection;

		public string ChannelType => SshChannelTypes.SESSION;

		public ReadOnlyMemory<byte> Data => ReadOnlyMemory<byte>.Empty;

		public async ValueTask<ISshChannel> AcceptAsync(SshChannelOptions? options = null, CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(options);

			if (!await host.Audit.RecordAsync(SshAuditEventTypes.CHANNEL, SshAuditOutcome.Success, target: SshChannelTypes.SESSION, cancellationToken: cancellationToken)
				.ConfigureAwait(false)
				|| owner.AddStream(SshChannelTypes.SESSION, program: null, acknowledged: true) is not { } held)
			{
				throw new SshChannelOpenException("No further session can be served.")
				{
					FailureReason = SshChannelOpenFailureReason.ResourceShortage,
				};
			}

			held.Handlers = options.RequestHandlers;
			SshMonitorMessage reply = accepted(held.Channel.Id, options.Data, options.WindowSize ?? 0);
			reply.Correlation = correlation;
			host.ChannelOpened(SshChannelTypes.SESSION);
			_ = held.Channel.Closed.ContinueWith(
				_ => host.ChannelClosed(SshChannelTypes.SESSION),
				CancellationToken.None,
				TaskContinuationOptions.ExecuteSynchronously,
				TaskScheduler.Default);
			_ = Interlocked.Decrement(ref owner._pending);
			Answered = true;
			await owner.SendAsync(reply, cancellationToken).ConfigureAwait(false);

			return held.Channel;
		}
	}
}
