// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Utils.Files;

/// <summary>A forward-only stream that lets at most a given number of bytes through to or from an inner stream.</summary>
/// <remarks>
/// <para>
/// A write that would pass the limit throws an <see cref="IOException"/> and none of it reaches the inner stream. A read
/// throws once the inner stream turns out to hold more than the limit, so a caller never takes a cut off content for a
/// whole one. Reads and writes are counted apart. <see cref="LimitExceeded"/> tells these failures from those of the inner
/// stream.
/// </para>
/// </remarks>
public sealed class CappedStream : Stream
{
	private readonly Stream _inner;
	private readonly long _limit;
	private readonly bool _leaveOpen;
	private long _bytesRead;
	private long _bytesWritten;
	private bool _readRefused;

	/// <summary>Initializes a new instance of the <see cref="CappedStream"/> class.</summary>
	/// <param name="inner">The stream that is read or written.</param>
	/// <param name="limit">The largest number of bytes that pass in each direction.</param>
	/// <param name="leaveOpen">Whether <paramref name="inner"/> stays open when this stream is disposed.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="inner"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="limit"/> is negative.</exception>
	public CappedStream(Stream inner, long limit, bool leaveOpen = false)
	{
		ArgumentNullException.ThrowIfNull(inner);
		ArgumentOutOfRangeException.ThrowIfNegative(limit);

		_inner = inner;
		_limit = limit;
		_leaveOpen = leaveOpen;
	}

	/// <summary>Gets a value indicating whether a read or a write was refused because it would have passed the limit.</summary>
	/// <value><see langword="true"/> once a read or a write was refused; otherwise, <see langword="false"/>.</value>
	public bool LimitExceeded { get; private set; }

	/// <inheritdoc/>
	public override bool CanRead => _inner.CanRead;

	/// <inheritdoc/>
	public override bool CanSeek => false;

	/// <inheritdoc/>
	public override bool CanWrite => _inner.CanWrite;

	/// <inheritdoc/>
	/// <exception cref="NotSupportedException">Always thrown: the stream cannot seek.</exception>
	public override long Length => throw new NotSupportedException();

	/// <inheritdoc/>
	/// <exception cref="NotSupportedException">Always thrown: the stream cannot seek.</exception>
	public override long Position
	{
		get => throw new NotSupportedException();
		set => throw new NotSupportedException();
	}

	/// <inheritdoc/>
	public override void Flush() => _inner.Flush();

	/// <inheritdoc/>
	public override Task FlushAsync(CancellationToken cancellationToken) => _inner.FlushAsync(cancellationToken);

	/// <inheritdoc/>
	/// <exception cref="IOException">Thrown when the content is larger than the limit.</exception>
	public override int Read(byte[] buffer, int offset, int count)
	{
		ValidateBufferArguments(buffer, offset, count);

		return Read(buffer.AsSpan(offset, count));
	}

	/// <inheritdoc/>
	/// <exception cref="IOException">Thrown when the content is larger than the limit.</exception>
	public override int Read(Span<byte> buffer)
	{
		int length = ReadLength(buffer.Length);
		return CountRead(_inner.Read(buffer[..length]));
	}

	/// <inheritdoc/>
	/// <exception cref="IOException">Thrown when the content is larger than the limit.</exception>
	public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
	{
		ValidateBufferArguments(buffer, offset, count);

		return ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
	}

	/// <inheritdoc/>
	/// <exception cref="IOException">Thrown when the content is larger than the limit.</exception>
	public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
	{
		int length = ReadLength(buffer.Length);
		return CountRead(await _inner.ReadAsync(buffer[..length], cancellationToken).ConfigureAwait(false));
	}

	/// <inheritdoc/>
	/// <exception cref="NotSupportedException">Always thrown: the stream cannot seek.</exception>
	public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

	/// <inheritdoc/>
	/// <exception cref="NotSupportedException">Always thrown: the stream cannot seek.</exception>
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
		CountWrite(buffer.Length);
		_inner.Write(buffer);
	}

	/// <inheritdoc/>
	/// <exception cref="IOException">Thrown when the write would pass the limit.</exception>
	public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
	{
		ValidateBufferArguments(buffer, offset, count);

		return WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
	}

	/// <inheritdoc/>
	/// <exception cref="IOException">Thrown when the write would pass the limit.</exception>
	public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
	{
		CountWrite(buffer.Length);
		await _inner.WriteAsync(buffer, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public override async ValueTask DisposeAsync()
	{
		if (!_leaveOpen)
		{
			await _inner.DisposeAsync().ConfigureAwait(false);
		}

		await base.DisposeAsync().ConfigureAwait(false);
	}

	/// <inheritdoc/>
	protected override void Dispose(bool disposing)
	{
		if (disposing && !_leaveOpen)
		{
			_inner.Dispose();
		}

		base.Dispose(disposing);
	}

	// One byte more than is left is asked for, which tells content of exactly the limit from longer content.
	private int ReadLength(int requested)
	{
		if (_readRefused)
		{
			throw LimitPassed();
		}

		long left = _limit - _bytesRead;
		return requested <= left ? requested : (int)left + 1;
	}

	private int CountRead(int count)
	{
		if (count > _limit - _bytesRead)
		{
			_readRefused = true;
			throw LimitPassed();
		}

		_bytesRead += count;
		return count;
	}

	private void CountWrite(int count)
	{
		if (count > _limit - _bytesWritten)
		{
			throw LimitPassed();
		}

		_bytesWritten += count;
	}

	private IOException LimitPassed()
	{
		LimitExceeded = true;
		return new IOException($"The content is larger than {_limit} bytes.");
	}
}
