// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0005 // The neutral channel contract is experimental; this package implements it in memory.

namespace GoldBull.NetTiller.Testing;

/// <summary>One direction of an in-memory channel: what was written and not yet read, each part with the moment it arrives.</summary>
internal sealed class ChannelPipe(TimeProvider clock, TimeSpan latency, Action lose)
{
	// One delegate for every use of the lost connection.
	private static readonly Func<Exception> _lost = Lost;

	private readonly Lock _gate = new();

	private readonly Queue<Part> _parts = new();

	private TaskCompletionSource _changed = new(TaskCreationOptions.RunContinuationsAsynchronously);

	private Func<Exception>? _readFailure;

	private Func<Exception>? _writeFailure;

	private long _lastArrival;

	private long _unread;

	private bool _ended;

	/// <summary>Adds bytes.</summary>
	/// <returns>The number of bytes that were written and not yet read.</returns>
	public long Write(byte[] data, TimeSpan delay)
	{
		lock (_gate)
		{
			ThrowIfCannotWrite();
			Add(new Part(data, Arrival(delay), IsLoss: false));
			return _unread += data.Length;
		}
	}

	/// <summary>Ends the direction after what is already written; calling it again does nothing.</summary>
	public void Complete()
	{
		lock (_gate)
		{
			if (!_ended && _writeFailure is null)
			{
				Add(new Part(null, Arrival(TimeSpan.Zero), IsLoss: false));
			}

			_ended = true;
		}
	}

	/// <summary>Loses the connection when the reader arrives here.</summary>
	public void CompleteWithLoss()
	{
		lock (_gate)
		{
			ThrowIfCannotWrite();
			Add(new Part(null, Arrival(TimeSpan.Zero), IsLoss: true));
			_writeFailure = _lost;
		}
	}

	/// <summary>Drops what is unread and fails both ends from now on: the reader with its first failure, the writer as a lost connection.</summary>
	public void Fail(Func<Exception> read)
	{
		lock (_gate)
		{
			_readFailure ??= read;
			_writeFailure = _lost;
			_parts.Clear();
			Signal();
		}
	}

	public async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken)
	{
		while (true)
		{
			cancellationToken.ThrowIfCancellationRequested();
			Task changed;
			TimeSpan wait = Timeout.InfiniteTimeSpan;
			bool loss = false;

			lock (_gate)
			{
				if (_readFailure is not null)
				{
					throw _readFailure();
				}

				if (_parts.TryPeek(out Part? part))
				{
					long now = clock.GetTimestamp();
					if (part.Arrival > now)
					{
						wait = clock.GetElapsedTime(now, part.Arrival);
					}
					else if (part.IsLoss)
					{
						loss = true;
					}
					else
					{
						return Take(part, buffer.Span);
					}
				}

				changed = _changed.Task;
			}

			if (loss)
			{
				lose();
				continue;
			}

			try
			{
				await changed.WaitAsync(wait, clock, cancellationToken).ConfigureAwait(false);
			}
			catch (TimeoutException)
			{
				// The moment of the next part was reached.
			}
		}
	}

	/// <summary>Drops what is unread and fails both ends as a lost connection.</summary>
	public void Sever() => Fail(_lost);

	internal static Exception Lost() => new DeviceConnectionException("The in-memory channel lost its connection.");

	// A part without data is the end of the direction and stays, so that every later read returns zero.
	private int Take(Part part, Span<byte> buffer)
	{
		if (part.Data is null)
		{
			return 0;
		}

		int count = Math.Min(buffer.Length, part.Data.Length - part.Offset);
		part.Data.AsSpan(part.Offset, count).CopyTo(buffer);
		part.Offset += count;
		_unread -= count;
		if (part.Offset == part.Data.Length)
		{
			_ = _parts.Dequeue();
		}

		return count;
	}

	private long Arrival(TimeSpan delay) =>
		_lastArrival = Math.Max(_lastArrival, clock.GetTimestamp() + (long)((latency + delay).TotalSeconds * clock.TimestampFrequency));

	private void Add(Part part)
	{
		_parts.Enqueue(part);
		Signal();
	}

	private void ThrowIfCannotWrite()
	{
		if (_writeFailure is not null)
		{
			throw _writeFailure();
		}

		if (_ended)
		{
			throw new InvalidOperationException("The writing direction of the channel was completed.");
		}
	}

	private void Signal()
	{
		TaskCompletionSource changed = _changed;
		_changed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		changed.SetResult();
	}

	private sealed record Part(byte[]? Data, long Arrival, bool IsLoss)
	{
		public int Offset { get; set; }
	}
}
