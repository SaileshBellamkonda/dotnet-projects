// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Buffers.Binary;
using System.Globalization;

namespace GoldBull.NetTiller.Protocol.Snmp.Codec;

/// <summary>Writes BER with definite, minimal lengths into an output, within <see cref="SnmpLimits"/>.</summary>
/// <remarks>
/// The message is built in one buffer of <see cref="SnmpLimits.MaxSendSize"/> octets, so that a message over the limit fails at the element that does not fit, and nothing reaches the output until
/// <see cref="Complete"/>. A constructed element gets its length when it is closed, and its contents move up to make room for it.
/// </remarks>
internal sealed class BerWriter
{
	private readonly IBufferWriter<byte> _output;

	private readonly SnmpLimits _limits;

	private readonly byte[] _buffer;

	// Where the contents of each open constructed element start.
	private readonly Stack<int> _open = new();

	private int _position;

	/// <summary>Initializes a writer into the output.</summary>
	public BerWriter(IBufferWriter<byte> output, SnmpLimits limits)
	{
		ArgumentNullException.ThrowIfNull(output);
		ArgumentNullException.ThrowIfNull(limits);

		_output = output;
		_limits = limits;
		_buffer = new byte[limits.MaxSendSize];
	}

	/// <summary>Opens a constructed element; the matching <see cref="EndConstructed"/> closes it.</summary>
	public void BeginConstructed(byte tag)
	{
		if (_open.Count >= _limits.MaxDepth)
		{
			throw new InvalidOperationException("The message nests deeper than the limit.");
		}

		Reserve(1)[0] = tag;
		_open.Push(_position);
	}

	/// <summary>Closes the innermost constructed element.</summary>
	/// <remarks>The definite form, in as few length octets as hold it (X.690 section 8.1.3).</remarks>
	public void EndConstructed()
	{
		if (!_open.TryPop(out int start))
		{
			throw new InvalidOperationException("No constructed element is open.");
		}

		int length = _position - start;
		int size = LengthSize(length);
		_ = Reserve(size);
		_buffer.AsSpan(start, length).CopyTo(_buffer.AsSpan(start + size));
		WriteLength(_buffer.AsSpan(start, size), length);
	}

	/// <summary>Writes a signed 32-bit integer.</summary>
	/// <remarks>X.690 section 8.3: two's complement in as few octets as hold it.</remarks>
	public void WriteInteger32(int number, byte tag = BerTag.INTEGER)
	{
		Span<byte> octets = stackalloc byte[sizeof(int)];
		BinaryPrimitives.WriteInt32BigEndian(octets, number);
		int start = 0;
		while (start < octets.Length - 1 && ((octets[start] == 0x00 && octets[start + 1] < 0x80) || (octets[start] == 0xFF && octets[start + 1] >= 0x80)))
		{
			start++;
		}

		WritePrimitive(tag, octets[start..]);
	}

	/// <summary>Writes an unsigned integer of up to 64 bits.</summary>
	/// <remarks>A leading zero octet goes before a set top bit, which would otherwise be a sign (X.690 section 8.3).</remarks>
	public void WriteUnsigned(ulong number, byte tag)
	{
		Span<byte> octets = stackalloc byte[sizeof(ulong) + 1];
		octets[0] = 0;
		BinaryPrimitives.WriteUInt64BigEndian(octets[1..], number);
		int start = 0;
		while (start < octets.Length - 1 && octets[start] == 0x00 && octets[start + 1] < 0x80)
		{
			start++;
		}

		WritePrimitive(tag, octets[start..]);
	}

	/// <summary>Writes a string of octets.</summary>
	/// <remarks>The primitive form (RFC 3417 section 8).</remarks>
	public void WriteOctets(ReadOnlySpan<byte> octets, byte tag = BerTag.OCTET_STRING)
	{
		if (octets.Length > _limits.MaxOctetStringLength)
		{
			throw new ArgumentException("The octet string is longer than the limit.", nameof(octets));
		}

		WritePrimitive(tag, octets);
	}

	/// <summary>Writes an element that has no contents.</summary>
	public void WriteNull(byte tag = BerTag.NULL) => WritePrimitive(tag, []);

	/// <summary>Writes an object identifier.</summary>
	/// <remarks>X.690 section 8.19, within the bounds of RFC 2578 section 3.5.</remarks>
	public void WriteObjectIdentifier(SnmpOid oid, byte tag = BerTag.OBJECT_IDENTIFIER)
	{
		ArgumentNullException.ThrowIfNull(oid);

		string[] parts = oid.Value.Split('.', _limits.MaxOidArcs + 1);
		if (parts.Length < 2 || parts.Length > _limits.MaxOidArcs)
		{
			throw Invalid();
		}

		uint first = Arc(parts[0]);
		uint second = Arc(parts[1]);
		ulong combined = (first * 40UL) + second;
		if (first > 2 || (first < 2 && second >= 40) || combined > uint.MaxValue)
		{
			throw Invalid();
		}

		BeginContents(tag);
		WriteSubIdentifier((uint)combined);
		for (int i = 2; i < parts.Length; i++)
		{
			WriteSubIdentifier(Arc(parts[i]));
		}

		EndConstructed();

		static uint Arc(string part) => uint.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out uint arc) ? arc : throw Invalid();

		static ArgumentException Invalid() => new("The object identifier is not one that can be encoded.", nameof(oid));
	}

	/// <summary>Puts the message into the output.</summary>
	/// <exception cref="InvalidOperationException">A constructed element is still open.</exception>
	public void Complete()
	{
		if (_open.Count > 0)
		{
			throw new InvalidOperationException("A constructed element is still open.");
		}

		_output.Write(_buffer.AsSpan(0, _position));
	}

	private static int LengthSize(int length) => length < 0x80 ? 1 : length <= 0xFF ? 2 : length <= 0xFFFF ? 3 : length <= 0xFF_FFFF ? 4 : 5;

	private static void WriteLength(Span<byte> destination, int length)
	{
		if (destination.Length == 1)
		{
			destination[0] = (byte)length;
			return;
		}

		destination[0] = (byte)(0x80 | (destination.Length - 1));
		for (int i = destination.Length - 1; i > 0; i--)
		{
			destination[i] = (byte)length;
			length >>= 8;
		}
	}

	// An element whose length is known only once its contents are written; it does not count toward the nesting of the message.
	private void BeginContents(byte tag)
	{
		Reserve(1)[0] = tag;
		_open.Push(_position);
	}

	private void WriteSubIdentifier(uint number)
	{
		int size = 1;
		for (uint rest = number >> 7; rest > 0; rest >>= 7)
		{
			size++;
		}

		Span<byte> octets = Reserve(size);
		for (int i = size - 1; i >= 0; i--)
		{
			octets[i] = (byte)((number & 0x7F) | (i == size - 1 ? 0u : 0x80u));
			number >>= 7;
		}
	}

	private void WritePrimitive(byte tag, ReadOnlySpan<byte> content)
	{
		int size = LengthSize(content.Length);
		Span<byte> element = Reserve(1 + size + content.Length);
		element[0] = tag;
		WriteLength(element.Slice(1, size), content.Length);
		content.CopyTo(element[(1 + size)..]);
	}

	private Span<byte> Reserve(int count)
	{
		if (count > _buffer.Length - _position)
		{
			throw new ArgumentException("The message is longer than the send limit.");
		}

		Span<byte> reserved = _buffer.AsSpan(_position, count);
		_position += count;
		return reserved;
	}
}
