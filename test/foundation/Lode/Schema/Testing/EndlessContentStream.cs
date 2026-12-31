// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Schema.Testing;

/// <summary>
/// A response body without a length that never ends, or one that never gives a byte.
/// </summary>
/// <param name="stalls">Whether a read waits until it is cancelled.</param>
internal sealed class EndlessContentStream(bool stalls = false) : Stream
{
	/// <summary>Gets the bytes that were handed out.</summary>
	/// <value>The count.</value>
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
	public override void Flush()
	{
	}

	/// <inheritdoc/>
	public override int Read(byte[] buffer, int offset, int count)
	{
		buffer.AsSpan(offset, count).Fill((byte)' ');
		BytesRead += count;
		return count;
	}

	/// <inheritdoc/>
	public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
	{
		if (stalls)
		{
			await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(false);
		}

		buffer.Span.Fill((byte)' ');
		BytesRead += buffer.Length;
		return buffer.Length;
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
