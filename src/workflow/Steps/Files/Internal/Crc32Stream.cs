// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Files.Internal;

/// <summary>Takes the CRC-32 of a zip entry while it is read, as the runtime does not check it. The entry stays open.</summary>
/// <param name="entry">The expanded content of the entry.</param>
internal sealed class Crc32Stream(Stream entry) : Stream
{
	// The reflected polynomial of the CRC-32 that zip and gzip use
	private const uint POLYNOMIAL = 0xEDB88320U;

	private static readonly uint[] _table = [.. Enumerable.Range(0, 256).Select(static value => Entry((uint)value))];

	private uint _remainder = uint.MaxValue;

	/// <summary>Gets the CRC-32 of what has been read.</summary>
	public uint Checksum => ~_remainder;

	public override bool CanRead => true;

	public override bool CanSeek => false;

	public override bool CanWrite => false;

	public override long Length => throw new NotSupportedException();

	public override long Position
	{
		get => throw new NotSupportedException();
		set => throw new NotSupportedException();
	}

	public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

	public override int Read(Span<byte> buffer)
	{
		int read = entry.Read(buffer);
		Add(buffer[..read]);
		return read;
	}

	public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
		=> ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

	public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
	{
		int read = await entry.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
		Add(buffer.Span[..read]);
		return read;
	}

	public override void Flush()
	{
	}

	public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

	public override void SetLength(long value) => throw new NotSupportedException();

	public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

	private static uint Entry(uint value)
	{
		for (int bit = 0; bit < 8; bit++)
		{
			value = (value & 1) != 0 ? (value >> 1) ^ POLYNOMIAL : value >> 1;
		}

		return value;
	}

	private void Add(ReadOnlySpan<byte> bytes)
	{
		foreach (byte value in bytes)
		{
			_remainder = _table[(byte)(_remainder ^ value)] ^ (_remainder >> 8);
		}
	}
}
