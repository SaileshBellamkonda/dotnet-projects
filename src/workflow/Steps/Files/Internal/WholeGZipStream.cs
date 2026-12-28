// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.IO.Compression;
using System.Security.Cryptography;

namespace GoldBull.Workflow.Steps.Files.Internal;

/// <summary>The content of a gzip file, which fails where the file is cut off.</summary>
/// <remarks>
/// <see cref="GZipStream"/> ends without an error where its input does. So a second member with a random content is read after
/// the file: that content comes out at the end only when the file was complete. It is held back and never handed on. Bytes after
/// the last member that are no member fail the read as well.
/// </remarks>
internal sealed class WholeGZipStream : Stream
{
	private const int MARK_LENGTH = 16;

	private readonly byte[] _mark = RandomNumberGenerator.GetBytes(MARK_LENGTH);
	private readonly byte[] _buffer = new byte[81_920];
	private readonly GZipStream _content;
	private int _start;
	private int _end;
	private bool _ended;

	/// <summary>Initializes a new instance of the <see cref="WholeGZipStream"/> class.</summary>
	/// <param name="source">The gzip file, which stays open.</param>
	public WholeGZipStream(Stream source)
	{
		using MemoryStream member = new();
		using (GZipStream gzip = new(member, CompressionLevel.Fastest, leaveOpen: true))
		{
			gzip.Write(_mark);
		}

		_content = new GZipStream(new FollowedStream(source, member.ToArray()), CompressionMode.Decompress);
	}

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
	public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

	/// <inheritdoc/>
	public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
	{
		ValidateBufferArguments(buffer, offset, count);
		return ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
	}

	/// <inheritdoc/>
	/// <exception cref="InvalidDataException">Thrown when the file is cut off, has bytes after its end or is not gzip.</exception>
	public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
	{
		// The last bytes stay back until it is known whether they are the mark
		while (_end - _start <= MARK_LENGTH && !_ended)
		{
			_buffer.AsSpan(_start, _end - _start).CopyTo(_buffer);
			_end -= _start;
			_start = 0;
			int read = await _content.ReadAsync(_buffer.AsMemory(_end), cancellationToken).ConfigureAwait(false);
			_end += read;
			_ended = read == 0;
		}

		int ready = _end - _start - MARK_LENGTH;
		if (ready > 0)
		{
			int count = Math.Min(ready, buffer.Length);
			_buffer.AsMemory(_start, count).CopyTo(buffer);
			_start += count;
			return count;
		}

		return _buffer.AsSpan(_start, _end - _start).SequenceEqual(_mark)
			? 0
			: throw new InvalidDataException("The gzip file is cut off or has bytes after its end.");
	}

	/// <inheritdoc/>
	public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

	/// <inheritdoc/>
	public override void SetLength(long value) => throw new NotSupportedException();

	/// <inheritdoc/>
	public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

	/// <inheritdoc/>
	protected override void Dispose(bool disposing)
	{
		if (disposing)
		{
			_content.Dispose();
		}

		base.Dispose(disposing);
	}

	// One stream and then some bytes; neither is disposed with it
	private sealed class FollowedStream(Stream first, byte[] then) : Stream
	{
		private int _thenRead;

		public override bool CanRead => true;

		public override bool CanSeek => false;

		public override bool CanWrite => false;

		public override long Length => throw new NotSupportedException();

		public override long Position
		{
			get => throw new NotSupportedException();
			set => throw new NotSupportedException();
		}

		public override void Flush()
		{
		}

		public override int Read(byte[] buffer, int offset, int count)
		{
			ValidateBufferArguments(buffer, offset, count);
			int read = first.Read(buffer, offset, count);
			return read > 0 ? read : Rest(buffer.AsSpan(offset, count));
		}

		public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
		{
			ValidateBufferArguments(buffer, offset, count);
			return ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
		}

		public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
		{
			int read = await first.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
			return read > 0 ? read : Rest(buffer.Span);
		}

		public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

		public override void SetLength(long value) => throw new NotSupportedException();

		public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

		private int Rest(Span<byte> buffer)
		{
			int count = Math.Min(buffer.Length, then.Length - _thenRead);
			then.AsSpan(_thenRead, count).CopyTo(buffer);
			_thenRead += count;
			return count;
		}
	}
}
