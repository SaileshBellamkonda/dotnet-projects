// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Files;

/// <summary>
/// A write-only stream that forwards to another stream while digesting what passes through, so a download is hashed in the same pass that writes it.
/// </summary>
/// <remarks>
/// <para>
/// The file transfer provider writes the blocks it receives to this stream. The stream does not own the inner stream. When a limit is given, content beyond it is refused with a
/// <see cref="DeviceFileTransferException"/> before it is written: the limit is the size the device reported for the file, so a device that sends more than it announced cannot fill the disk.
/// </para>
/// </remarks>
internal sealed class DigestingWriteStream : Stream
{
	[SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "The inner stream is owned by the caller, which disposes it after reading the digests.")]
	private readonly Stream _inner;

	private readonly ContentHasher.DigestAccumulator _accumulator;

	private readonly long? _limit;

	/// <summary>Initializes a new instance of the <see cref="DigestingWriteStream"/> class.</summary>
	/// <param name="inner">The stream that receives the content.</param>
	/// <param name="includeMd5">Whether to compute MD5 as well as SHA-256.</param>
	/// <param name="limit">The most bytes that may be written, or <see langword="null"/> for no limit.</param>
	public DigestingWriteStream(Stream inner, bool includeMd5, long? limit = null)
	{
		ArgumentNullException.ThrowIfNull(inner);
		ArgumentOutOfRangeException.ThrowIfLessThan(limit ?? 0, 0L);

		_inner = inner;
		_limit = limit;
		_accumulator = new ContentHasher.DigestAccumulator(includeMd5);
	}

	/// <inheritdoc/>
	public override bool CanRead => false;

	/// <inheritdoc/>
	public override bool CanSeek => false;

	/// <inheritdoc/>
	public override bool CanWrite => true;

	/// <inheritdoc/>
	public override long Length => _accumulator.Length;

	/// <inheritdoc/>
	public override long Position
	{
		get => _accumulator.Length;
		set => throw new NotSupportedException();
	}

	/// <summary>Finishes and returns the digests of everything written.</summary>
	/// <returns>The digests.</returns>
	public ContentDigests Complete() => _accumulator.Complete();

	/// <inheritdoc/>
	public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));

	/// <inheritdoc/>
	public override void Write(ReadOnlySpan<byte> buffer)
	{
		EnsureWithinLimit(buffer.Length);
		_inner.Write(buffer);
		_accumulator.Append(buffer);
	}

	/// <inheritdoc/>
	public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
	{
		EnsureWithinLimit(buffer.Length);
		await _inner.WriteAsync(buffer, cancellationToken).ConfigureAwait(false);
		_accumulator.Append(buffer.Span);
	}

	/// <inheritdoc/>
	public override void Flush() => _inner.Flush();

	/// <inheritdoc/>
	public override Task FlushAsync(CancellationToken cancellationToken) => _inner.FlushAsync(cancellationToken);

	/// <inheritdoc/>
	public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

	/// <inheritdoc/>
	public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

	/// <inheritdoc/>
	public override void SetLength(long value) => throw new NotSupportedException();

	/// <inheritdoc/>
	protected override void Dispose(bool disposing)
	{
		if (disposing)
		{
			_accumulator.Dispose();
		}

		base.Dispose(disposing);
	}

	private void EnsureWithinLimit(int count)
	{
		if (_limit is { } limit && _accumulator.Length + count > limit)
		{
			throw new DeviceFileTransferException("The device sent more data than the file holds.");
		}
	}
}
