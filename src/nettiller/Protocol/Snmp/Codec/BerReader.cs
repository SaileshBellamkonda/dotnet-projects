// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Snmp.Codec;

/// <summary>Reads BER with definite lengths from a datagram, within <see cref="SnmpLimits"/>.</summary>
/// <remarks>Every failure is an <see cref="SnmpDecodeException"/> with a fixed text and the offset. The bytes never appear in it, because a message holds the community.</remarks>
internal ref struct BerReader
{
	// The elements asked for on this thread, which the fuzz tests use to bound the work of one decode.
	[ThreadStatic]
	private static long _steps;

	private readonly ReadOnlySpan<byte> _data;

	private readonly SnmpLimits _limits;

	// The position of the data in the datagram, for the offset of a failure.
	private readonly int _origin;

	private readonly int _depth;

	private int _position;

	/// <summary>Initializes a reader over a datagram.</summary>
	/// <exception cref="SnmpDecodeException">The datagram is longer than <see cref="SnmpLimits.MaxReceiveSize"/>.</exception>
	public BerReader(ReadOnlySpan<byte> data, SnmpLimits limits)
		: this(data, limits, origin: 0, depth: 0)
	{
		if (data.Length > limits.MaxReceiveSize)
		{
			throw new SnmpDecodeException("The message is longer than the limit.", 0);
		}
	}

	private BerReader(ReadOnlySpan<byte> data, SnmpLimits limits, int origin, int depth)
	{
		_data = data;
		_limits = limits;
		_origin = origin;
		_depth = depth;
	}

	/// <summary>Gets the number of elements this thread has asked for.</summary>
	internal static long Steps => _steps;

	/// <summary>Gets a value indicating whether an element is left.</summary>
	public readonly bool HasData => _position < _data.Length;

	/// <summary>Gets the position of the next element in the datagram.</summary>
	public readonly int Offset => _origin + _position;

	/// <summary>Reads the tag of the next element without taking it.</summary>
	/// <remarks>One identifier octet: the high-tag-number form of X.690 section 8.1.2.4 is refused, as every SNMP tag is below 31.</remarks>
	public readonly byte PeekTag()
	{
		if (!HasData)
		{
			throw Failure("An element is missing.");
		}

		byte tag = _data[_position];
		return (tag & 0x1F) == 0x1F ? throw Failure("The tag has the high-tag-number form.") : tag;
	}

	/// <summary>Takes a constructed element and returns a reader over its contents.</summary>
	public BerReader ReadConstructed(byte tag)
	{
		if (_depth >= _limits.MaxDepth)
		{
			throw Failure("The message nests deeper than the limit.");
		}

		ReadOnlySpan<byte> content = Take(tag);
		return new BerReader(content, _limits, Offset - content.Length, _depth + 1);
	}

	/// <summary>Takes a string of octets that holds an encoding, and returns a reader over it.</summary>
	/// <remarks>The security parameters of version 3 travel this way (RFC 3414 section 2.4). The offsets stay those of the datagram.</remarks>
	public BerReader ReadEncapsulated()
	{
		BerReader content = ReadConstructed(BerTag.OCTET_STRING);
		return content._data.Length <= _limits.MaxOctetStringLength ? content : throw Failure("The octet string is longer than the limit.");
	}

	/// <summary>Takes a signed 32-bit integer.</summary>
	/// <remarks>Two's complement in as few octets as hold it (X.690 section 8.3).</remarks>
	public int ReadInteger32(byte tag = BerTag.INTEGER)
	{
		ReadOnlySpan<byte> content = TakeInteger(tag);
		if (content.Length > sizeof(int))
		{
			throw Failure("The integer does not fit in 32 bits.");
		}

		int number = (sbyte)content[0];
		foreach (byte octet in content[1..])
		{
			number = (number << 8) | octet;
		}

		return number;
	}

	/// <summary>Takes an unsigned 32-bit integer.</summary>
	/// <remarks>RFC 2578 section 7.1: 0 to 4294967295.</remarks>
	public uint ReadUnsigned32(byte tag)
	{
		ulong number = ReadUnsigned64(tag);
		return number <= uint.MaxValue ? (uint)number : throw Failure("The integer does not fit in 32 bits.");
	}

	/// <summary>Takes an unsigned 64-bit integer.</summary>
	/// <remarks>A value with the top bit set has a leading zero octet, as any positive two's complement number does (X.690 section 8.3).</remarks>
	public ulong ReadUnsigned64(byte tag = BerTag.COUNTER64)
	{
		ReadOnlySpan<byte> content = TakeInteger(tag);
		if (content[0] >= 0x80)
		{
			throw Failure("The unsigned integer is negative.");
		}

		if (content[0] == 0)
		{
			content = content[1..];
		}

		if (content.Length > sizeof(ulong))
		{
			throw Failure("The integer does not fit in 64 bits.");
		}

		ulong number = 0;
		foreach (byte octet in content)
		{
			number = (number << 8) | octet;
		}

		return number;
	}

	/// <summary>Takes a string of octets as a slice of the input.</summary>
	/// <remarks>The primitive form only (RFC 3417 section 8).</remarks>
	public ReadOnlySpan<byte> ReadOctets(byte tag = BerTag.OCTET_STRING)
	{
		ReadOnlySpan<byte> content = Take(tag);
		return content.Length <= _limits.MaxOctetStringLength ? content : throw Failure("The octet string is longer than the limit.");
	}

	/// <summary>Takes an element that has no contents.</summary>
	/// <remarks>X.690 section 8.8.2.</remarks>
	public void ReadNull(byte tag = BerTag.NULL)
	{
		if (!Take(tag).IsEmpty)
		{
			throw Failure("A null value has contents.");
		}
	}

	/// <summary>Takes an object identifier.</summary>
	/// <remarks>Base 128 sub-identifiers, the first of which holds two arcs (X.690 section 8.19); each is at most 4294967295 (RFC 2578 section 3.5).</remarks>
	public SnmpOid ReadObjectIdentifier(byte tag = BerTag.OBJECT_IDENTIFIER)
	{
		ReadOnlySpan<byte> content = Take(tag);
		if (content.IsEmpty || content[^1] >= 0x80)
		{
			throw Failure("The object identifier is empty or cut off.");
		}

		Span<uint> arcs = stackalloc uint[SnmpOid.MAX_ARCS];
		int limit = Math.Min(_limits.MaxOidArcs, SnmpOid.MAX_ARCS);
		int count = 0;
		ulong number = 0;
		bool starts = true;
		foreach (byte octet in content)
		{
			if (starts && octet == 0x80)
			{
				throw Failure("A sub-identifier has a redundant leading octet.");
			}

			number = (number << 7) | (uint)(octet & 0x7F);
			if (number > uint.MaxValue)
			{
				throw Failure("A sub-identifier does not fit in 32 bits.");
			}

			starts = octet < 0x80;
			if (!starts)
			{
				continue;
			}

			if (count + (count == 0 ? 2 : 1) > limit)
			{
				throw Failure("The object identifier has more sub-identifiers than the limit.");
			}

			if (count == 0)
			{
				uint first = (uint)Math.Min(number / 40, 2);
				arcs[count++] = first;
				number -= first * 40UL;
			}

			arcs[count++] = (uint)number;
			number = 0;
		}

		return SnmpOid.FromArcs(arcs[..count]);
	}

	/// <summary>Takes the value of a variable binding, of whatever kind it is.</summary>
	/// <remarks>
	/// The types of RFC 2578 section 7.1 and the exceptions of RFC 3416 section 3. A primitive element of another tag is kept as an unknown value, so that a type this package does not know does not end a walk.
	/// </remarks>
	public SnmpValue ReadValue()
	{
		byte tag = PeekTag();
		switch (tag)
		{
			case BerTag.INTEGER:
				return SnmpValue.Integer32(ReadInteger32());
			case BerTag.OCTET_STRING:
				return SnmpValue.OctetString(ReadOctets());
			case BerTag.NULL:
				ReadNull();
				return SnmpValue.Null;
			case BerTag.OBJECT_IDENTIFIER:
				return SnmpValue.ObjectIdentifier(ReadObjectIdentifier());
			case BerTag.IP_ADDRESS:
				ReadOnlySpan<byte> address = ReadOctets(tag);
				return address.Length == 4 ? SnmpValue.IpAddress(address) : throw Failure("An IpAddress does not have four octets.");
			case BerTag.COUNTER32:
				return SnmpValue.Counter32(ReadUnsigned32(tag));
			case BerTag.GAUGE32:
				return SnmpValue.Gauge32(ReadUnsigned32(tag));
			case BerTag.TIME_TICKS:
				return SnmpValue.TimeTicks(ReadUnsigned32(tag));
			case BerTag.OPAQUE:
				return SnmpValue.Opaque(ReadOctets(tag));
			case BerTag.COUNTER64:
				return SnmpValue.Counter64(ReadUnsigned64(tag));
			case BerTag.NO_SUCH_OBJECT:
				ReadNull(tag);
				return SnmpValue.NoSuchObject;
			case BerTag.NO_SUCH_INSTANCE:
				ReadNull(tag);
				return SnmpValue.NoSuchInstance;
			case BerTag.END_OF_MIB_VIEW:
				ReadNull(tag);
				return SnmpValue.EndOfMibView;
			default:
				return (tag & 0x20) == 0 ? SnmpValue.Unknown(tag, ReadOctets(tag)) : throw Failure("A value is constructed.");
		}
	}

	/// <summary>Refuses anything that is left.</summary>
	public readonly void EnsureEnd()
	{
		if (HasData)
		{
			throw Failure("Octets follow the last element.");
		}
	}

	private readonly SnmpDecodeException Failure(string message) => new(message, Offset);

	// Two's complement integers have at least one octet, and the first nine bits are not all alike (X.690 sections 8.3.1 and 8.3.2).
	private ReadOnlySpan<byte> TakeInteger(byte tag)
	{
		ReadOnlySpan<byte> content = Take(tag);
		if (content.IsEmpty)
		{
			throw Failure("The integer has no contents.");
		}

		return content.Length > 1 && ((content[0] == 0x00 && content[1] < 0x80) || (content[0] == 0xFF && content[1] >= 0x80))
			? throw Failure("The integer has a redundant leading octet.")
			: content;
	}

	// Takes the next element, which must have the tag, and returns its contents. Definite lengths only (RFC 3417 section 8); more length octets than needed are allowed (X.690 section 8.1.3.5).
	private ReadOnlySpan<byte> Take(byte tag)
	{
		_steps++;
		if (PeekTag() != tag)
		{
			throw Failure("The element has another tag than expected.");
		}

		_position++;
		byte first = NextOctet();
		ulong length = first;
		if (first >= 0x80)
		{
			int count = first & 0x7F;
			if (count == 0 || first == 0xFF || count > _limits.MaxLengthOctets)
			{
				throw Failure("The length form is indefinite, reserved or too long.");
			}

			length = 0;
			for (int i = 0; i < count; i++)
			{
				length = (length << 8) | NextOctet();
			}
		}

		if (length > (ulong)(_data.Length - _position))
		{
			throw Failure("The element ends after the data.");
		}

		ReadOnlySpan<byte> content = _data.Slice(_position, (int)length);
		_position += content.Length;
		return content;
	}

	private byte NextOctet() => HasData ? _data[_position++] : throw Failure("The element ends after the data.");
}
