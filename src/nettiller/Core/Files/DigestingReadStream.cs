// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Files;

/// <summary>
/// A read-only stream that forwards reads to another stream while digesting what passes through, so an upload is hashed in the same pass that sends it.
/// </summary>
/// <remarks>
/// <para>
/// The digests describe the bytes the provider actually read, which is what the device received, not what the file held when it was inspected earlier. The stream does not own the inner stream and does
/// not buffer: each read goes straight to the inner stream and its bytes are hashed in place.
/// </para>
/// </remarks>
internal sealed class DigestingReadStream : Stream
{
	[SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "The inner stream is owned by the caller, which disposes it after reading the digests.")]
	private readonly Stream _inner;

	private readonly ContentHasher.DigestAccumulator _accumulator;

	/// <summary>Initializes a new instance of the <see cref="DigestingReadStream"/> class.</summary>
	/// <param name="inner">The stream that supplies the content.</param>
	/// <param name="includeMd5">Whether to compute MD5 as well as SHA-256.</param>
	public DigestingReadStream(Stream inner, bool includeMd5)
	{
		ArgumentNullException.ThrowIfNull(inner);

		_inner = inner;
		_accumulator = new ContentHasher.DigestAccumulator(includeMd5);
	}

	/// <inheritdoc/>
	public override bool CanRead => true;

	/// <inheritdoc/>
	public override bool CanSeek => false;

	/// <inheritdoc/>
	public override bool CanWrite => false;

	/// <summary>Gets the length of the content, which is the length of the inner stream.</summary>
	/// <value>The total number of bytes the inner stream holds, so that a file channel can announce the size before it sends the first byte.</value>
	/// <exception cref="NotSupportedException">The inner stream does not know its length.</exception>
	public override long Length => _inner.Length;

	/// <summary>Gets the position in the content, which is the position of the inner stream.</summary>
	/// <value>The number of bytes before the next one to read; the stream cannot be repositioned.</value>
	/// <exception cref="NotSupportedException">The inner stream does not know its position, or the position is set.</exception>
	public override long Position
	{
		get => _inner.Position;
		set => throw new NotSupportedException();
	}

	/// <summary>Finishes and returns the digests of everything read.</summary>
	/// <returns>The digests.</returns>
	public ContentDigests Complete() => _accumulator.Complete();

	/// <inheritdoc/>
	public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

	/// <inheritdoc/>
	public override int Read(Span<byte> buffer)
	{
		int read = _inner.Read(buffer);
		_accumulator.Append(buffer[..read]);
		return read;
	}

	/// <inheritdoc/>
	public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
	{
		int read = await _inner.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
		_accumulator.Append(buffer.Span[..read]);
		return read;
	}

	/// <inheritdoc/>
	public override void Flush()
	{
	}

	/// <inheritdoc/>
	public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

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
}
