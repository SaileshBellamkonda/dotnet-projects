// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Threading.Channels;

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// The bounded hand-over point between the thread that receives the data of a channel and the code that reads it: bytes go in without ever blocking the receiver, and the reader waits
/// for them asynchronously.
/// </summary>
/// <remarks>
/// <para>
/// The SSH library has no receive back pressure: it re-opens the window of the channel before the data reaches the reader, so a device can send at wire speed to a reader that does not keep up.
/// The buffer therefore never blocks the receiver (stalling it would also stall the keep-alives and the close of every other channel of the connection); it enforces its limit instead. When
/// more than <c>maxBytes</c> are waiting to be read the buffer drops the backlog and every later byte, completes, and the next read fails with a
/// <see cref="DeviceOutputLimitExceededException"/> that names the limit and none of the data. The owner of the buffer closes the channel when <see cref="TryWrite"/> reports the overflow.
/// </para>
/// <para>
/// <see cref="TryWrite"/> and <see cref="Complete"/> belong to one producer at a time; <see cref="ReadAsync"/> belongs to one consumer.
/// </para>
/// </remarks>
internal sealed class SshChannelBuffer
{
	private readonly Channel<byte[]> _chunks = Channel.CreateUnbounded<byte[]>(new UnboundedChannelOptions
	{
		SingleReader = true,
		SingleWriter = true,
		AllowSynchronousContinuations = false,
	});

	private readonly int _maxBytes;

	// Bytes queued and not yet read: incremented before a chunk is queued and decremented after it was read, so it never under-reports what the channel holds.
	private long _queuedBytes;

	private int _overflowed;

	private byte[]? _current;

	private int _offset;

	private Exception? _failure;

	/// <summary>Initializes a new instance of the <see cref="SshChannelBuffer"/> class.</summary>
	/// <param name="maxBytes">The most bytes that may wait to be read.</param>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="maxBytes"/> is less than 1.</exception>
	internal SshChannelBuffer(int maxBytes)
	{
		ArgumentOutOfRangeException.ThrowIfLessThan(maxBytes, 1);

		_maxBytes = maxBytes;
	}

	/// <summary>Gets whether more bytes arrived than the buffer may hold.</summary>
	/// <value><see langword="true"/> once the limit was exceeded; it never becomes <see langword="false"/> again.</value>
	internal bool IsOverflowed => Volatile.Read(ref _overflowed) != 0;

	/// <summary>Queues received bytes.</summary>
	/// <param name="data">The bytes just received, in order.</param>
	/// <returns><see langword="true"/> when queued; <see langword="false"/> when the limit was exceeded (the bytes and the backlog are dropped and the buffer is complete).</returns>
	/// <remarks>Never blocks.</remarks>
	internal bool TryWrite(ReadOnlySpan<byte> data)
	{
		if (IsOverflowed)
		{
			return false;
		}

		if (data.IsEmpty)
		{
			return true;
		}

		if (Interlocked.Add(ref _queuedBytes, data.Length) > _maxBytes)
		{
			Volatile.Write(ref _overflowed, 1);
			_ = _chunks.Writer.TryComplete();
			return false;
		}

		_ = _chunks.Writer.TryWrite(data.ToArray());
		return true;
	}

	/// <summary>Marks the buffer complete: bytes already queued stay readable, then reads return zero.</summary>
	/// <param name="failure">The reason the data ended abnormally, which the reader gets after the queued bytes; <see langword="null"/> for a normal end.</param>
	internal void Complete(Exception? failure = null)
	{
		if (failure is not null)
		{
			_ = Interlocked.CompareExchange(ref _failure, failure, null);
		}

		_ = _chunks.Writer.TryComplete();
	}

	/// <summary>Reads queued bytes, waiting until some arrive or the buffer is complete.</summary>
	/// <param name="destination">Where the bytes go.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the number of bytes read; zero when the buffer is complete and empty.</returns>
	/// <exception cref="DeviceOutputLimitExceededException">The limit was exceeded; the data was dropped.</exception>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
	/// <remarks>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</remarks>
	internal async ValueTask<int> ReadAsync(Memory<byte> destination, CancellationToken cancellationToken)
	{
		if (destination.IsEmpty)
		{
			return 0;
		}

		while (true)
		{
			ThrowIfOverflowed();

			if (_current is not null)
			{
				int count = Math.Min(destination.Length, _current.Length - _offset);
				_current.AsMemory(_offset, count).CopyTo(destination);
				_offset += count;
				_ = Interlocked.Add(ref _queuedBytes, -count);
				if (_offset == _current.Length)
				{
					_current = null;
				}

				return count;
			}

			if (_chunks.Reader.TryRead(out byte[]? chunk))
			{
				_current = chunk;
				_offset = 0;
				continue;
			}

			if (!await _chunks.Reader.WaitToReadAsync(cancellationToken).ConfigureAwait(false))
			{
				ThrowIfOverflowed();
				if (Volatile.Read(ref _failure) is { } failure)
				{
					throw failure;
				}

				return 0;
			}
		}
	}

	private void ThrowIfOverflowed()
	{
		if (!IsOverflowed)
		{
			return;
		}

		// Free the backlog: the consumer is the only reader and will not use this data.
		_current = null;
		while (_chunks.Reader.TryRead(out _))
		{
		}

		Volatile.Write(ref _queuedBytes, 0);
		throw new DeviceOutputLimitExceededException(
			$"The device sent more data on this channel than can be buffered ({_maxBytes} bytes) while it was not being read. The data was discarded and the channel cannot be used any more.")
		{
			Limit = _maxBytes,
		};
	}
}
