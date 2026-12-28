// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Files.Internal;

/// <summary>Exactly the first bytes of a file, as many as it held when it was counted against the limit.</summary>
/// <remarks>
/// A tar header states the length before the content follows. What the file gains meanwhile is not read, and a file that became
/// shorter fails the read.
/// </remarks>
internal sealed class FixedLengthStream(Stream inner, long length) : Stream
{
	private long _position;

	/// <inheritdoc/>
	public override bool CanRead => true;

	/// <inheritdoc/>
	public override bool CanSeek => true;

	/// <inheritdoc/>
	public override bool CanWrite => false;

	/// <inheritdoc/>
	public override long Length => length;

	/// <inheritdoc/>
	public override long Position
	{
		get => _position;
		set
		{
			ArgumentOutOfRangeException.ThrowIfNegative(value);
			ArgumentOutOfRangeException.ThrowIfGreaterThan(value, length);
			inner.Position = value;
			_position = value;
		}
	}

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
	public override int Read(Span<byte> buffer)
	{
		int wanted = Wanted(buffer.Length);
		return wanted == 0 ? 0 : Count(inner.Read(buffer[..wanted]));
	}

	/// <inheritdoc/>
	public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
	{
		ValidateBufferArguments(buffer, offset, count);
		return ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
	}

	/// <inheritdoc/>
	public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
	{
		int wanted = Wanted(buffer.Length);
		return wanted == 0 ? 0 : Count(await inner.ReadAsync(buffer[..wanted], cancellationToken).ConfigureAwait(false));
	}

	/// <inheritdoc/>
	public override long Seek(long offset, SeekOrigin origin)
		=> Position = offset + origin switch
		{
			SeekOrigin.Begin => 0,
			SeekOrigin.Current => _position,
			_ => length,
		};

	/// <inheritdoc/>
	public override void SetLength(long value) => throw new NotSupportedException();

	/// <inheritdoc/>
	public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

	/// <inheritdoc/>
	public override async ValueTask DisposeAsync()
	{
		await inner.DisposeAsync().ConfigureAwait(false);
		await base.DisposeAsync().ConfigureAwait(false);
	}

	/// <inheritdoc/>
	protected override void Dispose(bool disposing)
	{
		if (disposing)
		{
			inner.Dispose();
		}

		base.Dispose(disposing);
	}

	private int Wanted(int requested) => (int)Math.Min(requested, length - _position);

	private int Count(int read)
	{
		if (read == 0)
		{
			throw new IOException("A file became shorter while it was packed.");
		}

		_position += read;
		return read;
	}
}
