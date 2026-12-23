// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Client.Sessions;

namespace GoldBull.Ssh.Broker;

/// <summary>A channel of a shared connection, as its client sees it.</summary>
/// <remarks>Specification: RFC 4254 sections 5 and 6.</remarks>
internal sealed class SshBrokerChannel : ISshChannel, ISshSessionExitSource
{
	private readonly SshBrokerConnection _connection;
	private readonly uint _number;
	private readonly uint _window;
	private readonly IReadOnlyList<ISshChannelRequestHandler> _handlers;
	private readonly Lock _gate = new();
	private readonly SshBrokerSignal _changed = new();
	private readonly Inbound _output = new();
	private readonly Inbound _errors = new();
	private readonly Queue<TaskCompletionSource<bool>> _replies = new();
	private readonly TaskCompletionSource _closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
	private Task _handled = Task.CompletedTask;
	private SshBrokerChannelStream? _errorStream;
	private SshDisconnectedException? _lost;
	private SshSessionExit? _exit;
	private uint _sendWindow;
	private long _receivable;
	private uint _consumed;
	private bool _eofSent;
	private bool _eofReceived;
	private bool _closeSent;
	private bool _closeReceived;
	private bool _disposed;

	public SshBrokerChannel(SshBrokerConnection connection, uint number, string type, uint window, IReadOnlyList<ISshChannelRequestHandler> handlers)
	{
		_connection = connection;
		_number = number;
		_window = window;
		_handlers = handlers;
		ChannelType = type;
		Stream = new SshBrokerChannelStream(this, dataType: 0);
	}

	public ISshConnection Connection => _connection;

	public string ChannelType { get; }

	public ReadOnlyMemory<byte> PeerData => ReadOnlyMemory<byte>.Empty;

	public Task Closed => _closed.Task;

	public Stream Stream { get; }

	public SshSessionExit? ProgramExit
	{
		get
		{
			lock (_gate)
			{
				return _exit;
			}
		}
	}

	public Stream GetExtendedDataStream(uint dataType)
	{
		if (dataType != SshExtendedDataTypes.STANDARD_ERROR)
		{
			// No other kind is carried.
			return new MemoryStream([], writable: false);
		}

		lock (_gate)
		{
			return _errorStream ??= new SshBrokerChannelStream(this, dataType);
		}
	}

	public async ValueTask<bool> SendRequestAsync(SshRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request.Name, nameof(request));

		if (request.Name.Length > SshBrokerProtocol.MAXIMUM_NAME || request.Data.Length > SshBrokerProtocol.MAXIMUM_SSH_PAYLOAD)
		{
			// Not sent: no server has to accept it.
			return request.WantReply ? false : throw new SshException("The request is too large.");
		}

		TaskCompletionSource<bool> reply = new(TaskCreationOptions.RunContinuationsAsynchronously);
		await _connection.SendAsync(
			() =>
			{
				lock (_gate)
				{
					ThrowIfClosed();

					if (request.WantReply)
					{
						_replies.Enqueue(reply);
					}

					return SshBrokerProtocol.Request(_number, request.Name, request.WantReply, request.Data);
				}
			},
			cancellationToken).ConfigureAwait(false);

		return !request.WantReply || await reply.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
	}

	public ValueTask CompleteWritesAsync(CancellationToken cancellationToken = default) => _connection.SendAsync(
		() =>
		{
			lock (_gate)
			{
				if (_lost is not null)
				{
					throw _lost;
				}

				if (_eofSent || _closeSent || _closeReceived)
				{
					return null;
				}

				_eofSent = true;

				return SshBrokerProtocol.Frame(SshBrokerProtocol.EOF, _number);
			}
		},
		cancellationToken);

	/// <summary>Writes data as the broker grants room for it.</summary>
	public async ValueTask WriteAsync(uint dataType, ReadOnlyMemory<byte> data, CancellationToken cancellationToken)
	{
		if (dataType != 0)
		{
			throw new NotSupportedException("A client writes no extended data to a shared channel.");
		}

		while (!data.IsEmpty)
		{
			Task changed;
			bool wait;

			lock (_gate)
			{
				ThrowIfCannotWrite();
				changed = _changed.Next;
				wait = _sendWindow == 0;
			}

			if (wait)
			{
				await changed.WaitAsync(cancellationToken).ConfigureAwait(false);

				continue;
			}

			int sent = 0;
			ReadOnlyMemory<byte> rest = data;
			await _connection.SendAsync(
				() =>
				{
					lock (_gate)
					{
						ThrowIfCannotWrite();
						sent = (int)Math.Min(Math.Min(rest.Length, _sendWindow), SshBrokerProtocol.MAXIMUM_DATA);
						_sendWindow -= (uint)sent;

						return sent == 0 ? null : SshBrokerProtocol.Data(_number, 0, rest[..sent]);
					}
				},
				cancellationToken).ConfigureAwait(false);
			data = data[sent..];
		}
	}

	/// <summary>Reads data of one kind, and grants the broker as much again as was taken.</summary>
	public async ValueTask<int> ReadAsync(uint dataType, Memory<byte> buffer, CancellationToken cancellationToken)
	{
		Inbound inbound = dataType == 0 ? _output : _errors;

		while (true)
		{
			Task changed;

			lock (_gate)
			{
				ObjectDisposedException.ThrowIf(_disposed, this);
				changed = _changed.Next;

				if (inbound.Count > 0)
				{
					int count = inbound.Take(buffer.Span);
					_consumed += (uint)count;

					// Also when the broker has no window left, or unread data of the other kind could hold everything up.
					if (_consumed < _window / 2 && _receivable > 0)
					{
						return count;
					}

					_ = GrantConsumedAsync();

					return count;
				}

				if (_lost is not null)
				{
					throw _lost;
				}

				if (_eofReceived || _closeReceived)
				{
					return 0;
				}
			}

			await changed.WaitAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	/// <summary>Grants the broker a window, unless the channel is closing.</summary>
	public ValueTask GrantAsync(uint bytes) => _connection.SendAsync(
		() =>
		{
			lock (_gate)
			{
				if (_closeSent || _closeReceived || _lost is not null || bytes == 0)
				{
					return null;
				}

				_receivable += bytes;

				return SshBrokerProtocol.Window(_number, bytes);
			}
		},
		CancellationToken.None);

	public void Receive(uint dataType, byte[] data)
	{
		bool grant;

		lock (_gate)
		{
			if (data.Length > _receivable || _eofReceived)
			{
				throw new InvalidDataException("The broker sent more than it may.");
			}

			_receivable -= data.Length;

			// Nobody asked for this kind: it is dropped, and its room given back.
			bool discarded = _disposed || (dataType != 0 && _errorStream is null);

			if (!discarded)
			{
				(dataType == 0 ? _output : _errors).Add(data);
			}
			else
			{
				_consumed += (uint)data.Length;
			}

			// With the window used up, what was read before has to be granted now: the data that used it up may be of
			// the kind nobody reads, and then no read comes to grant it.
			grant = discarded || (_receivable == 0 && _consumed > 0);
		}

		_changed.Set();

		if (grant)
		{
			// The reading of the endpoint does not wait for it.
			_ = GrantConsumedAsync();
		}
	}

	public void ReceiveWindow(uint bytes)
	{
		lock (_gate)
		{
			if (bytes > uint.MaxValue - _sendWindow)
			{
				throw new InvalidDataException("The broker granted more than a window holds.");
			}

			_sendWindow += bytes;
		}

		_changed.Set();
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A handler's failure ends nothing.")]
	[SuppressMessage("Roslynator", "RCS1075:Avoid empty catch clause that catches System.Exception", Justification = "There is nothing left to do with the failure.")]
	public void ReceiveRequest(string name, byte[] data)
	{
		SshRequest request = new(name, data, WantReply: false);

		lock (_gate)
		{
			if (name != SshBrokerProtocol.XON_XOFF && _exit is null)
			{
				try
				{
					_exit = SshSessionRequests.ParseExit(request);
				}
				catch (SshException)
				{
					// The server sent an exit report that does not parse; the program ends without one.
				}
			}

			foreach (ISshChannelRequestHandler handler in _handlers.Where(handler => handler.ChannelType == ChannelType && handler.RequestName == name))
			{
				// Off the reading, which a handler that calls on the channel would otherwise hold up.
				_handled = _handled.ContinueWith(
					async _ =>
					{
						try
						{
							await handler.HandleAsync(this, request).ConfigureAwait(false);
						}
						catch (Exception)
						{
							// Nothing is replied to a server request here.
						}
					},
					CancellationToken.None,
					TaskContinuationOptions.None,
					TaskScheduler.Default).Unwrap();
			}
		}
	}

	public void ReceiveReply(bool succeeded)
	{
		TaskCompletionSource<bool>? reply;

		lock (_gate)
		{
			if (!_replies.TryDequeue(out reply))
			{
				throw new InvalidDataException("The broker replied to a request that was not made.");
			}
		}

		reply.TrySetResult(succeeded);
	}

	public void ReceiveEof()
	{
		lock (_gate)
		{
			_eofReceived = true;
		}

		_changed.Set();
	}

	public async ValueTask ReceiveCloseAsync()
	{
		lock (_gate)
		{
			_closeReceived = true;
		}

		await SendCloseAsync().ConfigureAwait(false);
		Fail(new SshException("The channel is closed."));

		lock (_gate)
		{
			// Closed completes after the handlers of the requests that came before.
			_ = _handled.ContinueWith(
				_ => _closed.TrySetResult(),
				CancellationToken.None,
				TaskContinuationOptions.None,
				TaskScheduler.Default);
		}
	}

	/// <summary>The connection ended.</summary>
	/// <param name="error">What the calls fail with.</param>
	/// <param name="gone">Whether the endpoint is gone too, so that no CLOSE follows.</param>
	public void Lose(SshDisconnectedException error, bool gone)
	{
		lock (_gate)
		{
			_lost ??= error;
		}

		Fail(error);

		if (gone)
		{
			_closed.TrySetResult();
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Closing what is gone does nothing.")]
	[SuppressMessage("Roslynator", "RCS1075:Avoid empty catch clause that catches System.Exception", Justification = "There is nothing left to do with the failure.")]
	public async ValueTask DisposeAsync()
	{
		lock (_gate)
		{
			if (_disposed)
			{
				return;
			}

			_disposed = true;
			_output.Clear();
			_errors.Clear();
		}

		try
		{
			await SendCloseAsync().ConfigureAwait(false);
		}
		catch (Exception)
		{
			// The endpoint is gone, and the channel with it.
		}

		Fail(new ObjectDisposedException(nameof(ISshChannel)));
	}

	private ValueTask SendCloseAsync() => _connection.SendAsync(
		() =>
		{
			lock (_gate)
			{
				if (_closeSent || _lost is { } && _closed.Task.IsCompleted)
				{
					return null;
				}

				_closeSent = true;

				return SshBrokerProtocol.Frame(SshBrokerProtocol.CLOSE, _number);
			}
		},
		CancellationToken.None);

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A grant for what is gone does nothing.")]
	[SuppressMessage("Roslynator", "RCS1075:Avoid empty catch clause that catches System.Exception", Justification = "There is nothing left to do with the failure.")]
	private async Task GrantConsumedAsync()
	{
		// Not on the caller's way, which may hold the lock.
		await Task.Yield();
		uint bytes;

		lock (_gate)
		{
			bytes = _consumed;
			_consumed = 0;
		}

		try
		{
			await GrantAsync(bytes).ConfigureAwait(false);
		}
		catch (Exception)
		{
			// The endpoint is gone; the read that follows says so.
		}
	}

	private void Fail(Exception error)
	{
		TaskCompletionSource<bool>[] waiting;

		lock (_gate)
		{
			waiting = [.. _replies];
			_replies.Clear();
		}

		foreach (TaskCompletionSource<bool> reply in waiting)
		{
			reply.TrySetException(error);
		}

		_changed.Set();
	}

	// The caller holds the lock. A lost connection is said before a closed channel.
	private void ThrowIfClosed()
	{
		if (_lost is not null)
		{
			throw _lost;
		}

		ObjectDisposedException.ThrowIf(_disposed, this);

		if (_closeSent || _closeReceived)
		{
			throw new SshException("The channel is closed.");
		}
	}

	private void ThrowIfCannotWrite()
	{
		ThrowIfClosed();

		if (_eofSent)
		{
			throw new InvalidOperationException("The writing side of the channel is complete.");
		}
	}

	/// <summary>The data of one kind that waits to be read, which the window bounds.</summary>
	private sealed class Inbound
	{
		private readonly Queue<byte[]> _blocks = new();
		private int _offset;

		public int Count { get; private set; }

		public void Add(byte[] block)
		{
			_blocks.Enqueue(block);
			Count += block.Length;
		}

		public int Take(Span<byte> buffer)
		{
			int taken = 0;

			while (taken < buffer.Length && _blocks.TryPeek(out byte[]? block))
			{
				int count = Math.Min(buffer.Length - taken, block.Length - _offset);
				block.AsSpan(_offset, count).CopyTo(buffer[taken..]);
				taken += count;
				_offset += count;

				if (_offset == block.Length)
				{
					_blocks.Dequeue();
					_offset = 0;
				}
			}

			Count -= taken;

			return taken;
		}

		public void Clear()
		{
			_blocks.Clear();
			_offset = 0;
			Count = 0;
		}
	}
}
