// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Formats.Tar;

namespace GoldBull.Workflow.Steps.Files.Internal;

/// <summary>Looks at the headers of a tar archive before the reader of the runtime does.</summary>
/// <remarks>
/// <para>
/// A header of a long name or of extended attributes states its size, and the reader allocates that much before it reads any of
/// it: a header of 512 bytes can ask for gigabytes. Each block is checked here before it is handed on.
/// </para>
/// <para>
/// Only blocks that start while <see cref="ReadingContent"/> is <see langword="false"/> are headers or their data. The stream
/// cannot seek, so the reader takes every byte through here.
/// </para>
/// </remarks>
/// <param name="inner">The archive, which stays open.</param>
/// <param name="headerBytes">The most bytes read for anything but the content of files.</param>
internal sealed class TarHeaderGuard(Stream inner, long headerBytes) : Stream
{
	private const int BLOCK = 512;

	// Far above any real name or set of attributes
	private const int MAX_METADATA_BYTES = 65_536;

	private readonly byte[] _block = new byte[BLOCK];
	private long _position;
	private long _headerBytesRead;
	private bool _isHeader;

	/// <summary>Gets or sets a value indicating whether what is read now is the content of a file.</summary>
	public bool ReadingContent { get; set; }

	/// <summary>Gets a value indicating whether the last header block was empty, as the one that ends an archive is.</summary>
	public bool EndsWithZeroBlock { get; private set; }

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
		ValidateBufferArguments(buffer, offset, count);
		return Read(buffer.AsSpan(offset, count));
	}

	/// <inheritdoc/>
	public override int Read(Span<byte> buffer)
	{
		int read = inner.Read(buffer);
		Inspect(buffer[..read]);
		return read;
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
		int read = await inner.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
		Inspect(buffer.Span[..read]);
		return read;
	}

	/// <inheritdoc/>
	public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

	/// <inheritdoc/>
	public override void SetLength(long value) => throw new NotSupportedException();

	/// <inheritdoc/>
	public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

	// Reads at least what the runtime reads: spaces or NULs, then octal digits up to anything else. The binary form counts as huge.
	private static long Size(ReadOnlySpan<byte> field)
	{
		if (field[0] == 0x80)
		{
			return long.MaxValue;
		}

		long size = 0;
		foreach (byte digit in field.TrimStart(" \0"u8))
		{
			if (digit is < (byte)'0' or > (byte)'7')
			{
				break;
			}

			size = (size * 8) + (digit - '0');
		}

		return size;
	}

	private void Inspect(ReadOnlySpan<byte> bytes)
	{
		if (!ReadingContent && (_headerBytesRead += bytes.Length) > headerBytes)
		{
			throw Refusal.Because("The tar archive holds more headers than its entries need.");
		}

		while (!bytes.IsEmpty)
		{
			int at = (int)(_position % BLOCK);
			if (at == 0)
			{
				_isHeader = !ReadingContent;
			}

			int count = Math.Min(BLOCK - at, bytes.Length);
			bytes[..count].CopyTo(_block.AsSpan(at));
			_position += count;
			bytes = bytes[count..];
			if (at + count == BLOCK && _isHeader)
			{
				CheckBlock();
			}
		}
	}

	// The data of a long name or of attributes is checked like a header. Nothing is skipped, so no content of an archive can move a
	// header past the check, and text that reads as such a header with a huge size does not occur.
	private void CheckBlock()
	{
		EndsWithZeroBlock = !_block.AsSpan().ContainsAnyExcept((byte)0);
		if ((TarEntryType)_block[156] is TarEntryType.ExtendedAttributes or TarEntryType.GlobalExtendedAttributes
				or TarEntryType.LongPath or TarEntryType.LongLink
			&& Size(_block.AsSpan(124, 12)) > MAX_METADATA_BYTES)
		{
			throw Refusal.Because($"A header of the tar archive claims more than {MAX_METADATA_BYTES} bytes of names or attributes.");
		}
	}
}
