// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

using GoldBull.Ssh.Server.Authority;
using GoldBull.Ssh.Server.Authorization;
using GoldBull.Ssh.Server.Separation.Protocol;

namespace GoldBull.Ssh.Server.Separation.Remote;

// Sessions: the monitor runs the program and this carries what it reads and writes between it and the client's channel.
// Specification: RFC 4254 sections 5.2, 5.3, 6.5 and 6.10.
internal sealed partial class SshRemoteAuthority
{
	private const int PUMP_BUFFER = 32 * 1024;

	private readonly ConcurrentQueue<uint> _opened = new();
	private readonly ConcurrentDictionary<uint, Session> _sessions = new();

	// The identifier of a session's channel, for what is asked about the channel.
	private readonly ConcurrentDictionary<ISshChannel, TaskCompletionSource<uint>> _channels = new();

	/// <summary>Has the monitor judge and open a session, ahead of <see cref="OpenSession"/>, which cannot wait.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes once the session is there.</returns>
	/// <exception cref="SshChannelOpenException">Thrown when the monitor refuses it.</exception>
	public async ValueTask PrepareSessionAsync(CancellationToken cancellationToken = default)
	{
		if (await AskAsync(new SshMonitorOpenSession(), cancellationToken).ConfigureAwait(false) is not SshMonitorOpened opened)
		{
			throw new SshChannelOpenException("Authorization refused the channel.")
			{
				FailureReason = SshChannelOpenFailureReason.AdministrativelyProhibited,
			};
		}

		_opened.Enqueue(opened.Id);
	}

	/// <summary>Says which channel a session is served on.</summary>
	/// <param name="channel">The channel.</param>
	/// <param name="program">The session.</param>
	public void Bind(ISshChannel channel, SshAuthorityProgramId program)
	{
		ArgumentNullException.ThrowIfNull(channel);
		_ = _channels.GetOrAdd(channel, static _ => Binding()).TrySetResult(program.Value);
		_ = channel.Closed.ContinueWith(
			_ => _channels.TryRemove(channel, out TaskCompletionSource<uint>? _),
			CancellationToken.None,
			TaskContinuationOptions.ExecuteSynchronously,
			TaskScheduler.Default);
	}

	/// <inheritdoc />
	public SshAuthorityProgramId OpenSession(ISshChannel? io) =>
		io is null && _opened.TryDequeue(out uint id) && _streams.TryGetValue(id, out SshRemoteStream? stream)
			? Keep(id, new Session(stream))
			: throw new NotSupportedException("A session that can outlive its connection cannot be served by a separated server.");

	/// <inheritdoc />
	public async ValueTask<bool> RequestAsync(
		SshAuthorityProgramId program,
		ISshChannel channel,
		SshRequest request,
		CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(channel);
		Session session = Find(program);

		// What is longer than the channel to the monitor takes is refused here.
		if (request.Data.Length > SshMonitorMaximum.REQUEST_DATA || request.Name.Length > SshMonitorMaximum.NAME)
		{
			return false;
		}

		// The monitor takes the requests of a session one at a time.
		await session.Requests.WaitAsync(cancellationToken).ConfigureAwait(false);

		try
		{
			session.Channel = channel;
			SshMonitorSessionRequest asked = new()
			{
				SessionId = program.Value,
				RequestName = request.Name,
				WantReply = request.WantReply,
				Data = request.Data.ToArray(),
			};
			bool done = await AskAsync(asked, cancellationToken).ConfigureAwait(false) is SshMonitorDone;

			if (done && !session.Started
				&& request.Name is SshSessionRequestNames.EXEC or SshSessionRequestNames.SHELL or SshSessionRequestNames.SUBSYSTEM)
			{
				session.Started = true;
				_ = SendInputAsync(session, channel);
			}

			return done;
		}
		finally
		{
			_ = session.Requests.Release();
		}
	}

	/// <inheritdoc />
	public bool HasProgram(SshAuthorityProgramId program) =>
		_sessions.TryGetValue(program.Value, out Session? session) && session is { Started: true, Ended: false };

	/// <inheritdoc />
	public bool Seal(SshAuthorityProgramId program) => _sessions.TryGetValue(program.Value, out Session? session) && session.Started;

	/// <inheritdoc />
	public async ValueTask<SshSessionExit?> WaitForExitAsync(SshAuthorityProgramId program, Task abandoned)
	{
		ArgumentNullException.ThrowIfNull(abandoned);
		Session session = Find(program);
		ISshChannel channel = session.Channel ?? throw new InvalidOperationException("The session has no program.");
		Task output = SendOutputAsync(session, channel);
		TaskCompletionSource<SshMonitorSessionExit?> ended = _exits.GetOrAdd(program.Value, static _ => Exit());

		// What the program wrote is on the channel before its end is told.
		Task both = Task.WhenAll(output, ended.Task);

		if (await Task.WhenAny(both, abandoned).ConfigureAwait(false) != both)
		{
			await session.Ending.CancelAsync().ConfigureAwait(false);

			return null;
		}

		session.Ended = true;

		return await ended.Task.ConfigureAwait(false) is { } exit
			? new SshSessionExit
			{
				ExitStatus = exit.HasExitStatus ? exit.ExitStatus : null,
				SignalName = exit.SignalName.Length > 0 ? exit.SignalName : null,
				CoreDumped = exit.CoreDumped,
				ErrorMessage = exit.ErrorMessage,
			}
			: null;
	}

	/// <inheritdoc />
	public async ValueTask EndAsync(SshAuthorityProgramId program)
	{
		if (_sessions.TryGetValue(program.Value, out Session? session))
		{
			await session.Ending.CancelAsync().ConfigureAwait(false);
			// The monitor ends the program once the stream is closed.
			await session.Stream.CloseAsync().ConfigureAwait(false);
		}
	}

	/// <inheritdoc />
	public void CloseSession(SshAuthorityProgramId program)
	{
		if (_sessions.TryRemove(program.Value, out Session? session))
		{
			_ = _exits.TryRemove(program.Value, out TaskCompletionSource<SshMonitorSessionExit?>? _);
			_ = _streams.TryRemove(program.Value, out SshRemoteStream? _);
			session.Ending.Cancel();
			// Not waited for by a caller that cannot wait.
			_ = session.Stream.CloseAsync().AsTask();
		}
	}

	/// <inheritdoc />
	public ValueTask<SshSessionAttachDecision> AuthorizeAttachAsync(
		ISshServerProgramAuthority holder,
		SshAuthorityProgramId program,
		ISshConnection connection,
		CancellationToken cancellationToken = default) => ValueTask.FromResult(SshSessionAttachDecision.Unavailable);

	/// <inheritdoc />
	public SshAuthorityProgramId Attach(ISshServerProgramAuthority holder, SshAuthorityProgramId program) =>
		throw new NotSupportedException("A separated server holds no session that can be attached.");

	private static TaskCompletionSource<uint> Binding() => new(TaskCreationOptions.RunContinuationsAsynchronously);

	private static TaskCompletionSource<SshMonitorSessionExit?> Exit() => new(TaskCreationOptions.RunContinuationsAsynchronously);

	private SshAuthorityProgramId Keep(uint id, Session session)
	{
		_sessions[id] = session;
		// Before anything is asked of it, so that an end that comes early is not lost.
		_ = _exits.GetOrAdd(id, static _ => Exit());

		return new SshAuthorityProgramId(id);
	}

	private Session Find(SshAuthorityProgramId program) =>
		_sessions.TryGetValue(program.Value, out Session? session) ? session : throw new InvalidOperationException("No such session.");

	// The client's data to the program, until the client says it sends no more or the session ends.
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Nothing observes this task; a side that breaks ends its own direction.")]
	private static async Task SendInputAsync(Session session, ISshChannel channel)
	{
		byte[] buffer = ArrayPool<byte>.Shared.Rent(PUMP_BUFFER);

		try
		{
			CancellationToken ending = session.Token;
			int read;

			while ((read = await channel.Stream.ReadAsync(buffer.AsMemory(0, PUMP_BUFFER), ending).ConfigureAwait(false)) > 0)
			{
				await session.Stream.WriteAsync(buffer.AsMemory(0, read), ending).ConfigureAwait(false);
			}

			await session.Stream.CompleteWritesAsync(ending).ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			// The channel or the program is gone.
		}
		finally
		{
			CryptographicOperations.ZeroMemory(buffer);
			ArrayPool<byte>.Shared.Return(buffer);
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A channel that is gone takes no more output.")]
	private static async Task SendOutputAsync(Session session, ISshChannel channel)
	{
		byte[] buffer = ArrayPool<byte>.Shared.Rent(PUMP_BUFFER);

		try
		{
			CancellationToken ending = session.Token;
			Stream error = channel.GetExtendedDataStream(SshExtendedDataTypes.STANDARD_ERROR);

			while (true)
			{
				(int count, SshMonitorDataKind kind) = await session.Stream.ReadAsync(buffer.AsMemory(0, PUMP_BUFFER), ending).ConfigureAwait(false);

				if (count == 0)
				{
					return;
				}

				Stream target = kind == SshMonitorDataKind.Error ? error : channel.Stream;
				await target.WriteAsync(buffer.AsMemory(0, count), ending).ConfigureAwait(false);
				await target.FlushAsync(ending).ConfigureAwait(false);
			}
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

	// Its token source has no timer, so it is left to the collector with the session.
	private sealed class Session
	{
		public Session(SshRemoteStream stream)
		{
			Stream = stream;
			Token = Ending.Token;
		}

		public SshRemoteStream Stream { get; }

		public CancellationTokenSource Ending { get; } = new();

		public CancellationToken Token { get; }

		public SemaphoreSlim Requests { get; } = new(1, 1);

		public ISshChannel? Channel { get; set; }

		public bool Started { get; set; }

		public bool Ended { get; set; }
	}
}
