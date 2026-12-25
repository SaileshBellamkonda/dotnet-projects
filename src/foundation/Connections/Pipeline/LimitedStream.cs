// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Connections.Pipeline;

/// <summary>A streamed response body that fails once it has given more bytes than the connection allows.</summary>
/// <param name="inner">The body.</param>
/// <param name="maxBytes">The most bytes.</param>
/// <param name="tooLarge">Makes the failure.</param>
internal sealed class LimitedStream(Stream inner, long maxBytes, Func<ConnectionException> tooLarge) : Stream
{
	private long _read;

	public override bool CanRead => inner.CanRead;

	public override bool CanSeek => false;

	public override bool CanWrite => false;

	public override long Length => throw new NotSupportedException();

	public override long Position
	{
		get => _read;
		set => throw new NotSupportedException();
	}

	public override int Read(byte[] buffer, int offset, int count) => Counted(inner.Read(buffer, offset, count));

	public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
		Counted(await inner.ReadAsync(buffer, cancellationToken).ConfigureAwait(false));

	public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
		ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

	public override void Flush()
	{
	}

	public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

	public override void SetLength(long value) => throw new NotSupportedException();

	public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

	protected override void Dispose(bool disposing)
	{
		if (disposing)
		{
			inner.Dispose();
		}

		base.Dispose(disposing);
	}

	private int Counted(int read)
	{
		_read += read;
		return _read > maxBytes ? throw tooLarge() : read;
	}
}
