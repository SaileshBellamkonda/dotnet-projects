// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;


namespace GoldBull.Ssh.Protocol.Connection;

// The life of one channel: confirmation or refusal, end of file and close. The connection's lock guards
// every field; the members that take it say so by being called from outside the connection.
// Specification: RFC 4254 sections 5.1, 5.3 and 5.4.
internal sealed partial class SshChannel : ISshChannel
{
	private readonly SshConnection _connection;
	private readonly Lock _gate;
	[SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "Disposing the stream is closing the channel, which DisposeAsync does.")]
	private readonly SshChannelStream _stream;
	private readonly IReadOnlyList<ISshChannelRequestHandler> _handlers;
	private readonly TaskCompletionSource _closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
	private readonly TaskCompletionSource _opened = new(TaskCreationOptions.RunContinuationsAsynchronously);
	private TaskCompletionSource _changed = new(TaskCreationOptions.RunContinuationsAsynchronously);
	private SshDisconnectedException? _end;
	private uint _peerNumber;
	private bool _peerEof;
	private bool _peerClosed;
	private bool _eofSent;
	private bool _closeSent;
	private bool _disposed;
	private bool _released;
	private bool _abandoned;
	private bool _gaveUpPlace;

	public SshChannel(
		SshConnection connection,
		string channelType,
		uint number,
		uint windowSize,
		uint maximumReceived,
		long reservation,
		IReadOnlyList<ISshChannelRequestHandler> handlers)
	{
		_connection = connection;
		_gate = connection.Gate;
		_stream = new SshChannelStream(this, null, _data);
		_handlers = handlers;
		ChannelType = channelType;
		Number = number;
		WindowSize = windowSize;
		MaximumReceived = maximumReceived;
		Reservation = reservation;
		_receiveWindow = windowSize;
		IsOpening = true;
	}

	public uint Number { get; }

	public uint WindowSize { get; }

	public uint MaximumReceived { get; }

	/// <summary>Gets what the channel holds of the connection's buffer budget.</summary>
	public long Reservation { get; }

	/// <summary>Gets or sets the timestamp of the latest activity, kept while the connection has idle limits.</summary>
	public long LastActive { get; set; }

	/// <summary>Gets a value indicating whether the channel carries a forwarded connection.</summary>
	public bool IsForwarding { get; init; }

	/// <summary>Gets a value indicating whether the channel is open and this side has not closed it.</summary>
	public bool IsInUse => !IsOpening && !_closeSent && _end is null;

	/// <summary>Gets a value indicating whether this side closed the channel.</summary>
	public bool IsDisposed => Volatile.Read(ref _disposed);

	/// <summary>Gets a value indicating whether the peer has still to answer this side's open.</summary>
	public bool IsOpening { get; private set; }

	/// <summary>Gets a task that completes when the peer confirms the channel, and faults when it does not.</summary>
	public Task Opened => _opened.Task;

	public ISshConnection Connection => _connection;

	public string ChannelType { get; }

	public ReadOnlyMemory<byte> PeerData { get; private set; }

	public Task Closed => _closed.Task;

	public Stream Stream => _stream;

	public async ValueTask CompleteWritesAsync(CancellationToken cancellationToken = default)
	{
		cancellationToken.ThrowIfCancellationRequested();
		Task sent;

		lock (_gate)
		{
			ObjectDisposedException.ThrowIf(_disposed, this);
			ThrowIfEnded();

			if (_eofSent || _closeSent)
			{
				return;
			}

			_eofSent = true;
			sent = _connection.Send(SshMessageNumbers.CHANNEL_EOF, SshConnectionMessages.Channel(_peerNumber));
			Signal();
		}

		await sent.WaitAsync(cancellationToken).ConfigureAwait(false);
	}

	public ValueTask DisposeAsync()
	{
		Close();

		return ValueTask.CompletedTask;
	}

	/// <summary>Closes the channel from this side, without waiting for the peer. Takes the lock.</summary>
	public void Close()
	{
		lock (_gate)
		{
			CloseLocked();
		}
	}

	/// <summary>Closes the channel of a handler or subsystem that returned. Takes the lock.</summary>
	public void CloseForHandler()
	{
		lock (_gate)
		{
			// A lost connection leaves nothing to close, and closing would turn its failure into ObjectDisposedException.
			if (_end is null)
			{
				CloseLocked();
			}
		}
	}

	/// <summary>Gives up an open this side no longer waits for. Takes the lock.</summary>
	public void Abandon()
	{
		lock (_gate)
		{
			if (!IsOpening)
			{
				CloseLocked();

				return;
			}

			// The number stays taken until the peer answers.
			_abandoned = true;

			if (_end is null && !_released && _connection.TryGiveUpPlace(this))
			{
				_released = true;
				_gaveUpPlace = true;
			}
		}
	}

	public void Confirm(uint peerNumber, uint window, uint maximumPacket, ReadOnlySpan<byte> data)
	{
		IsOpening = false;
		SshConnectionTelemetry.CountOpen(_connection.IsServer, ChannelType, 1);
		_connection.Active(this);
		_peerNumber = peerNumber;
		_sendWindow = window;
		_maximumSent = (int)Math.Min(maximumPacket, MAXIMUM_SENT_DATA);
		PeerData = data.ToArray();

		// RFC 4254 section 5.2 sets no least packet size, and nothing can be sent with none.
		// Gap CON-G4.
		if (maximumPacket == 0)
		{
			_opened.TrySetException(new SshChannelOpenException("The peer takes no data on the channel."));
			CloseLocked();
		}
		else if (_abandoned)
		{
			CloseLocked();
		}
		else
		{
			_opened.TrySetResult();
		}
	}

	public void Refuse(SshChannelOpenException refusal)
	{
		_peerClosed = true;
		_closeSent = true;
		_opened.TrySetException(refusal);
		_closed.TrySetResult();
		ReleaseIfDrained();
	}

	public void ReceiveEof()
	{
		_peerEof = true;
		Signal();
	}

	public void ReceiveClose()
	{
		// The connection no longer holds the channel, so its end does not count it again.
		SshConnectionTelemetry.CountOpen(_connection.IsServer, ChannelType, -1);
		_peerClosed = true;
		_peerEof = true;

		if (!_closeSent)
		{
			_closeSent = true;
			_connection.Post(SshMessageNumbers.CHANNEL_CLOSE, SshConnectionMessages.Channel(_peerNumber));
		}

		FailRequests(new SshException("The channel closed before the reply arrived."));
		CancelHandlers();

		// How the program ended arrived before this close, and whoever waits for the close wants it. A server runs the
		// program, so one a client sends it delays nothing.
		if (_exitsWaiting == 0 || _connection.IsServer)
		{
			_closed.TrySetResult();
		}

		Signal();
		ReleaseIfDrained();
	}

	/// <summary>Ends the channel with its connection.</summary>
	public void End(SshDisconnectedException end)
	{
		if (!IsOpening)
		{
			SshConnectionTelemetry.CountOpen(_connection.IsServer, ChannelType, -1);
		}

		_end = end;
		FailRequests(end);
		_opened.TrySetException(end);
		CancelHandlers();

		if (_exitsWaiting == 0)
		{
			_closed.TrySetResult();
		}

		Signal();
	}

	private void CloseLocked()
	{
		if (_disposed)
		{
			return;
		}

		_disposed = true;

		if (!_closeSent && !IsOpening && _end is null)
		{
			_closeSent = true;
			_connection.Post(SshMessageNumbers.CHANNEL_CLOSE, SshConnectionMessages.Channel(_peerNumber));
		}

		ClearBuffers();
		CancelHandlers();
		Signal();
		ReleaseIfDrained();
	}

	// CancelAsync, so that what a handler registered on its token runs on the thread pool and never under the lock.
	private void CancelHandlers()
	{
		_ = _cancellation.CancelAsync();
		_over.TrySetResult();
	}

	// A closed channel keeps its place and its budget while it still holds data a caller can read.
	private void ReleaseIfDrained()
	{
		if (_gaveUpPlace && _peerClosed)
		{
			_gaveUpPlace = false;
			_connection.ForgetGivenUp();
		}

		if (!_released && _peerClosed && (_disposed || !HasUnread()))
		{
			_released = true;
			_connection.Release(this);
		}
	}

	private void ThrowIfEnded()
	{
		if (_end is not null)
		{
			throw SshConnection.Ended(_end);
		}
	}

	private void ThrowIfCannotSend()
	{
		ObjectDisposedException.ThrowIf(_disposed, this);
		ThrowIfEnded();

		if (_closeSent || IsOpening)
		{
			throw new SshException("The channel is closed.");
		}
	}

	private void Signal()
	{
		TaskCompletionSource changed = _changed;
		_changed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		changed.TrySetResult();
	}
}
