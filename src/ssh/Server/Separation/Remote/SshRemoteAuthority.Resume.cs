// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

using GoldBull.Ssh.Server.Hosting;
using GoldBull.Ssh.Server.Separation.Protocol;

namespace GoldBull.Ssh.Server.Separation.Remote;

// The client's channel of a session that the monitor keeps: its requests are asked of the monitor, and its bytes go to and
// from the monitor's stream.
// Specification: RFC 4254 sections 5.2, 6.5 and 6.10.
internal sealed partial class SshRemoteAuthority
{
	public ValueTask<SshMonitorMessage> AskOfResumeAsync(SshMonitorMessage request, CancellationToken cancellationToken) =>
		AskDecisionAsync(request, cancellationToken);

	/// <summary>Has the monitor hold the sessions of this connection, whose transport is lost.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes once the monitor knows.</returns>
	public async ValueTask ReportLossAsync(CancellationToken cancellationToken = default) =>
		_ = await AskAsync(new SshMonitorTransportLost(), cancellationToken).ConfigureAwait(false);

	/// <summary>Accepts the client's channel and serves it until it has closed.</summary>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Its token source has no timer.")]
	public async ValueTask ServeResumableAsync(
		SshServerConnection server,
		ISshChannelOpenRequest client,
		uint id,
		ReadOnlyMemory<byte> confirmation,
		uint window,
		bool attached,
		CancellationToken cancellationToken)
	{
		if (!_streams.TryGetValue(id, out SshRemoteStream? stream))
		{
			throw new SshChannelOpenException("The session cannot be served now.");
		}

		TaskCompletionSource<SshMonitorSessionExit?> exit = _exits.GetOrAdd(id, static _ => Exit());
		SemaphoreSlim asking = new(1, 1);
		IReadOnlyList<ISshChannelRequestHandler> handlers =
		[
			.. ResumableRequests(server, attached).Select(name => new ResumableRequest(this, id, name, asking)),
		];
		ISshChannel? channel = null;

		try
		{
			channel = await client.AcceptAsync(
				new SshChannelOptions
				{
					Data = confirmation,
					// Less what may be on its way to the monitor, so that the client is never further ahead than it keeps.
					WindowSize = window - SshMonitorMaximum.ACKNOWLEDGED,
					RequestHandlers = handlers,
					IsSession = true,
					IsProgramRunning = attached,
				},
				cancellationToken).ConfigureAwait(false);
		}
		finally
		{
			// A connection that was lost says so by itself, and the session is then held.
			if (channel is null && client.Connection is not ISshDroppableConnection { IsEnded: true })
			{
				await CloseStreamAsync(id).ConfigureAwait(false);
			}
		}

		Bind(channel, new(id));

		using CancellationTokenSource gone = new();
		Task input = CarryInputAsync(channel, stream, gone.Token);
		Task output = CarryOutputAsync(channel, stream, exit.Task, gone.Token);

		await channel.Closed.ConfigureAwait(false);
		await gone.CancelAsync().ConfigureAwait(false);

		// A channel that the client or the monitor closed ends its stream; a connection that ended says so by itself.
		if (channel.Connection is not ISshDroppableConnection { IsEnded: true })
		{
			await CloseStreamAsync(id).ConfigureAwait(false);
		}

		await Task.WhenAll(input, output).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
		_ = _exits.TryRemove(id, out TaskCompletionSource<SshMonitorSessionExit?>? _);
	}

	// What the monitor takes on a session, less what a consumer handles in this process.
	private static IEnumerable<string> ResumableRequests(SshServerConnection server, bool attached)
	{
		string[] running = [SshSessionRequestNames.WINDOW_CHANGE, SshSessionRequestNames.SIGNAL, SshSessionRequestNames.BREAK];
		IEnumerable<string> names = running;

		if (!attached)
		{
			List<string> starting = [.. running, SshSessionRequestNames.PSEUDO_TERMINAL, SshSessionRequestNames.ENVIRONMENT];

			if (server.Settings.RunsCommands)
			{
				starting.Add(SshSessionRequestNames.EXEC);
			}

			if (server.Settings.RunsShell)
			{
				starting.Add(SshSessionRequestNames.SHELL);
			}

			names = starting;
		}

		return names.Where(name => !server.Settings.ChannelRequestHandlers.Any(
			handler => handler.ChannelType == SshChannelTypes.SESSION && handler.RequestName == name));
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A side that breaks ends its own direction.")]
	private static async Task CarryInputAsync(ISshChannel channel, SshRemoteStream stream, CancellationToken cancellationToken)
	{
		byte[] buffer = ArrayPool<byte>.Shared.Rent(PUMP_BUFFER);

		try
		{
			int read;

			while ((read = await channel.Stream.ReadAsync(buffer.AsMemory(0, SshMonitorMaximum.ACKNOWLEDGED), cancellationToken).ConfigureAwait(false)) > 0)
			{
				await stream.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
			}

			// The end of the input of a connection that was lost is not the client's.
			if (channel.Connection is not ISshDroppableConnection { IsEnded: true })
			{
				await stream.CompleteWritesAsync(cancellationToken).ConfigureAwait(false);
			}
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			// The channel or the session is gone.
		}
		finally
		{
			CryptographicOperations.ZeroMemory(buffer);
			ArrayPool<byte>.Shared.Return(buffer);
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A channel that is gone takes no more output.")]
	private static async Task CarryOutputAsync(
		ISshChannel channel,
		SshRemoteStream stream,
		Task<SshMonitorSessionExit?> exiting,
		CancellationToken cancellationToken)
	{
		byte[] buffer = ArrayPool<byte>.Shared.Rent(PUMP_BUFFER);
		Task reported = ReportExitAsync(channel, exiting, cancellationToken);

		try
		{
			while (true)
			{
				(int count, SshMonitorDataKind _) = await stream.ReadAsync(buffer.AsMemory(0, PUMP_BUFFER), cancellationToken).ConfigureAwait(false);

				if (count == 0)
				{
					break;
				}

				await channel.Stream.WriteAsync(buffer.AsMemory(0, count), cancellationToken).ConfigureAwait(false);
				await channel.Stream.FlushAsync(cancellationToken).ConfigureAwait(false);
				await stream.AcknowledgeAsync(count, cancellationToken).ConfigureAwait(false);
			}

			await channel.CompleteWritesAsync(cancellationToken).ConfigureAwait(false);
			await stream.Ended.WaitAsync(cancellationToken).ConfigureAwait(false);
			// How the program ended goes out before the channel closes.
			await reported.ConfigureAwait(false);
			await channel.DisposeAsync().ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			// There is nobody left to write to.
		}
		finally
		{
			CryptographicOperations.ZeroMemory(buffer);
			ArrayPool<byte>.Shared.Return(buffer);
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A channel that is gone takes no report.")]
	private static async Task ReportExitAsync(ISshChannel channel, Task<SshMonitorSessionExit?> exiting, CancellationToken cancellationToken)
	{
		try
		{
			if (await exiting.WaitAsync(cancellationToken).ConfigureAwait(false) is { } exit)
			{
				_ = await channel.SendRequestAsync(SshSessionRequests.Exit(Ended(exit)), cancellationToken).ConfigureAwait(false);
			}
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			// The channel went first.
		}
	}

	private static SshSessionExit Ended(SshMonitorSessionExit exit) => new()
	{
		ExitStatus = exit.HasExitStatus ? exit.ExitStatus : null,
		SignalName = exit.SignalName.Length > 0 ? exit.SignalName : null,
		CoreDumped = exit.CoreDumped,
		ErrorMessage = exit.ErrorMessage,
	};

	// One request of a session the monitor keeps; the monitor takes them one at a time.
	private sealed class ResumableRequest(SshRemoteAuthority owner, uint id, string requestName, SemaphoreSlim asking) : ISshChannelRequestHandler
	{
		public string ChannelType => SshChannelTypes.SESSION;

		public string RequestName => requestName;

		public async ValueTask<bool> HandleAsync(ISshChannel channel, SshRequest request, CancellationToken cancellationToken = default)
		{
			if (request.Data.Length > SshMonitorMaximum.REQUEST_DATA)
			{
				return false;
			}

			await asking.WaitAsync(cancellationToken).ConfigureAwait(false);

			try
			{
				SshMonitorSessionRequest asked = new()
				{
					SessionId = id,
					RequestName = request.Name,
					WantReply = request.WantReply,
					Data = request.Data.ToArray(),
				};

				return await owner.AskDecisionAsync(asked, cancellationToken).ConfigureAwait(false) is SshMonitorDone;
			}
			finally
			{
				_ = asking.Release();
			}
		}
	}
}
