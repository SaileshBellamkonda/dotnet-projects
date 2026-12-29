// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Protocol.Transport;

namespace GoldBull.Ssh.Protocol.Connection;

// Data, extended data and the two windows.
// Specification: RFC 4254 section 5.2; RFC 8308 section 3.3.
internal sealed partial class SshChannel
{
	// RFC 4253 section 6.1: every implementation takes a packet of this much data; more is not sent, whatever a peer says.
	private const int MAXIMUM_SENT_DATA = 32 * 1024;

	private readonly SshChannelBuffer _data = new();
	private readonly Dictionary<uint, (SshChannelBuffer Buffer, SshChannelStream Stream)> _extended = [];
	private uint _sendWindow;
	private int _maximumSent;
	private uint _receiveWindow;
	private uint _consumed;
	private bool _adjusting;

	public Stream GetExtendedDataStream(uint dataType)
	{
		lock (_gate)
		{
			if (!_extended.TryGetValue(dataType, out (SshChannelBuffer Buffer, SshChannelStream Stream) extended))
			{
				SshChannelBuffer buffer = new() { Discarding = _disposed };
				extended = (buffer, new SshChannelStream(this, dataType, buffer));
				_extended.Add(dataType, extended);
			}

			return extended.Stream;
		}
	}

	/// <summary>Reads what has arrived, or waits for it. Takes the lock.</summary>
	public async ValueTask<int> ReadAsync(SshChannelBuffer buffer, Memory<byte> destination, CancellationToken cancellationToken)
	{
		while (true)
		{
			cancellationToken.ThrowIfCancellationRequested();
			Task changed;

			lock (_gate)
			{
				ObjectDisposedException.ThrowIf(_disposed || buffer.Discarding, this);

				if (buffer.Length > 0)
				{
					int count = buffer.Read(destination.Span);
					_connection.Buffered(-count);
					Consume((uint)count);
					ReleaseIfDrained();

					return count;
				}

				if (_peerEof)
				{
					return 0;
				}

				ThrowIfEnded();
				changed = _changed.Task;
			}

			await changed.WaitAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	/// <summary>Sends data as the peer's window and packet size allow, and waits for more window. Takes the lock.</summary>
	public async ValueTask WriteAsync(uint? dataType, SshChannelBuffer buffer, ReadOnlyMemory<byte> source, CancellationToken cancellationToken)
	{
		while (true)
		{
			cancellationToken.ThrowIfCancellationRequested();
			Task wait;

			lock (_gate)
			{
				ObjectDisposedException.ThrowIf(_disposed || buffer.Discarding, this);
				ThrowIfCannotSend();

				if (_eofSent)
				{
					throw new InvalidOperationException("The end of file was sent: nothing more can be written.");
				}

				if (source.IsEmpty)
				{
					return;
				}

				int count = Math.Min(source.Length, _maximumSent);

				if (_connection.IsFlowControlled)
				{
					count = (int)Math.Min((uint)count, _sendWindow);
					_sendWindow -= (uint)count;
				}

				if (count > 0)
				{
					_connection.Active(this);
					byte number = dataType is null ? SshMessageNumbers.CHANNEL_DATA : SshMessageNumbers.CHANNEL_EXTENDED_DATA;
					wait = _connection.Send(number, SshConnectionMessages.Data(_peerNumber, dataType, source.Span[..count]));
					source = source[count..];
				}
				else
				{
					wait = _changed.Task;
				}
			}

			await wait.WaitAsync(cancellationToken).ConfigureAwait(false);

			if (source.IsEmpty)
			{
				return;
			}
		}
	}

	/// <summary>Stops reading and writing one type of extended data. Takes the lock.</summary>
	public void Discard(SshChannelBuffer buffer)
	{
		lock (_gate)
		{
			int unread = buffer.Length;
			buffer.Discarding = true;
			buffer.Clear();
			_connection.Buffered(-unread);
			Consume((uint)unread);
			Signal();
			ReleaseIfDrained();
		}
	}

	public void ReceiveWindowAdjust(uint count)
	{
		// RFC 8308 section 3.3: without flow control an adjustment means nothing.
		// Gap CON-G14.
		if (!_connection.IsFlowControlled || count == 0)
		{
			return;
		}

		if (count > uint.MaxValue - _sendWindow)
		{
			// Gap CON-G1.
			throw SshTransport.Violation("A window adjustment goes beyond the largest window.");
		}

		_sendWindow += count;
		Signal();
	}

	public void ReceiveData(uint? dataType, ReadOnlySpan<byte> data)
	{
		if (_peerEof)
		{
			// Gap CON-G3.
			throw SshTransport.Violation("Data came after the end of file.");
		}

		// Gap CON-G1.
		if ((uint)data.Length > MaximumReceived)
		{
			throw SshConnection.Exceeded("channel packet size");
		}

		if (_connection.IsFlowControlled)
		{
			if ((uint)data.Length > _receiveWindow)
			{
				throw SshConnection.Exceeded("channel window");
			}

			_receiveWindow -= (uint)data.Length;
		}

		// What was on its way when this side closed is dropped.
		if (data.IsEmpty || _disposed)
		{
			return;
		}

		_connection.Active(this);
		SshChannelBuffer? buffer = dataType is null ? _data : _extended.GetValueOrDefault(dataType.Value).Buffer;

		if (buffer is null || buffer.Discarding)
		{
			Consume((uint)data.Length);

			return;
		}

		buffer.Append(data);
		_connection.Buffered(data.Length);
		Signal();
	}

	// The peer gets window again as its data is taken, in steps of half a window so that adjustments stay few.
	private void Consume(uint count)
	{
		if (!_connection.IsFlowControlled || _closeSent || _peerEof)
		{
			return;
		}

		_consumed += count;
		Adjust();
	}

	// One adjustment waits to be sent at a time and what is consumed meanwhile is added up for the next, so a peer that
	// does not read leaves at most one for a channel.
	private void Adjust()
	{
		if (_adjusting || _closeSent || _peerEof || _consumed == 0 || _consumed < WindowSize / 2)
		{
			return;
		}

		// Settled before the send is watched: a send that is over already continues right here.
		byte[] adjustment = SshConnectionMessages.WindowAdjust(_peerNumber, _consumed);
		_receiveWindow += _consumed;
		_consumed = 0;
		_adjusting = true;
		_ = AdjustedAsync(_connection.Send(SshMessageNumbers.CHANNEL_WINDOW_ADJUST, adjustment));
	}

	private async Task AdjustedAsync(Task sent)
	{
		// It fails only with the connection, and then nothing more is sent.
		await sent.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);

		if (sent.IsCompletedSuccessfully)
		{
			lock (_gate)
			{
				_adjusting = false;
				Adjust();
			}
		}
	}

	private bool HasUnread() => _data.Length > 0 || _extended.Values.Any(static extended => extended.Buffer.Length > 0);

	private void ClearBuffers()
	{
		_connection.Buffered(-_data.Length);
		_data.Clear();

		foreach ((SshChannelBuffer buffer, _) in _extended.Values)
		{
			_connection.Buffered(-buffer.Length);
			buffer.Clear();
		}
	}
}
