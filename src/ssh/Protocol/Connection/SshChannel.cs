// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Protocol.Packets;
using GoldBull.Ssh.Protocol.Registry;
using GoldBull.Ssh.Protocol.Transport;

namespace GoldBull.Ssh.Protocol.Connection;

// The life of one channel: confirmation or refusal, requests, end of file and close. The connection's lock guards
// every field; the members that take it say so by being called from outside the connection.
// Specification: RFC 4254 sections 5.1, 5.3 and 5.4.
internal sealed partial class SshChannel : ISshChannel
{
	private readonly SshConnection _connection;
	private readonly Lock _gate;
	[SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "Disposing the stream is closing the channel, which DisposeAsync does.")]
	private readonly SshChannelStream _stream;
	private readonly Queue<TaskCompletionSource<bool>> _requests = new();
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

	public SshChannel(SshConnection connection, string channelType, uint number, uint windowSize, uint maximumReceived, long reservation)
	{
		_connection = connection;
		_gate = connection.Gate;
		_stream = new SshChannelStream(this, null, _data);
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

	/// <summary>Gets a value indicating whether the peer has still to answer this side's open.</summary>
	public bool IsOpening { get; private set; }

	/// <summary>Gets a task that completes when the peer confirms the channel, and faults when it does not.</summary>
	public Task Opened => _opened.Task;

	public ISshConnection Connection => _connection;

	public string ChannelType { get; }

	public ReadOnlyMemory<byte> PeerData { get; private set; }

	public Task Closed => _closed.Task;

	public Stream Stream => _stream;

	public async ValueTask<bool> SendRequestAsync(SshRequest request, CancellationToken cancellationToken = default)
	{
		if (!SshNames.IsValid(request.Name))
		{
			throw new ArgumentException("The request name is not a valid name.", nameof(request));
		}

		_connection.CheckDataSize(request.Data.Length, nameof(request));
		cancellationToken.ThrowIfCancellationRequested();
		TaskCompletionSource<bool>? reply = request.WantReply ? new(TaskCreationOptions.RunContinuationsAsynchronously) : null;
		Task<bool> answered;

		lock (_gate)
		{
			ThrowIfCannotSend();
			byte[] body = SshConnectionMessages.ChannelRequest(_peerNumber, request);

			if (reply is null)
			{
				answered = SucceedAsync(_connection.Send(SshMessageNumbers.CHANNEL_REQUEST, body));
			}
			else
			{
				_requests.Enqueue(reply);
				_connection.Post(SshMessageNumbers.CHANNEL_REQUEST, body);
				answered = reply.Task;
			}
		}

		return await answered.WaitAsync(cancellationToken).ConfigureAwait(false);

		static async Task<bool> SucceedAsync(Task sent)
		{
			await sent.ConfigureAwait(false);

			return true;
		}
	}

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

	/// <summary>Gives up an open this side no longer waits for. Takes the lock.</summary>
	public void Abandon()
	{
		lock (_gate)
		{
			if (IsOpening)
			{
				// The number stays taken until the peer answers.
				_abandoned = true;
			}
			else
			{
				CloseLocked();
			}
		}
	}

	public void Confirm(uint peerNumber, uint window, uint maximumPacket, ReadOnlySpan<byte> data)
	{
		IsOpening = false;
		_peerNumber = peerNumber;
		_sendWindow = window;
		_maximumSent = (int)Math.Min(maximumPacket, MAXIMUM_SENT_DATA);
		PeerData = data.ToArray();

		// RFC 4254 section 5.2 sets no least packet size, and nothing can be sent with none.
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
		_peerClosed = true;
		_peerEof = true;

		if (!_closeSent)
		{
			_closeSent = true;
			_connection.Reply(SshMessageNumbers.CHANNEL_CLOSE, SshConnectionMessages.Channel(_peerNumber));
		}

		FailRequests(new SshException("The channel closed before the reply arrived."));
		_closed.TrySetResult();
		Signal();
		ReleaseIfDrained();
	}

	public void ReceiveRequest(ref SshDataReader reader)
	{
		reader.ReadString();
		bool wantReply = reader.ReadBoolean();

		// RFC 4254 section 5.3: nothing follows this side's close.
		if (wantReply && !_closeSent)
		{
			_connection.Reply(SshMessageNumbers.CHANNEL_FAILURE, SshConnectionMessages.Channel(_peerNumber));
		}
	}

	public void ReceiveReply(bool succeeded)
	{
		if (!_requests.TryDequeue(out TaskCompletionSource<bool>? reply))
		{
			throw SshTransport.Violation("A channel reply came with no request outstanding.");
		}

		reply.TrySetResult(succeeded);
	}

	/// <summary>Ends the channel with its connection.</summary>
	public void End(SshDisconnectedException end)
	{
		_end = end;
		FailRequests(end);
		_opened.TrySetException(end);
		_closed.TrySetResult();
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
		Signal();
		ReleaseIfDrained();
	}

	// A closed channel keeps its place and its budget while it still holds data a caller can read.
	private void ReleaseIfDrained()
	{
		if (!_released && _peerClosed && (_disposed || !HasUnread()))
		{
			_released = true;
			_connection.Release(this);
		}
	}

	private void FailRequests(SshException error)
	{
		while (_requests.TryDequeue(out TaskCompletionSource<bool>? reply))
		{
			reply.TrySetException(error);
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
