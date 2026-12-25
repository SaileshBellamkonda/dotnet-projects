// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Connection;

/// <summary>The received and unread bytes of one stream of a channel. The connection's lock guards it.</summary>
/// <remarks>
/// <para>
/// Bytes are packed into blocks, so a peer that sends one byte at a time costs no more memory than the bytes it was
/// granted window for, plus one block.
/// </para>
/// <para>
/// Specification: RFC 4254 section 5.2.
/// </para>
/// </remarks>
internal sealed class SshChannelBuffer
{
	private const int BLOCK = 4096;

	private readonly Queue<byte[]> _blocks = new();
	private byte[]? _tail;
	private int _tailUsed;
	private int _headOffset;

	/// <summary>Gets the number of unread bytes.</summary>
	public int Length { get; private set; }

	/// <summary>Gets or sets a value indicating whether this side no longer reads the stream.</summary>
	public bool Discarding { get; set; }

	public void Append(ReadOnlySpan<byte> data)
	{
		Length += data.Length;

		while (!data.IsEmpty)
		{
			if (_tail is null || _tailUsed == _tail.Length)
			{
				_tail = new byte[Math.Max(BLOCK, data.Length)];
				_tailUsed = 0;
				_blocks.Enqueue(_tail);
			}

			int count = Math.Min(data.Length, _tail.Length - _tailUsed);
			data[..count].CopyTo(_tail.AsSpan(_tailUsed));
			_tailUsed += count;
			data = data[count..];
		}
	}

	public int Read(Span<byte> destination)
	{
		int copied = 0;

		while (copied < destination.Length && Length > 0)
		{
			byte[] head = _blocks.Peek();
			int end = ReferenceEquals(head, _tail) ? _tailUsed : head.Length;
			int count = Math.Min(end - _headOffset, destination.Length - copied);
			head.AsSpan(_headOffset, count).CopyTo(destination[copied..]);
			_headOffset += count;
			copied += count;
			Length -= count;

			if (_headOffset == end)
			{
				_blocks.Dequeue();
				_headOffset = 0;
				_tail = ReferenceEquals(head, _tail) ? null : _tail;
			}
		}

		return copied;
	}

	public void Clear()
	{
		_blocks.Clear();
		_tail = null;
		_tailUsed = 0;
		_headOffset = 0;
		Length = 0;
	}
}
