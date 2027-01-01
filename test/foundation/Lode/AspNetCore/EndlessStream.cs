// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.AspNetCore;

/// <summary>
/// A stream of blanks that never ends, and counts what is read of it.
/// </summary>
/// <param name="onRead">What runs before each read.</param>
internal sealed class EndlessStream(Action? onRead = null) : Stream
{
	/// <summary>Gets how much the reader has taken.</summary>
	/// <value>The number of bytes returned by all reads so far.</value>
	public long BytesRead { get; private set; }

	/// <inheritdoc/>
	public override bool CanRead => true;

	/// <inheritdoc/>
	public override bool CanSeek => false;

	/// <inheritdoc/>
	public override bool CanWrite => false;

	/// <inheritdoc/>
	public override long Length => throw new NotSupportedException();

	/// <inheritdoc/>
	public override long Position
	{
		get => throw new NotSupportedException();
		set => throw new NotSupportedException();
	}

	/// <inheritdoc/>
	public override int Read(byte[] buffer, int offset, int count)
	{
		onRead?.Invoke();
		buffer.AsSpan(offset, count).Fill((byte)' ');
		BytesRead += count;
		return count;
	}

	/// <inheritdoc/>
	public override void Flush()
	{
	}

	/// <inheritdoc/>
	public override long Seek(long offset, SeekOrigin origin)
		=> throw new NotSupportedException();

	/// <inheritdoc/>
	public override void SetLength(long value)
		=> throw new NotSupportedException();

	/// <inheritdoc/>
	public override void Write(byte[] buffer, int offset, int count)
		=> throw new NotSupportedException();
}
