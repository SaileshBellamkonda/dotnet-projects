// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Ssh.Internal;

/// <summary>
/// A write-only stream into memory that refuses to hold more than a given number of bytes.
/// </summary>
/// <remarks>
/// <para>
/// The size a remote host reports for a file can be out of date by the time the file is read, so the target of an inline
/// download enforces the limit itself.
/// </para>
/// <para>
/// A write that would pass the limit throws an <see cref="IOException"/>, keeps none of its bytes and sets
/// <see cref="LimitExceeded"/>, which tells that failure apart from one of the transfer. Every write method of
/// <see cref="Stream"/> ends in <see cref="Write(ReadOnlySpan{byte})"/>.
/// </para>
/// </remarks>
/// <param name="limit">The largest number of bytes the stream holds.</param>
internal sealed class CappedMemoryStream(long limit) : Stream
{
	private readonly MemoryStream _buffer = new();

	/// <summary>Gets a value indicating whether a write was refused because it would have passed the limit.</summary>
	/// <value><see langword="true"/> once a write was refused; otherwise, <see langword="false"/>.</value>
	public bool LimitExceeded { get; private set; }

	/// <inheritdoc/>
	public override bool CanRead => false;

	/// <inheritdoc/>
	public override bool CanSeek => false;

	/// <inheritdoc/>
	public override bool CanWrite => _buffer.CanWrite;

	/// <inheritdoc/>
	public override long Length => _buffer.Length;

	/// <inheritdoc/>
	/// <exception cref="NotSupportedException">Thrown when set.</exception>
	public override long Position
	{
		get => _buffer.Position;
		set => throw new NotSupportedException();
	}

	/// <summary>Copies the bytes written so far.</summary>
	/// <returns>A new array holding the content.</returns>
	public byte[] ToArray() => _buffer.ToArray();

	/// <inheritdoc/>
	public override void Flush()
	{
		// Memory has nothing to flush.
	}

	/// <inheritdoc/>
	/// <exception cref="NotSupportedException">Always thrown: the stream is write-only.</exception>
	public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

	/// <inheritdoc/>
	/// <exception cref="NotSupportedException">Always thrown: the stream cannot seek.</exception>
	public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

	/// <inheritdoc/>
	/// <exception cref="NotSupportedException">Always thrown: the length follows what is written.</exception>
	public override void SetLength(long value) => throw new NotSupportedException();

	/// <inheritdoc/>
	/// <exception cref="IOException">Thrown when the write would pass the limit.</exception>
	public override void Write(byte[] buffer, int offset, int count)
	{
		ValidateBufferArguments(buffer, offset, count);

		Write(buffer.AsSpan(offset, count));
	}

	/// <inheritdoc/>
	/// <exception cref="IOException">Thrown when the write would pass the limit.</exception>
	public override void Write(ReadOnlySpan<byte> buffer)
	{
		if (buffer.Length > limit - _buffer.Length)
		{
			LimitExceeded = true;
			throw new IOException($"The content is larger than {limit} bytes.");
		}

		_buffer.Write(buffer);
	}

	/// <inheritdoc/>
	protected override void Dispose(bool disposing)
	{
		if (disposing)
		{
			_buffer.Dispose();
		}

		base.Dispose(disposing);
	}
}
