// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.TestKit.InMemory;

/// <summary>
/// One direction of an in-memory connection, with the faults a test can put on it.
/// </summary>
/// <remarks>
/// <para>
/// Without faults the link delivers every byte, in order. A test can split what each read returns, hold written bytes
/// back for a time, end the stream early and abort it. Byte counts are counted from the start of the connection.
/// </para>
/// <para>
/// A write waits while <see cref="Capacity"/> bytes are unread, so a test that stops reading stops the writer.
/// </para>
/// <para>
/// Specification: RFC 4253 section 4. The faults are GoldBull design.
/// </para>
/// </remarks>
public sealed class InMemoryLink
{
	private const int DEFAULT_CAPACITY = 1024 * 1024;

	private readonly Lock _gate = new();
	private readonly Queue<Segment> _segments = new();
	private readonly TimeProvider _timeProvider;
	private TaskCompletionSource _changed = NewSignal();
	private int[] _readSizes = [];
	private int _nextReadSize;
	private long _buffered;
	private long _bytesWritten;
	private long _bytesRead;
	private long? _endAfter;
	private long? _abortAfter;
	private bool _writerCompleted;
	private bool _readerClosed;
	private bool _aborted;

	internal InMemoryLink(TimeProvider timeProvider) => _timeProvider = timeProvider;

	/// <summary>Gets or sets the time that bytes written from now on are held back before a read can take them.</summary>
	/// <value>Zero, the default, delivers at once. The time passes on the <see cref="TimeProvider"/> of the pair.</value>
	public TimeSpan Delay { get; set; }

	/// <summary>Gets or sets the number of unread bytes at which a write waits.</summary>
	/// <value>One mebibyte by default.</value>
	public int Capacity { get; set; } = DEFAULT_CAPACITY;

	/// <summary>Gets the number of bytes the link has taken from the writer.</summary>
	/// <value>Bytes dropped by <see cref="EndAfter"/> are not counted.</value>
	public long BytesWritten
	{
		get
		{
			lock (_gate)
			{
				return _bytesWritten;
			}
		}
	}

	/// <summary>Gets the number of bytes reads have returned.</summary>
	/// <value>The count since the start of the connection.</value>
	public long BytesRead
	{
		get
		{
			lock (_gate)
			{
				return _bytesRead;
			}
		}
	}

	/// <summary>Sets the largest number of bytes each following read returns.</summary>
	/// <param name="sizes">
	/// The sizes, used in turn and then again from the first: <c>[1]</c> delivers one byte per read. No size removes the
	/// limit.
	/// </param>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when a size is not positive.</exception>
	public void SetReadSizes(params ReadOnlySpan<int> sizes)
	{
		foreach (int size in sizes)
		{
			ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size, nameof(sizes));
		}

		lock (_gate)
		{
			_readSizes = sizes.ToArray();
			_nextReadSize = 0;
		}
	}

	/// <summary>
	/// Truncates the stream: the reader gets <paramref name="byteCount"/> bytes and then end of file. The writer is not
	/// told; what it writes beyond the count is dropped.
	/// </summary>
	/// <param name="byteCount">The number of bytes that get through, not fewer than <see cref="BytesWritten"/>.</param>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when more bytes than that have been written.</exception>
	public void EndAfter(long byteCount)
	{
		lock (_gate)
		{
			ArgumentOutOfRangeException.ThrowIfLessThan(byteCount, _bytesWritten);
			_endAfter = byteCount;
			Signal();
		}
	}

	/// <summary>
	/// Breaks the link at a byte: the reader gets <paramref name="byteCount"/> bytes and then
	/// <see cref="IOException"/>, and a write that goes beyond the count throws it too.
	/// </summary>
	/// <param name="byteCount">The number of bytes that get through, not fewer than <see cref="BytesWritten"/>.</param>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when more bytes than that have been written.</exception>
	public void AbortAfter(long byteCount)
	{
		lock (_gate)
		{
			ArgumentOutOfRangeException.ThrowIfLessThan(byteCount, _bytesWritten);
			_abortAfter = byteCount;
			Signal();
		}
	}

	/// <summary>
	/// Breaks the link now: unread bytes are lost, and pending and later reads and writes throw <see cref="IOException"/>.
	/// </summary>
	public void Abort()
	{
		lock (_gate)
		{
			_aborted = true;
			Discard();
			Signal();
		}
	}

	internal async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();

		while (true)
		{
			Task changed;

			lock (_gate)
			{
				ThrowIfNotWritable();

				if (buffer.IsEmpty)
				{
					return;
				}

				buffer = buffer[Accept(buffer.Span)..];

				if (_endAfter is long end && _bytesWritten >= end)
				{
					return;
				}

				if (buffer.IsEmpty)
				{
					return;
				}

				if (_abortAfter is long abort && _bytesWritten >= abort)
				{
					throw new IOException("The in-memory link was aborted.");
				}

				changed = _changed.Task;
			}

			await changed.WaitAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	internal async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();

		while (true)
		{
			Task changed;

			lock (_gate)
			{
				if (_aborted)
				{
					throw new IOException("The in-memory link was aborted.");
				}

				ObjectDisposedException.ThrowIf(_readerClosed, this);

				if (_segments.TryPeek(out Segment? head))
				{
					if (head.Released)
					{
						return Take(buffer.Span);
					}
				}
				else if (_abortAfter is long abort && _bytesWritten >= abort)
				{
					throw new IOException("The in-memory link was aborted.");
				}
				else if (_writerCompleted || (_endAfter is long end && _bytesWritten >= end))
				{
					return 0;
				}

				changed = _changed.Task;
			}

			await changed.WaitAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	internal void CompleteWriter()
	{
		lock (_gate)
		{
			_writerCompleted = true;
			Signal();
		}
	}

	internal void CloseReader()
	{
		lock (_gate)
		{
			_readerClosed = true;
			Discard();
			Signal();
		}
	}

	private static TaskCompletionSource NewSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

	private void ThrowIfNotWritable()
	{
		if (_aborted)
		{
			throw new IOException("The in-memory link was aborted.");
		}

		if (_writerCompleted)
		{
			throw new IOException("Writing to this direction has ended.");
		}

		if (_readerClosed)
		{
			throw new IOException("The other end of the in-memory link is closed.");
		}

		if (_abortAfter is long abort && _bytesWritten >= abort)
		{
			throw new IOException("The in-memory link was aborted.");
		}
	}

	private int Accept(ReadOnlySpan<byte> data)
	{
		long room = Math.Min(Capacity - _buffered, Math.Min(_endAfter ?? long.MaxValue, _abortAfter ?? long.MaxValue) - _bytesWritten);
		int count = (int)Math.Clamp(room, 0, data.Length);

		if (count == 0)
		{
			return 0;
		}

		Segment segment = new(data[..count].ToArray());

		if (Delay > TimeSpan.Zero)
		{
			segment.Timer = _timeProvider.CreateTimer(_ => Release(segment), null, Delay, Timeout.InfiniteTimeSpan);
		}
		else
		{
			segment.Released = true;
		}

		_segments.Enqueue(segment);
		_buffered += count;
		_bytesWritten += count;
		Signal();

		return count;
	}

	private int Take(Span<byte> buffer)
	{
		int limit = buffer.Length;

		// A zero-byte read only waits for data, so it does not use up a read size.
		if (limit > 0 && _readSizes.Length > 0)
		{
			limit = Math.Min(limit, _readSizes[_nextReadSize]);
			_nextReadSize = (_nextReadSize + 1) % _readSizes.Length;
		}

		int copied = 0;

		while (copied < limit && _segments.TryPeek(out Segment? head) && head.Released)
		{
			int count = Math.Min(limit - copied, head.Data.Length - head.Offset);
			head.Data.AsSpan(head.Offset, count).CopyTo(buffer[copied..]);
			head.Offset += count;
			copied += count;

			if (head.Offset == head.Data.Length)
			{
				_segments.Dequeue().Timer?.Dispose();
			}
		}

		_buffered -= copied;
		_bytesRead += copied;
		Signal();

		return copied;
	}

	private void Release(Segment segment)
	{
		lock (_gate)
		{
			segment.Released = true;
			Signal();
		}
	}

	private void Discard()
	{
		while (_segments.TryDequeue(out Segment? segment))
		{
			segment.Timer?.Dispose();
		}

		_buffered = 0;
	}

	private void Signal()
	{
		TaskCompletionSource changed = _changed;
		_changed = NewSignal();
		changed.TrySetResult();
	}

	private sealed class Segment(byte[] data)
	{
		public byte[] Data { get; } = data;

		public int Offset { get; set; }

		public bool Released { get; set; }

		public ITimer? Timer { get; set; }
	}
}
