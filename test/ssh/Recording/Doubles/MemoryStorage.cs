// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Runtime.CompilerServices;

namespace GoldBull.Ssh.Recording.Doubles;

/// <summary>
/// Keeps parts in memory, or only counts their bytes. Writing can be made to fail, or to take a while on the given
/// clock. A write that still waits when <paramref name="abandoned"/> is cancelled fails, so that a test that timed out
/// can dispose what it built: the recorder itself cancels no write.
/// </summary>
internal sealed class MemoryStorage(bool keep = true, TimeProvider? clock = null, TimeSpan delay = default, CancellationToken abandoned = default) : ISshRecordingStorage
{
	private readonly ConcurrentDictionary<string, Part> _parts = new(StringComparer.Ordinal);
	private readonly bool _keep = keep;
	private readonly TimeProvider? _clock = clock;
	private readonly TimeSpan _delay = delay;
	private readonly CancellationToken _abandoned = abandoned;
	private readonly TaskCompletionSource _closing = new(TaskCreationOptions.RunContinuationsAsynchronously);
	private TaskCompletionSource? _held;
	private long _written;
	private long _waits;

	/// <summary>Gets or sets a value that indicates whether every write from now on fails.</summary>
	public bool Fails { get; set; }

	public long Written => Interlocked.Read(ref _written);

	/// <summary>Gets how many writes have begun to wait for the clock.</summary>
	public long Waits => Interlocked.Read(ref _waits);

	/// <summary>Gets a task that completes when a part that is held is being closed.</summary>
	public Task Closing => _closing.Task;

	/// <summary>Holds every part that is closed from now on, until the returned source completes.</summary>
	public TaskCompletionSource HoldClosing() => _held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

	/// <summary>Gets the length of each part, in the order of their names.</summary>
	public IReadOnlyList<long> Lengths => [.. _parts.OrderBy(static part => part.Key, StringComparer.Ordinal).Select(static part => part.Value.Count)];

	/// <summary>Returns the bytes of each part, in the order of their names.</summary>
	public IReadOnlyList<Stream> Parts() =>
		[.. _parts.OrderBy(static part => part.Key, StringComparer.Ordinal).Select(static part => new MemoryStream(part.Value.Content.ToArray()))];

	public ValueTask VerifyAsync(CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

	public ValueTask<Stream> CreatePartAsync(string name, CancellationToken cancellationToken = default)
	{
		Part part = new(this);
		Assert.True(_parts.TryAdd(name, part), "A part was created twice.");

		return ValueTask.FromResult<Stream>(part);
	}

	public async IAsyncEnumerable<string> ListPartsAsync([EnumeratorCancellation] CancellationToken cancellationToken = default)
	{
		await Task.Yield();

		foreach (string name in _parts.Keys)
		{
			yield return name;
		}
	}

	public ValueTask<Stream> OpenPartAsync(string name, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult<Stream>(new MemoryStream(_parts[name].Content.ToArray()));

	public ValueTask DeletePartAsync(string name, CancellationToken cancellationToken = default)
	{
		_parts.TryRemove(name, out _);

		return ValueTask.CompletedTask;
	}

	private sealed class Part(MemoryStorage storage) : Stream
	{
		private long _count;

		public MemoryStream Content { get; } = new();

		public long Count => Interlocked.Read(ref _count);

		public override bool CanRead => false;

		public override bool CanSeek => false;

		public override bool CanWrite => true;

		public override long Length => Count;

		public override long Position { get => Count; set => throw new NotSupportedException(); }

		public override void Flush()
		{
		}

		public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

		public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

		public override void SetLength(long value) => throw new NotSupportedException();

		public override void Write(byte[] buffer, int offset, int count) => Append(buffer.AsSpan(offset, count));

		public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
		{
			if (storage._clock is not null)
			{
				Task wait = Task.Delay(storage._delay, storage._clock, storage._abandoned);
				Interlocked.Increment(ref storage._waits);
				await wait.WaitAsync(cancellationToken);
			}

			Append(buffer.Span);
		}

		public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
			WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

		private void Append(ReadOnlySpan<byte> data)
		{
			if (storage.Fails)
			{
				throw new IOException("There is no space left on the device.");
			}

			if (storage._keep)
			{
				Content.Write(data);
			}

			Interlocked.Add(ref _count, data.Length);
			Interlocked.Add(ref storage._written, data.Length);
		}

		public override async ValueTask DisposeAsync()
		{
			if (storage._held is { } held)
			{
				storage._closing.TrySetResult();
				await held.Task;
			}

			await base.DisposeAsync();
		}

		// The content stays readable after the recorder has closed the part.
		protected override void Dispose(bool disposing) => base.Dispose(disposing);
	}
}
