// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Buffers.Binary;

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

	/// <summary>Gets where the contents written by <see cref="WriteMarkedOctets"/> start in the output.</summary>
	/// <value>-1 when nothing is marked. It is final once every constructed element is closed.</value>
	public int Mark { get; private set; } = -1;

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
			throw new ArgumentException("The message nests deeper than the limit.");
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
		if (Mark >= start)
		{
			Mark += size;
		}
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

	/// <summary>Writes a string of octets and remembers where its contents start, so that they can be patched without encoding again.</summary>
	public void WriteMarkedOctets(ReadOnlySpan<byte> octets)
	{
		WriteOctets(octets);
		Mark = _position - octets.Length;
	}

	/// <summary>Writes an element that has no contents.</summary>
	public void WriteNull(byte tag = BerTag.NULL) => WritePrimitive(tag, []);

	/// <summary>Writes an object identifier.</summary>
	/// <remarks>X.690 section 8.19, within the bounds of RFC 2578 section 3.5.</remarks>
	public void WriteObjectIdentifier(SnmpOid oid, byte tag = BerTag.OBJECT_IDENTIFIER)
	{
		ArgumentNullException.ThrowIfNull(oid);

		ReadOnlySpan<uint> arcs = oid.Arcs.Span;
		if (arcs.Length > _limits.MaxOidArcs)
		{
			throw new ArgumentException("The object identifier has more sub-identifiers than the limit.", nameof(oid));
		}

		BeginContents(tag);

		// SnmpOid holds only identifiers whose first two arcs fit one sub-identifier.
		WriteSubIdentifier((arcs[0] * 40) + arcs[1]);
		foreach (uint arc in arcs[2..])
		{
			WriteSubIdentifier(arc);
		}

		EndConstructed();
	}

	/// <summary>Writes the value of a variable binding.</summary>
	/// <exception cref="ArgumentException">The value is of a type this package does not know.</exception>
	public void WriteValue(SnmpValue value)
	{
		ArgumentNullException.ThrowIfNull(value);

		switch (value.Kind)
		{
			case SnmpValueKind.Integer32:
				WriteInteger32(value.SignedNumber);
				break;
			case SnmpValueKind.OctetString:
				WriteOctets(value.Octets.Span);
				break;
			case SnmpValueKind.Null:
				WriteNull();
				break;
			case SnmpValueKind.ObjectIdentifier:
				WriteObjectIdentifier(value.Oid!); // this kind always has one
				break;
			case SnmpValueKind.IpAddress:
				WriteOctets(value.Octets.Span, BerTag.IP_ADDRESS);
				break;
			case SnmpValueKind.Counter32:
				WriteUnsigned(value.UnsignedNumber, BerTag.COUNTER32);
				break;
			case SnmpValueKind.Gauge32:
				WriteUnsigned(value.UnsignedNumber, BerTag.GAUGE32);
				break;
			case SnmpValueKind.TimeTicks:
				WriteUnsigned(value.UnsignedNumber, BerTag.TIME_TICKS);
				break;
			case SnmpValueKind.Opaque:
				WriteOctets(value.Octets.Span, BerTag.OPAQUE);
				break;
			case SnmpValueKind.Counter64:
				WriteUnsigned(value.UnsignedNumber, BerTag.COUNTER64);
				break;
			case SnmpValueKind.NoSuchObject:
				WriteNull(BerTag.NO_SUCH_OBJECT);
				break;
			case SnmpValueKind.NoSuchInstance:
				WriteNull(BerTag.NO_SUCH_INSTANCE);
				break;
			case SnmpValueKind.EndOfMibView:
				WriteNull(BerTag.END_OF_MIB_VIEW);
				break;
			default:
				throw new ArgumentException("A value of an unknown type is not written.", nameof(value));
		}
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

	/// <summary>Clears the working buffer, for a message that holds what is to be encrypted.</summary>
	public void Erase() => Array.Clear(_buffer);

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
