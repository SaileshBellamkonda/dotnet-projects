// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Protocol.Packets;

namespace GoldBull.Ssh.Broker;

/// <summary>
/// One channel of one client, carried to its channel on the server. Data flows toward the client only within the window
/// it granted, and toward the server within the window granted to it here.
/// </summary>
/// <remarks>Specification: RFC 4254 sections 5.2 to 5.4 and 6; RFC 4335 section 3.</remarks>
internal sealed class SshBrokerSessionChannel : IAsyncDisposable
{
	private const int CHUNK = 16 * 1024;

	private readonly SshBrokerSession _session;
	private readonly Lock _gate = new();
	private readonly SshBrokerSignal _down = new();
	private readonly SshBrokerSignal _up = new();
	private readonly CancellationTokenSource _stop;
	private readonly Queue<(string Name, bool WantReply, byte[]? Data, long Position)> _requests = new();

	// The most data of the server that is held here for this channel, and the window the server is given.
	private readonly int _share;

	private ISshChannel? _channel;
	private Task _upData = Task.CompletedTask;
	private Task _work = Task.CompletedTask;
	private uint _clientWindow;
	private bool _windowGiven;
	private int _held;

	// The data of the client that waits for the server, in a ring.
	private byte[]? _ring;
	private int _head;
	private int _count;
	private long _received;
	private long _written;
	private uint _granted;
	private uint _grant;
	private bool _grantQueued;

	private bool _started;
	private long _asked;
	private long _answered;
	private bool _clientEof;
	private bool _clientClosed;
	private bool _closeSent;
	private bool _finishing;
	private bool _exitStatusSent;
	private bool _exitSignalSent;
	private byte[]? _xonXoff;
	private readonly List<(string Name, byte[] Data)> _early = [];

	public SshBrokerSessionChannel(SshBrokerSession session, SshBrokerSharedConnection shared, uint number, string type)
	{
		_session = session;
		Shared = shared;
		Number = number;
		Type = type;
		_share = session.Services.ChannelShare;
		_stop = CancellationTokenSource.CreateLinkedTokenSource(session.Services.Stopping);
	}

	public SshBrokerSharedConnection Shared { get; }

	public uint Number { get; }

	public string Type { get; }

	public bool IsOpen => _channel is not null;

	/// <summary>Opens the channel on the server.</summary>
	public async ValueTask OpenAsync(byte[] data, CancellationToken cancellationToken)
	{
		IReadOnlyList<ISshChannelRequestHandler> handlers = Type == SshBrokerProtocol.SESSION
			?
			[
				new ServerRequest(this, SshSessionRequestNames.EXIT_STATUS),
				new ServerRequest(this, SshSessionRequestNames.EXIT_SIGNAL),
				new ServerRequest(this, SshBrokerProtocol.XON_XOFF),
			]
			: [];

		_channel = await Shared.Connection!.OpenChannelAsync(
			Type,
			new SshChannelOptions { Data = data, WindowSize = (uint)_share, RequestHandlers = handlers },
			cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Starts to carry, before the client learns the number. Nothing is sent: the client has granted no window and knows
	/// no number yet.
	/// </summary>
	public void Start()
	{
		Stream output = _channel!.Stream;

		// Asked for before anything can arrive on it: data for a stream nobody asked for is discarded.
		Stream? errors = Type == SshBrokerProtocol.SESSION ? _channel.GetExtendedDataStream(SshExtendedDataTypes.STANDARD_ERROR) : null;

		CancellationToken stop = _stop.Token;
		_upData = Task.Run(() => CarryUpAsync(stop), CancellationToken.None);
		_work = Task.WhenAll(
			Task.Run(() => CarryDownAsync(output, errors, stop), CancellationToken.None),
			_upData,
			Task.Run(() => CarryRequestsAsync(stop), CancellationToken.None));
		_session.Track(_work);
	}

	/// <summary>Sends what waited for OPENED to be queued, and grants the client its window.</summary>
	public void Announce()
	{
		lock (_gate)
		{
			_started = true;

			foreach ((string name, byte[] data) in _early)
			{
				Send(SshBrokerProtocol.Request(Number, name, wantReply: false, data));
			}

			_early.Clear();

			// A channel the server has closed by now waits for this before it is closed here.
			_down.Set();

			if (_xonXoff is not null && !_closeSent && !_session.Outbox.TryAdd(TakeXonXoff))
			{
				_session.Abort();
			}

			Grant(SshBrokerProtocol.CLIENT_WINDOW);
		}
	}

	public void ReceiveData(ReadOnlySpan<byte> data)
	{
		lock (_gate)
		{
			Require(!_clientEof);

			// Until the client's CLOSE arrives, what it sends for a channel closed here is dropped.
			if (_closeSent)
			{
				return;
			}

			Require(data.Length <= _granted);
			_granted -= (uint)data.Length;
			_ring ??= new byte[SshBrokerProtocol.CLIENT_WINDOW];

			// The window keeps what waits within the ring.
			int tail = (_head + _count) % _ring.Length;
			int first = Math.Min(data.Length, _ring.Length - tail);
			data[..first].CopyTo(_ring.AsSpan(tail));
			data[first..].CopyTo(_ring);
			_count += data.Length;
			_received += data.Length;
		}

		_up.Set();
	}

	public void ReceiveWindow(uint bytes)
	{
		lock (_gate)
		{
			if (_closeSent)
			{
				return;
			}

			Require(bytes <= uint.MaxValue - _clientWindow);
			_clientWindow += bytes;
			_windowGiven |= bytes > 0;
		}

		_down.Set();
	}

	public void ReceiveRequest(string name, bool wantReply, byte[] data)
	{
		lock (_gate)
		{
			if (_closeSent)
			{
				_session.Answered();

				return;
			}

			// What is too large for a server is refused in its turn, and not kept until then.
			_requests.Enqueue((name, wantReply, IsSmallEnough(name, data) ? data : null, _received));
			_asked++;
		}

		_up.Set();
	}

	public void ReceiveEof()
	{
		lock (_gate)
		{
			Require(!_clientEof);
			_clientEof = true;
		}

		_up.Set();
	}

	public void ReceiveClose()
	{
		lock (_gate)
		{
			_clientClosed = true;
			SendClose();
		}

		Finish(drain: true);
	}

	/// <summary>The connection ended: CLOSE is sent, and nothing else follows.</summary>
	public void Lose()
	{
		lock (_gate)
		{
			SendClose();
		}

		_ = _stop.CancelAsync();
	}

	/// <summary>Closes the channel on the server and gives up its place, once.</summary>
	/// <param name="drain">Whether what the client sent before its CLOSE is still written first.</param>
	public void Finish(bool drain)
	{
		lock (_gate)
		{
			if (_finishing)
			{
				return;
			}

			_finishing = true;
		}

		_session.Track(Task.Run(() => FinishAsync(drain), CancellationToken.None));
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The channel goes whatever closing it fails with.")]
	[SuppressMessage("Roslynator", "RCS1075:Avoid empty catch clause that catches System.Exception", Justification = "There is nothing left to do with the failure.")]
	public async ValueTask DisposeAsync()
	{
		if (_channel is not null)
		{
			try
			{
				await _channel.DisposeAsync().ConfigureAwait(false);
			}
			catch (Exception)
			{
				// The connection is gone, and the channel with it.
			}
		}

		_stop.Dispose();
	}

	private static void Require(bool holds)
	{
		if (!holds)
		{
			throw new InvalidDataException("A message of the client breaks the rules of its channel.");
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The channel goes whatever carrying failed with.")]
	[SuppressMessage("Roslynator", "RCS1075:Avoid empty catch clause that catches System.Exception", Justification = "There is nothing left to do with the failure.")]
	private async Task FinishAsync(bool drain)
	{
		if (drain)
		{
			try
			{
				// What was sent before CLOSE still reaches a server that takes it.
				_up.Set();
				await _upData.WaitAsync(SshBrokerProtocol.WriteTime, _session.Services.Clock, _stop.Token).ConfigureAwait(false);
			}
			catch (Exception)
			{
				// The server does not take it; the channel is closed without it.
			}
		}

		await _stop.CancelAsync().ConfigureAwait(false);

		try
		{
			await _work.ConfigureAwait(false);
		}
		catch (Exception)
		{
			// Each part handles its own failures.
		}

		lock (_gate)
		{
			// Nothing is queued for the client from here on, and what was never passed on no longer waits.
			_closeSent = true;

			while (_requests.TryDequeue(out _))
			{
				_session.Answered();
			}
		}

		await DisposeAsync().ConfigureAwait(false);
		_session.Released(Shared);
	}

	// The message type, the channel number, the name, the reply flag and the data.
	private static bool IsSmallEnough(string name, byte[] data) =>
		1 + sizeof(uint) + sizeof(uint) + Encoding.UTF8.GetByteCount(name) + 1 + data.Length <= SshBrokerProtocol.MAXIMUM_SSH_PAYLOAD;

	// Under the lock, so that nothing of this channel is queued behind its CLOSE.
	private void Send(byte[] frame, Action? written = null)
	{
		if (_closeSent)
		{
			written?.Invoke();

			return;
		}

		_session.Send(frame, written);
	}

	private void SendClose()
	{
		if (!_closeSent)
		{
			_session.Send(SshBrokerProtocol.Frame(SshBrokerProtocol.CLOSE, Number));
			_closeSent = true;
		}
	}

	// One WINDOW waits at a time, and carries all that was granted until it is written. Under the lock.
	private void Grant(uint bytes)
	{
		if (_closeSent)
		{
			return;
		}

		_granted += bytes;
		_grant += bytes;

		if (_grantQueued)
		{
			return;
		}

		_grantQueued = true;

		if (!_session.Outbox.TryAdd(() =>
		{
			lock (_gate)
			{
				uint granted = _grant;
				_grant = 0;
				_grantQueued = false;

				return SshBrokerProtocol.Window(Number, granted);
			}
		}))
		{
			_session.Abort();
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A channel that cannot be carried is closed.")]
	[SuppressMessage("Roslynator", "RCS1075:Avoid empty catch clause that catches System.Exception", Justification = "There is nothing left to do with the failure.")]
	private async Task CarryDownAsync(Stream output, Stream? errors, CancellationToken stop)
	{
		try
		{
			await Task.WhenAll(
				CarryDataAsync(output, 0, stop),
				errors is null ? Task.CompletedTask : CarryDataAsync(errors, SshExtendedDataTypes.STANDARD_ERROR, stop)).ConfigureAwait(false);

			if (Shared.Connection!.Closed.IsCompleted)
			{
				return;
			}

			lock (_gate)
			{
				Send(SshBrokerProtocol.Frame(SshBrokerProtocol.EOF, Number));
			}

			await _channel!.Closed.WaitAsync(stop).ConfigureAwait(false);

			// A channel that closed because the connection is gone is told as that, after DISCONNECTED.
			if (await IsLostAsync().ConfigureAwait(false))
			{
				return;
			}

			await AnswerAsync(stop).ConfigureAwait(false);
		}
		catch (SshDisconnectedException)
		{
			return;
		}
		catch (OperationCanceledException)
		{
			return;
		}
		catch (Exception)
		{
			// Closed below.
		}

		lock (_gate)
		{
			SendClose();
		}
	}

	// Before the CLOSE of a channel the server closed: what was told ahead of OPENED is sent, and what was asked up to now
	// is answered. A CLOSE that overtook a reply would end the client's request as one for a closed channel, although the
	// server answered it. Requests that come later are not waited for, so a client cannot hold the channel open.
	private async Task AnswerAsync(CancellationToken stop)
	{
		long last;

		lock (_gate)
		{
			last = _asked;
		}

		while (true)
		{
			Task changed;

			lock (_gate)
			{
				changed = _down.Next;

				if (_started && _answered >= last)
				{
					return;
				}
			}

			await changed.WaitAsync(stop).ConfigureAwait(false);
		}
	}

	// A closed channel sends nothing, and why it refuses tells whether it is the connection that is gone.
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Any other failure is that of a closed channel.")]
	[SuppressMessage("Roslynator", "RCS1075:Avoid empty catch clause that catches System.Exception", Justification = "There is nothing left to do with the failure.")]
	private async ValueTask<bool> IsLostAsync()
	{
		if (Shared.Connection!.Closed.IsCompleted)
		{
			return true;
		}

		try
		{
			await _channel!.SendRequestAsync(new SshRequest(SshSessionRequestNames.SIGNAL, default, WantReply: false)).ConfigureAwait(false);
		}
		catch (SshDisconnectedException)
		{
			return true;
		}
		catch (Exception)
		{
			// The channel is closed and the connection is up.
		}

		return false;
	}

	private async Task CarryDataAsync(Stream source, uint dataType, CancellationToken stop)
	{
		byte[] buffer = new byte[CHUNK];

		while (true)
		{
			// No more is read from the server than the client has window for, and nothing while enough is held here. When
			// the window is used up, one byte is still read: no window holds back the end of the data, and only a read
			// says that it came.
			int room;
			Task changed;

			lock (_gate)
			{
				changed = _down.Next;
				uint window = _clientWindow > 0 || !_windowGiven ? _clientWindow : 1;
				room = (int)Math.Min(Math.Min(buffer.Length, window), Math.Max(0, _share - _held));
			}

			if (room == 0)
			{
				await changed.WaitAsync(stop).ConfigureAwait(false);

				continue;
			}

			int count = await source.ReadAsync(buffer.AsMemory(0, room), stop).ConfigureAwait(false);

			if (count == 0)
			{
				return;
			}

			lock (_gate)
			{
				_held += count;
			}

			await QueueDataAsync(buffer.AsMemory(0, count), dataType, stop).ConfigureAwait(false);
		}
	}

	// Both kinds of data share one window, so the other may have used some of what was there before the read.
	private async Task QueueDataAsync(ReadOnlyMemory<byte> data, uint dataType, CancellationToken stop)
	{
		while (!data.IsEmpty)
		{
			Task wait;

			lock (_gate)
			{
				if (_closeSent)
				{
					return;
				}

				wait = _down.Next;
				int count = (int)Math.Min(data.Length, _clientWindow);

				if (count > 0)
				{
					byte[] frame = SshBrokerProtocol.Data(Number, dataType, data[..count]);

					if (_session.Outbox.TryAddData(frame, count, () => Written(count), out Task room))
					{
						_clientWindow -= (uint)count;
						data = data[count..];

						continue;
					}

					wait = room;
				}
			}

			await wait.WaitAsync(stop).ConfigureAwait(false);
		}
	}

	private void Written(int count)
	{
		lock (_gate)
		{
			_held -= count;
		}

		_down.Set();
	}

	// The data of the client, after the requests that came before it and before the end that came after it.
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "What a server no longer takes is dropped.")]
	[SuppressMessage("Roslynator", "RCS1075:Avoid empty catch clause that catches System.Exception", Justification = "There is nothing left to do with the failure.")]
	private async Task CarryUpAsync(CancellationToken stop)
	{
		bool dropped = false;

		try
		{
			while (true)
			{
				ReadOnlyMemory<byte> next = default;
				Task changed;
				bool end = false;

				lock (_gate)
				{
					changed = _up.Next;
					long limit = _requests.TryPeek(out (string Name, bool WantReply, byte[]? Data, long Position) first) ? first.Position : _received;
					int ready = (int)Math.Min(_count, limit - _written);

					if (ready > 0)
					{
						next = _ring.AsMemory(_head, Math.Min(ready, _ring!.Length - _head));
					}
					else if (_count == 0)
					{
						end = _clientEof && _requests.Count == 0;

						// Nothing more comes after CLOSE.
						if (_clientClosed && !end)
						{
							return;
						}
					}
				}

				if (!next.IsEmpty)
				{
					if (!dropped)
					{
						try
						{
							await _channel!.Stream.WriteAsync(next, stop).ConfigureAwait(false);
						}
						catch (Exception) when (!stop.IsCancellationRequested)
						{
							dropped = true;
						}
					}

					lock (_gate)
					{
						_head = (_head + next.Length) % _ring!.Length;
						_count -= next.Length;
						_written += next.Length;
						Grant((uint)next.Length);
					}
				}
				else if (end)
				{
					await _channel!.CompleteWritesAsync(stop).ConfigureAwait(false);

					return;
				}
				else
				{
					await changed.WaitAsync(stop).ConfigureAwait(false);
				}
			}
		}
		catch (Exception)
		{
			// The channel or the connection is gone.
		}
	}

	// One after the other, so that the replies come in the order of the requests.
	private async Task CarryRequestsAsync(CancellationToken stop)
	{
		try
		{
			while (true)
			{
				(string Name, bool WantReply, byte[]? Data, long Position) request;
				Task changed;
				bool found;

				lock (_gate)
				{
					changed = _up.Next;
					found = _requests.TryPeek(out request);
				}

				if (!found)
				{
					await changed.WaitAsync(stop).ConfigureAwait(false);

					continue;
				}

				bool succeeded = await PassOnAsync(request.Name, request.WantReply, request.Data, stop).ConfigureAwait(false);

				lock (_gate)
				{
					_requests.Dequeue();

					if (request.WantReply)
					{
						Send(
							SshBrokerProtocol.Frame(SshBrokerProtocol.REPLY, (ref SshDataWriter writer) =>
							{
								writer.WriteUInt32(Number);
								writer.WriteBoolean(succeeded);
							}),
							_session.Answered);
					}
					else
					{
						_session.Answered();
					}

					_answered++;
				}

				_down.Set();

				_up.Set();
			}
		}
		catch (OperationCanceledException)
		{
			// The channel is closing.
		}
	}

	// Only the requests of a session that start and steer a program; no forwarding, and nothing the server could end the
	// connection over.
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A request that fails is answered as failed.")]
	private async ValueTask<bool> PassOnAsync(string name, bool wantReply, byte[]? data, CancellationToken stop)
	{
		if (Type != SshBrokerProtocol.SESSION
			|| data is null
			|| name is not (SshSessionRequestNames.PSEUDO_TERMINAL or SshSessionRequestNames.ENVIRONMENT or SshSessionRequestNames.SHELL
				or SshSessionRequestNames.EXEC or SshSessionRequestNames.SUBSYSTEM or SshSessionRequestNames.WINDOW_CHANGE
				or SshSessionRequestNames.SIGNAL or SshSessionRequestNames.BREAK))
		{
			return false;
		}

		(string Type, string? Action, string? Asked)? audited = null;

		try
		{
			SshRequest request = new(name, data, wantReply);
			audited = name switch
			{
				SshSessionRequestNames.EXEC => (SshAuditEventTypes.COMMAND, null, _session.Services.Audit.Stored(SshSessionRequests.ParseCommand(request))),
				SshSessionRequestNames.SHELL => (SshAuditEventTypes.COMMAND, name, null),
				SshSessionRequestNames.SUBSYSTEM => (SshAuditEventTypes.SUBSYSTEM, null, SshSessionRequests.ParseSubsystem(request)),
				_ => null,
			};

			if (audited is (string type, var action, var asked)
				&& !await _session.Services.Audit.AskedAsync(Shared.Target, _session.Process, type, action, asked, stop).ConfigureAwait(false))
			{
				return false;
			}

			return await _channel!.SendRequestAsync(request, stop).ConfigureAwait(false);
		}
		catch (SshChannelOpenException refused) when (refused.InnerException is SshClientMiddlewareRefusedException && !stop.IsCancellationRequested)
		{
			// The event that allowed it came before the middleware of the broker's client was asked.
			if (audited is { } allowed)
			{
				_ = await _session.Services.Audit.DeniedAsync(
					Shared.Target,
					_session.Process,
					allowed.Type,
					allowed.Action,
					allowed.Asked,
					CancellationToken.None).ConfigureAwait(false);
			}

			return false;
		}
		catch (Exception) when (!stop.IsCancellationRequested)
		{
			return false;
		}
	}

	private void Server(string name, ReadOnlyMemory<byte> data)
	{
		if (data.Length > SshBrokerProtocol.MAXIMUM_SSH_PAYLOAD)
		{
			return;
		}

		lock (_gate)
		{
			if (name == SshBrokerProtocol.XON_XOFF)
			{
				// Only the latest waits for a slow client.
				bool queued = _xonXoff is not null;
				_xonXoff = data.ToArray();

				if (!queued && _started && !_closeSent && !_session.Outbox.TryAdd(TakeXonXoff))
				{
					_session.Abort();
				}

				return;
			}

			bool status = name == SshSessionRequestNames.EXIT_STATUS;

			if (status ? _exitStatusSent : _exitSignalSent)
			{
				return;
			}

			_exitStatusSent |= status;
			_exitSignalSent |= !status;

			if (_started)
			{
				Send(SshBrokerProtocol.Request(Number, name, wantReply: false, data));
			}
			else
			{
				_early.Add((name, data.ToArray()));
			}
		}
	}

	private byte[] TakeXonXoff()
	{
		lock (_gate)
		{
			byte[] data = _xonXoff!;
			_xonXoff = null;

			return SshBrokerProtocol.Request(Number, SshBrokerProtocol.XON_XOFF, wantReply: false, data);
		}
	}

	private sealed class ServerRequest(SshBrokerSessionChannel channel, string name) : ISshChannelRequestHandler
	{
		public string ChannelType => SshBrokerProtocol.SESSION;

		public string RequestName => name;

		public ValueTask<bool> HandleAsync(ISshChannel received, SshRequest request, CancellationToken cancellationToken = default)
		{
			channel.Server(name, request.Data);

			return ValueTask.FromResult(true);
		}
	}
}
