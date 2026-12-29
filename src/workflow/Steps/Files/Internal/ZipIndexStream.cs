// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Files.Internal;

/// <summary>A zip archive of which only so many bytes may be read until <see cref="Release"/>.</summary>
/// <remarks>The runtime holds a record of every entry in memory, however many the archive holds.</remarks>
/// <param name="inner">The seekable archive, which stays open.</param>
/// <param name="indexBytes">The most bytes read for the index.</param>
internal sealed class ZipIndexStream(Stream inner, long indexBytes) : Stream
{
	private long _left = indexBytes;

	/// <inheritdoc/>
	public override bool CanRead => true;

	/// <inheritdoc/>
	public override bool CanSeek => true;

	/// <inheritdoc/>
	public override bool CanWrite => false;

	/// <inheritdoc/>
	public override long Length => inner.Length;

	/// <inheritdoc/>
	public override long Position
	{
		get => inner.Position;
		set => inner.Position = value;
	}

	/// <summary>Lifts the limit, once the index is read and the number of entries is checked.</summary>
	public void Release() => _left = long.MaxValue;

	/// <inheritdoc/>
	public override void Flush()
	{
	}

	/// <inheritdoc/>
	public override int Read(byte[] buffer, int offset, int count)
	{
		ValidateBufferArguments(buffer, offset, count);
		return Read(buffer.AsSpan(offset, count));
	}

	/// <inheritdoc/>
	public override int Read(Span<byte> buffer) => Count(inner.Read(buffer));

	/// <inheritdoc/>
	public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
	{
		ValidateBufferArguments(buffer, offset, count);
		return ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
	}

	/// <inheritdoc/>
	public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
		=> Count(await inner.ReadAsync(buffer, cancellationToken).ConfigureAwait(false));

	/// <inheritdoc/>
	public override long Seek(long offset, SeekOrigin origin) => inner.Seek(offset, origin);

	/// <inheritdoc/>
	public override void SetLength(long value) => throw new NotSupportedException();

	/// <inheritdoc/>
	public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

	private int Count(int read)
	{
		_left -= read;
		return _left >= 0 ? read : throw Refusal.Because("The index of the zip archive is larger than the allowed entries need.");
	}
}
