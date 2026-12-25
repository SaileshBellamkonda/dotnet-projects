// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

namespace GoldBull.NetTiller.Inventory;

/// <summary>
/// A body that states no length of its own, counts the bytes that are taken from it and can stall after its last byte instead of ending.
/// </summary>
internal sealed class MeteredContent(byte[] body, bool stalls = false) : HttpContent
{
	private long _taken;

	/// <summary>Gets how many bytes were taken.</summary>
	public long Taken => Interlocked.Read(ref _taken);

	protected override bool TryComputeLength(out long length)
	{
		length = 0;
		return false;
	}

	protected override Task<Stream> CreateContentReadStreamAsync() => Task.FromResult<Stream>(new Body(this, body, stalls));

	// A caller that buffers the whole body comes here, and every byte counts as taken.
	protected override async Task SerializeToStreamAsync(Stream stream, TransportContext? context)
	{
		await using Body source = new(this, body, stalls);
		await source.CopyToAsync(stream).ConfigureAwait(false);
	}

	private sealed class Body(MeteredContent owner, byte[] body, bool stalls) : Stream
	{
		private int _position;

		public override bool CanRead => true;

		public override bool CanSeek => false;

		public override bool CanWrite => false;

		public override long Length => throw new NotSupportedException();

		public override long Position
		{
			get => throw new NotSupportedException();
			set => throw new NotSupportedException();
		}

		public override int Read(byte[] buffer, int offset, int count) => Take(buffer.AsSpan(offset, count));

		public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
			ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

		public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
		{
			if (stalls && _position == body.Length)
			{
				await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(false);
			}

			return Take(buffer.Span);
		}

		public override void Flush()
		{
		}

		public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

		public override void SetLength(long value) => throw new NotSupportedException();

		public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

		private int Take(Span<byte> buffer)
		{
			int count = Math.Min(buffer.Length, body.Length - _position);
			body.AsSpan(_position, count).CopyTo(buffer);
			_position += count;
			_ = Interlocked.Add(ref owner._taken, count);
			return count;
		}
	}
}
