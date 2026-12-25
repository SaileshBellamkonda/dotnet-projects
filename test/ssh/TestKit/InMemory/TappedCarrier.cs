// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Net;

namespace GoldBull.Ssh.TestKit.InMemory;

/// <summary>
/// A carrier around another one that keeps what was read through it, can move few bytes at a time and can end in the
/// middle of what arrives.
/// </summary>
public sealed class TappedCarrier : ISshCarrier
{
	private readonly ISshCarrier _inner;
	private readonly TapStream _stream;
	private readonly ConcurrentQueue<byte> _seen = new();
	private volatile bool _cut;
	private volatile TaskCompletionSource? _hold;

	/// <summary>Initializes a new instance of the <see cref="TappedCarrier"/> class.</summary>
	/// <param name="inner">The carrier under it, which it takes over.</param>
	public TappedCarrier(ISshCarrier inner)
	{
		ArgumentNullException.ThrowIfNull(inner);
		_inner = inner;
		_stream = new TapStream(this);
	}

	/// <summary>Gets the most bytes that one read or write moves.</summary>
	/// <value>No limit by default.</value>
	public int ChunkSize { get; init; } = int.MaxValue;

	/// <inheritdoc/>
	public Stream Stream => _stream;

	/// <inheritdoc/>
	public EndPoint? RemoteEndPoint => _inner.RemoteEndPoint;

	/// <inheritdoc/>
	public EndPoint? LocalEndPoint => _inner.LocalEndPoint;

	/// <summary>Makes the next data that arrives end after half of it.</summary>
	public void CutNextRead() => _cut = true;

	/// <summary>Keeps what arrives from here on back from the reader until <see cref="ReleaseReads"/>.</summary>
	public void HoldReads() => _hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

	/// <summary>Hands the reader what <see cref="HoldReads"/> kept back.</summary>
	public void ReleaseReads() => _hold?.TrySetResult();

	/// <summary>Copies every byte that was read through the carrier.</summary>
	/// <returns>The bytes in the order they were read.</returns>
	public byte[] CopySeen() => [.. _seen];

	/// <inheritdoc/>
	public ValueTask CompleteWritesAsync(CancellationToken cancellationToken = default) => _inner.CompleteWritesAsync(cancellationToken);

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		await _stream.DisposeAsync().ConfigureAwait(false);
		await _inner.DisposeAsync().ConfigureAwait(false);
	}

	private sealed class TapStream(TappedCarrier owner) : Stream
	{
		private bool _ended;

		public override bool CanRead => true;

		public override bool CanSeek => false;

		public override bool CanWrite => true;

		public override long Length => throw new NotSupportedException();

		public override long Position
		{
			get => throw new NotSupportedException();
			set => throw new NotSupportedException();
		}

		public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
		{
			if (_ended)
			{
				return 0;
			}

			Memory<byte> part = buffer[..Math.Min(buffer.Length, owner.ChunkSize)];
			int read = await owner._inner.Stream.ReadAsync(part, cancellationToken).ConfigureAwait(false);

			if (owner._hold is { } hold)
			{
				await hold.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
			}

			if (owner._cut && read > 0)
			{
				read /= 2;
				_ended = true;
			}

			foreach (byte value in part.Span[..read])
			{
				owner._seen.Enqueue(value);
			}

			return read;
		}

		public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
			ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

		public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
		{
			while (!buffer.IsEmpty)
			{
				int count = Math.Min(buffer.Length, owner.ChunkSize);
				await owner._inner.Stream.WriteAsync(buffer[..count], cancellationToken).ConfigureAwait(false);
				await owner._inner.Stream.FlushAsync(cancellationToken).ConfigureAwait(false);
				buffer = buffer[count..];
			}
		}

		public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
			WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

		public override Task FlushAsync(CancellationToken cancellationToken) => owner._inner.Stream.FlushAsync(cancellationToken);

		public override void Flush()
		{
		}

		public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException("The stream has no synchronous reads.");

		public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException("The stream has no synchronous writes.");

		public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

		public override void SetLength(long value) => throw new NotSupportedException();
	}
}
