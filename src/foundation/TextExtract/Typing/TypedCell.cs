// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Net;

namespace GoldBull.TextExtract.Typing;

/// <summary>
/// The typed form of one cell: the captured text, the type, the canonical text and the value as raw bits.
/// </summary>
/// <remarks>
/// <para>
/// A cell is immutable and holds one reference-sized payload of <see cref="FieldValue"/>, so a value without a type costs nothing
/// extra. The bits depend on the type: the two's complement of a signed integer, an unsigned integer or a byte count, zero or one for
/// a Boolean, the ticks of a duration, the 32 bits of an IPv4 address or prefix, the 48 bits of a hardware address, or, for an IPv6
/// address or prefix, the first 64 bits in <see cref="High"/> and the last 64 in <see cref="Low"/>. A decimal number keeps its four
/// 32-bit parts in the two, and a prefix keeps its length in <see cref="PrefixLength"/>. An address object is made only when it is
/// asked for.
/// </para>
/// </remarks>
internal sealed class TypedCell
{
	/// <summary>
	/// Initializes a typed cell.
	/// </summary>
	/// <param name="type">The type of the cell; not <see cref="FieldType.Text"/>.</param>
	/// <param name="text">The captured text.</param>
	/// <param name="canonical">The canonical text; the same string as <paramref name="text"/> when they are equal.</param>
	/// <param name="low">The raw value, or the last 64 bits of an IPv6 address.</param>
	/// <param name="high">The first 64 bits of an IPv6 address, the second half of a decimal number, and zero for every other type.</param>
	/// <param name="prefixLength">The prefix length of a prefix, and zero for every other type.</param>
	internal TypedCell(FieldType type, string text, string canonical, ulong low, ulong high, int prefixLength = 0)
	{
		Type = type;
		Text = text;
		Canonical = canonical;
		Low = low;
		High = high;
		PrefixLength = (byte)prefixLength;
	}

	/// <summary>
	/// Gets the type of the cell.
	/// </summary>
	internal FieldType Type { get; }

	/// <summary>
	/// Gets the prefix length of a prefix cell; zero for every other cell. A byte, so that it takes no room of its own beside the type.
	/// </summary>
	internal byte PrefixLength { get; }

	/// <summary>
	/// Gets the captured text, as written.
	/// </summary>
	internal string Text { get; }

	/// <summary>
	/// Gets the canonical text of the value.
	/// </summary>
	internal string Canonical { get; }

	/// <summary>
	/// Gets the raw value, or the last 64 bits of an IPv6 address.
	/// </summary>
	internal ulong Low { get; }

	/// <summary>
	/// Gets the first 64 bits of an IPv6 address.
	/// </summary>
	internal ulong High { get; }

	/// <summary>
	/// Makes the cell of a decimal number.
	/// </summary>
	/// <param name="text">The captured text.</param>
	/// <param name="canonical">The canonical text.</param>
	/// <param name="value">The number.</param>
	/// <returns>A cell of the type <see cref="FieldType.Decimal"/>.</returns>
	internal static TypedCell OfDecimal(string text, string canonical, decimal value)
	{
		Span<int> parts = stackalloc int[4];
		_ = decimal.GetBits(value, parts);
		ulong low = unchecked((uint)parts[0] | ((ulong)(uint)parts[1] << 32));
		ulong high = unchecked((uint)parts[2] | ((ulong)(uint)parts[3] << 32));
		return new TypedCell(FieldType.Decimal, text, canonical, low, high);
	}

	/// <summary>
	/// Makes the number of a decimal cell.
	/// </summary>
	/// <returns>The number with the scale it was read with.</returns>
	internal decimal ToDecimal()
	{
		ReadOnlySpan<int> parts =
		[
			unchecked((int)Low),
			unchecked((int)(Low >> 32)),
			unchecked((int)High),
			unchecked((int)(High >> 32)),
		];
		return new decimal(parts);
	}

	/// <summary>
	/// Makes the address object of an address or a prefix cell.
	/// </summary>
	/// <returns>A new address; an IPv6 cell gives an IPv6 address also for an address of the block <c>::ffff:0:0/96</c>.</returns>
	internal IPAddress ToAddress()
	{
		if (Type is FieldType.IPv4 or FieldType.Cidr4)
		{
			Span<byte> octets = stackalloc byte[4];
			BinaryPrimitives.WriteUInt32BigEndian(octets, (uint)Low);
			return new IPAddress(octets);
		}

		Span<byte> bytes = stackalloc byte[16];
		BinaryPrimitives.WriteUInt64BigEndian(bytes, High);
		BinaryPrimitives.WriteUInt64BigEndian(bytes[8..], Low);
		return new IPAddress(bytes);
	}
}
