// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Server.Authority;
using GoldBull.Ssh.Server.Separation.Protocol;

namespace GoldBull.Ssh.Server.Separation.Dispatch;

// The streams of a logged in connection: sessions and forwarded connections under one series of identifiers, their data
// and credit, and the requests that are answered beside the read loop.
// Specification: none (GoldBull design).
internal sealed partial class SshMonitorDispatcher
{
	// The streams held at once, those that are ending included, whatever the limits of the server allow.
	private const int MAXIMUM_STREAMS = 1024;

	// The requests that may wait for a policy, a resolver or a target at once.
	private const int MAXIMUM_PENDING = 256;

	private readonly Lock _streamGate = new();
	private readonly Dictionary<uint, Held> _streams = [];
	private uint _streamsIssued;
	private bool _streamsEnded;
	private int _pending;

	// Null once the table is full or the connection ends.
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Whoever opens the stream disposes its channel.")]
	private Held? AddStream(string channelType, SshAuthorityProgramId? program, bool acknowledged = false)
	{
		lock (_streamGate)
		{
			if (_streamsEnded || _streams.Count >= MAXIMUM_STREAMS)
			{
				return null;
			}

			// Never reused, so that a message for a stream that is gone is told from one for a stream that never was.
			_streamsIssued = checked(_streamsIssued + 1);
			Held held = new(new SshMonitorChannel(_streamsIssued, channelType, _connection, SendOfStreamAsync, acknowledged), program);
			Active(held);
			_streams.Add(_streamsIssued, held);

			return held;
		}
	}

	private ValueTask SendOfStreamAsync(SshMonitorMessage message)
	{
		if (message is SshMonitorData data)
		{
			Active(FindStream(data.StreamId, out _));
		}

		return SendAsync(message, _endingToken);
	}

	// A session the monitor judged and opened itself, whose channel has not closed.
	private bool HasOpenSession()
	{
		lock (_streamGate)
		{
			return _streams.Values.Any(static held => held.Program is not null && !held.Channel.Closed.IsCompleted);
		}
	}

	private Held? FindStream(uint id, out bool issued)
	{
		lock (_streamGate)
		{
			issued = id != 0 && id <= _streamsIssued;

			return _streams.GetValueOrDefault(id);
		}
	}

	// A stream that is gone takes what was still on its way; an identifier never issued ends the connection.
	private async ValueTask<bool> GoneAsync(bool issued, SshMonitorMessageType type)
	{
		if (issued)
		{
			return true;
		}

		await _gate.ViolateAsync(SshMonitorViolation.OutOfState, type).ConfigureAwait(false);

		return false;
	}

	private async ValueTask<bool> DeliverAsync(SshMonitorData data)
	{
		if (FindStream(data.StreamId, out bool issued) is not { } held)
		{
			return await GoneAsync(issued, data.Type).ConfigureAwait(false);
		}

		Active(held);

		// Only the monitor has two kinds of output.
		bool taken = data.Kind == SshMonitorDataKind.Output && held.Channel.Deliver(data.Data);

		if (data.Kind == SshMonitorDataKind.Output)
		{
			// The channel owns the bytes now and erases them.
			data.Data = [];
		}

		if (taken)
		{
			return true;
		}

		await _gate.ViolateAsync(SshMonitorViolation.Malformed, data.Type).ConfigureAwait(false);

		return false;
	}

	private async ValueTask<bool> GrantAsync(SshMonitorCredit credit)
	{
		if (FindStream(credit.StreamId, out bool issued) is not { } held)
		{
			return await GoneAsync(issued, credit.Type).ConfigureAwait(false);
		}

		if (held.Channel.Grant(credit.Bytes))
		{
			return true;
		}

		await _gate.ViolateAsync(SshMonitorViolation.Malformed, credit.Type).ConfigureAwait(false);

		return false;
	}

	private async ValueTask<bool> CloseStreamAsync(SshMonitorClose close)
	{
		if (FindStream(close.StreamId, out bool issued) is not { } held)
		{
			return await GoneAsync(issued, close.Type).ConfigureAwait(false);
		}

		if (close.Mode == SshMonitorCloseMode.CompleteWrites)
		{
			held.Channel.CompleteInput();

			return true;
		}

		lock (_streamGate)
		{
			_ = _streams.Remove(close.StreamId);
		}

		held.Channel.CloseByPeer();

		return true;
	}

	// The network process is gone or about to be: every channel is closed, so that what waits for one ends.
	private void EndStreams()
	{
		Held[] open;

		lock (_streamGate)
		{
			_streamsEnded = true;
			open = [.. _streams.Values];
			_streams.Clear();
		}

		foreach (Held held in open)
		{
			held.Channel.Abandon();
		}
	}

	/// <summary>Runs a request beside the read loop, as many at once as are allowed, and answers it.</summary>
	/// <param name="correlation">The correlation of the request.</param>
	/// <param name="operation">What is done; what it returns is the reply, with what follows once that is sent.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns><see langword="false"/> when there is no room for it; it is then refused.</returns>
	private async ValueTask<bool> AnswerBesideAsync(
		uint correlation,
		Func<Task<(SshMonitorMessage Reply, Action? Sent)>> operation,
		CancellationToken cancellationToken)
	{
		if (Interlocked.Increment(ref _pending) > MAXIMUM_PENDING)
		{
			_ = Interlocked.Decrement(ref _pending);
			await RefuseAsync(correlation, SshMonitorRefusal.Denied, cancellationToken).ConfigureAwait(false);

			return false;
		}

		Track(PendingAsync(correlation, operation, cancellationToken));

		return true;
	}

	private async Task PendingAsync(
		uint correlation,
		Func<Task<(SshMonitorMessage Reply, Action? Sent)>> operation,
		CancellationToken cancellationToken)
	{
		try
		{
			await RunAndAnswerAsync(correlation, operation, cancellationToken).ConfigureAwait(false);
		}
		finally
		{
			_ = Interlocked.Decrement(ref _pending);
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "What a plug-in throws refuses the request.")]
	private async Task RunAndAnswerAsync(
		uint correlation,
		Func<Task<(SshMonitorMessage Reply, Action? Sent)>> operation,
		CancellationToken cancellationToken)
	{
		// The read loop goes on.
		await Task.Yield();
		SshMonitorMessage reply;
		Action? sent = null;

		try
		{
			(reply, sent) = await operation().ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			return;
		}
		catch (SshChannelOpenException exception)
		{
			reply = Refused(exception.FailureReason == SshChannelOpenFailureReason.AdministrativelyProhibited
				? SshMonitorRefusal.Denied
				: SshMonitorRefusal.Failed);
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			reply = Refused(SshMonitorRefusal.Failed);
		}

		reply.Correlation = correlation;

		try
		{
			await SendAsync(reply, cancellationToken).ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is IOException or OperationCanceledException)
		{
			return;
		}

		sent?.Invoke();
	}

	private static SshMonitorRefused Refused(SshMonitorRefusal reason) => new() { Reason = reason };

	// One stream of the monitor: a session with its program, or a forwarded connection.
	private sealed class Held(SshMonitorChannel channel, SshAuthorityProgramId? program)
	{
		public SshMonitorChannel Channel => channel;

		/// <summary>Gets the session of the authority, or <see langword="null"/> for a forwarded connection.</summary>
		public SshAuthorityProgramId? Program => program;

		/// <summary>Gets or sets what takes the requests of a session that can be resumed, which has no program of its own here.</summary>
		public IReadOnlyList<ISshChannelRequestHandler>? Handlers { get; set; }

		/// <summary>Gets or sets the stream of the authority behind a connection that was asked for.</summary>
		public SshAuthorityStreamId Stream { get; set; }

		// One request of a session is outstanding at a time.
		public bool Asking { get; set; }

		private long _lastActive;

		/// <summary>Gets the timestamp of the latest activity of the stream.</summary>
		public long LastActive => Interlocked.Read(ref _lastActive);

		public void Touch(long now) => _ = Interlocked.Exchange(ref _lastActive, now);

		// Set once the reply that starts a program is on its way.
		public TaskCompletionSource Decided { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
	}
}
