// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Globalization;

namespace GoldBull.NetTiller.Protocol.Snmp.Loopback;

/// <summary>
/// The few BER forms the agent double needs, written from the rules of RFC 3417 section 8 and X.690 section 8. It shares no code with the package, so that a mistake of the codec cannot also be a mistake of
/// its test double.
/// </summary>
internal static class MiniBer
{
	/// <summary>One element: its identifier octet and its contents.</summary>
	internal readonly record struct Element(byte Tag, byte[] Content);

	public static byte[] Tlv(byte tag, ReadOnlySpan<byte> content) => [tag, .. Length(content.Length), .. content];

	public static byte[] Constructed(byte tag, params byte[][] children) => Tlv(tag, [.. children.SelectMany(static child => child)]);

	public static byte[] Sequence(params byte[][] children) => Constructed(0x30, children);

	public static byte[] Length(int length)
	{
		if (length < 128)
		{
			return [(byte)length];
		}

		byte[] bytes = new byte[sizeof(int)];
		BinaryPrimitives.WriteInt32BigEndian(bytes, length);
		byte[] used = [.. bytes.SkipWhile(static value => value == 0)];
		return [(byte)(0x80 | used.Length), .. used];
	}

	// Minimal two's complement: a leading octet goes while it only repeats the sign bit of the next one.
	public static byte[] Integer(long number, byte tag = 0x02)
	{
		byte[] bytes = new byte[sizeof(long)];
		BinaryPrimitives.WriteInt64BigEndian(bytes, number);
		int start = 0;
		while (start < bytes.Length - 1 && ((bytes[start] == 0x00 && bytes[start + 1] < 0x80) || (bytes[start] == 0xFF && bytes[start + 1] >= 0x80)))
		{
			start++;
		}

		return Tlv(tag, bytes.AsSpan(start));
	}

	// Nine octets, the first one zero, so that a set top bit is never read as a sign.
	public static byte[] Unsigned(ulong number, byte tag)
	{
		byte[] bytes = new byte[sizeof(ulong) + 1];
		BinaryPrimitives.WriteUInt64BigEndian(bytes.AsSpan(1), number);
		int start = 0;
		while (start < bytes.Length - 1 && bytes[start] == 0x00 && bytes[start + 1] < 0x80)
		{
			start++;
		}

		return Tlv(tag, bytes.AsSpan(start));
	}

	public static byte[] OctetString(ReadOnlySpan<byte> octets) => Tlv(0x04, octets);

	public static byte[] Null(byte tag = 0x05) => Tlv(tag, []);

	public static byte[] Oid(string dotted)
	{
		ArgumentNullException.ThrowIfNull(dotted);

		ulong[] arcs = [.. dotted.Split('.').Select(static arc => ulong.Parse(arc, CultureInfo.InvariantCulture))];
		List<byte> content = [];

		// X.690 8.19.4: the first two arcs are one sub-identifier.
		AddBase128(content, (arcs[0] * 40) + arcs[1]);
		foreach (ulong arc in arcs.Skip(2))
		{
			AddBase128(content, arc);
		}

		return Tlv(0x06, [.. content]);
	}

	/// <summary>Reads the elements that follow each other in the data. Any definite length form is read.</summary>
	/// <exception cref="FormatException">The data ends inside an element, or a length is indefinite.</exception>
	public static List<Element> Read(ReadOnlySpan<byte> data)
	{
		List<Element> elements = [];
		int position = 0;
		while (position < data.Length)
		{
			(byte tag, int length) = Header(data, ref position);
			elements.Add(new Element(tag, data.Slice(position, length).ToArray()));
			position += length;
		}

		return elements;
	}

	/// <summary>Reads the identifier and length octets at a position and leaves the position at the contents.</summary>
	/// <exception cref="FormatException">The data ends inside the element, or its length is indefinite.</exception>
	public static (byte Tag, int Length) Header(ReadOnlySpan<byte> data, ref int position)
	{
		byte tag = (byte)Next(data, ref position);
		int length = Next(data, ref position);
		if (length >= 0x80)
		{
			int count = length & 0x7F;
			if (count is 0 or > 4)
			{
				throw new FormatException("The length is not one the test double reads.");
			}

			length = 0;
			for (int i = 0; i < count; i++)
			{
				length = checked((length << 8) | Next(data, ref position));
			}
		}

		return length >= 0 && length <= data.Length - position ? (tag, length) : throw new FormatException("The element ends after the data.");
	}

	public static long ToInteger(ReadOnlySpan<byte> content)
	{
		long number = (sbyte)content[0];
		foreach (byte value in content[1..])
		{
			number = (number << 8) | value;
		}

		return number;
	}

	public static ulong ToUnsigned(ReadOnlySpan<byte> content)
	{
		ulong number = 0;
		foreach (byte value in content)
		{
			number = (number << 8) | value;
		}

		return number;
	}

	public static string ToOid(ReadOnlySpan<byte> content)
	{
		List<ulong> arcs = [];
		ulong arc = 0;
		foreach (byte value in content)
		{
			arc = (arc << 7) | (uint)(value & 0x7F);
			if (value < 0x80)
			{
				if (arcs.Count == 0)
				{
					ulong first = Math.Min(arc / 40, 2);
					arcs.Add(first);
					arc -= first * 40;
				}

				arcs.Add(arc);
				arc = 0;
			}
		}

		return content.Length > 0 && content[^1] < 0x80 ? string.Join('.', arcs) : throw new FormatException("The object identifier is cut off.");
	}

	private static int Next(ReadOnlySpan<byte> data, ref int position) =>
		position < data.Length ? data[position++] : throw new FormatException("The element ends after the data.");

	private static void AddBase128(List<byte> content, ulong number)
	{
		List<byte> digits = [(byte)(number & 0x7F)];
		for (number >>= 7; number > 0; number >>= 7)
		{
			digits.Insert(0, (byte)(0x80 | (number & 0x7F)));
		}

		content.AddRange(digits);
	}
}
