// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Server.Hosting;

namespace GoldBull.Ssh.Server.Admin;

/// <summary>A watch: the output of one connection in a buffer of a fixed size, which a stream reads.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal sealed class SshSessionWatch : ISshSessionWatch, ISshSessionOutputObserver
{
	// Further losses are added to the last entry, so that a watcher that reads now and then does not grow the list.
	private const int MAXIMUM_GAPS = 1024;

	private readonly Lock _gate = new();
	private readonly List<SshSessionWatchGap> _gaps = [];
	private readonly Func<Task> _end;
	private byte[] _ring;
	private int _first;
	private int _count;
	private long _read;
	private bool _ended;
	private bool _disposed;
	private TaskCompletionSource _changed = new(TaskCreationOptions.RunContinuationsAsynchronously);
	private IDisposable? _observation;
	private Task? _ending;

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The stream holds nothing of its own.")]
	public SshSessionWatch(string connectionId, int capacity, Func<Task> end)
	{
		ConnectionId = connectionId;
		_ring = new byte[capacity];
		_end = end;
		Output = new WatchStream(this);
	}

	public string ConnectionId { get; }

	public Stream Output { get; }

	public IReadOnlyList<SshSessionWatchGap> Gaps
	{
		get
		{
			lock (_gate)
			{
				return [.. _gaps];
			}
		}
	}

	public void Observes(IDisposable observation)
	{
		lock (_gate)
		{
			if (!_disposed)
			{
				_observation = observation;

				return;
			}
		}

		observation.Dispose();
	}

	public void OnOutput(ReadOnlySpan<byte> data)
	{
		lock (_gate)
		{
			if (_disposed || data.IsEmpty)
			{
				return;
			}

			// The oldest goes first: what is held, then the start of what is new.
			long lost = Math.Max(0, (long)_count + data.Length - _ring.Length);

			if (lost > 0)
			{
				int held = (int)Math.Min(lost, _count);
				_first = (_first + held) % _ring.Length;
				_count -= held;
				data = data[(int)(lost - held)..];
				Lose(lost);
			}

			int end = (_first + _count) % _ring.Length;
			int part = Math.Min(data.Length, _ring.Length - end);
			data[..part].CopyTo(_ring.AsSpan(end));
			data[part..].CopyTo(_ring);
			_count += data.Length;
			_ = _changed.TrySetResult();
		}
	}

	public void OnEnded()
	{
		lock (_gate)
		{
			_ended = true;
			_ = _changed.TrySetResult();
		}

		_ = EndAsync();
	}

	public async ValueTask DisposeAsync()
	{
		IDisposable? observation;

		lock (_gate)
		{
			_disposed = true;
			_ring = [];
			_count = 0;
			observation = _observation;
			_observation = null;
			_ = _changed.TrySetResult();
		}

		observation?.Dispose();
		await EndAsync().ConfigureAwait(false);
	}

	// Once, whether the session ended first or the watch was disposed.
	private Task EndAsync()
	{
		lock (_gate)
		{
			return _ending ??= Task.Run(_end);
		}
	}

	private void Lose(long length)
	{
		if (_gaps.Count > 0 && (_gaps[^1].Position == _read || _gaps.Count == MAXIMUM_GAPS))
		{
			_gaps[^1] = _gaps[^1] with { Length = _gaps[^1].Length + length };
		}
		else
		{
			_gaps.Add(new SshSessionWatchGap(_read, length));
		}
	}

	private async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken)
	{
		while (true)
		{
			Task changed;

			lock (_gate)
			{
				if (_count > 0)
				{
					int count = Math.Min(Math.Min(buffer.Length, _count), _ring.Length - _first);
					_ring.AsSpan(_first, count).CopyTo(buffer.Span);
					_first = (_first + count) % _ring.Length;
					_count -= count;
					_read += count;

					return count;
				}

				if (_ended || _disposed || buffer.IsEmpty)
				{
					return 0;
				}

				if (_changed.Task.IsCompleted)
				{
					_changed = new(TaskCreationOptions.RunContinuationsAsynchronously);
				}

				changed = _changed.Task;
			}

			await changed.WaitAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	private sealed class WatchStream(SshSessionWatch watch) : Stream
	{
		public override bool CanRead => true;

		public override bool CanSeek => false;

		public override bool CanWrite => false;

		public override long Length => throw new NotSupportedException();

		public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

		public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
			watch.ReadAsync(buffer, cancellationToken);

		public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
		{
			ValidateBufferArguments(buffer, offset, count);

			return watch.ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
		}

		public override int Read(byte[] buffer, int offset, int count) => ReadAsync(buffer, offset, count, CancellationToken.None).GetAwaiter().GetResult();

		public override void Flush()
		{
		}

		public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

		public override void SetLength(long value) => throw new NotSupportedException();

		public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException("A watch only reads.");
	}
}
