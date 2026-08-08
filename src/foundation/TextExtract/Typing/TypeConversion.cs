// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.Typing;

/// <summary>
/// Converts the captured text of a cell to its typed form.
/// </summary>
/// <remarks>
/// <para>
/// The conversion is a function of the text and of the format version of the template: no culture, environment or clock is
/// consulted and the text is never trimmed. Version 3 accepts more spellings of <c>mac</c>, <c>duration</c> and <c>bytes</c> than
/// the older versions, whose texts it reads the same way. A text that does not match the whole of the accepted text of its type
/// gives no cell. The only allocations are the cell and, when
/// the canonical text differs from the captured text, the canonical string; the parsers read spans and write into a stack buffer.
/// </para>
/// </remarks>
internal static class TypeConversion
{
	/// <summary>
	/// The size of the buffer that holds a canonical text: the longest is an IPv6 prefix of 43 characters.
	/// </summary>
	private const int BUFFER_LENGTH = PrefixText.MAX_LENGTH;

	/// <summary>
	/// Converts a text to the given type.
	/// </summary>
	/// <param name="type">The type; <see cref="FieldType.Text"/> has no typed form.</param>
	/// <param name="text">The captured text, in full.</param>
	/// <param name="formatVersion">The format version of the template that declares the field.</param>
	/// <returns>The typed cell, or <see langword="null"/> when the text is empty or not valid for the type, or the type is <see cref="FieldType.Text"/>.</returns>
	internal static TypedCell? Convert(FieldType type, string text, int formatVersion)
	{
		Span<char> buffer = stackalloc char[BUFFER_LENGTH];
		switch (type)
		{
			case FieldType.Int:
				return IntegerText.TryParseInt64(text, out long signed)
					? new TypedCell(type, text, CanonicalOf(text, buffer[..IntegerText.Format(signed, buffer)]), unchecked((ulong)signed), 0)
					: null;
			case FieldType.UInt:
				return IntegerText.TryParseUInt64(text, out ulong unsigned)
					? new TypedCell(type, text, CanonicalOf(text, buffer[..IntegerText.Format(unsigned, buffer)]), unsigned, 0)
					: null;
			case FieldType.Bytes:
				return ByteCountText.TryParse(text, formatVersion, out ulong count)
					? new TypedCell(type, text, CanonicalOf(text, buffer[..IntegerText.Format(count, buffer)]), count, 0)
					: null;
			case FieldType.Bool:
				return BooleanText.TryParse(text, out bool flag)
					? new TypedCell(type, text, BooleanText.Format(flag), flag ? 1UL : 0UL, 0)
					: null;
			case FieldType.IPv4:
				return Ipv4Text.TryParse(text, out uint address) ? new TypedCell(type, text, text, address, 0) : null;
			case FieldType.IPv6:
				return Ipv6Text.TryParse(text, out ulong high, out ulong low)
					? new TypedCell(type, text, CanonicalOf(text, buffer[..Ipv6Text.Format(high, low, buffer)]), low, high)
					: null;
			case FieldType.Mac:
				return MacText.TryParse(text, formatVersion, out ulong bits)
					? new TypedCell(type, text, CanonicalOf(text, buffer[..MacText.Format(bits, buffer)]), bits, 0)
					: null;
			case FieldType.Duration:
				return DurationText.TryParse(text, formatVersion, out long ticks)
					? new TypedCell(type, text, CanonicalOf(text, buffer[..DurationText.Format(ticks, buffer)]), unchecked((ulong)ticks), 0)
					: null;
			case FieldType.Decimal:
				return DecimalText.TryParse(text, out decimal number)
					? TypedCell.OfDecimal(text, CanonicalOf(text, buffer[..DecimalText.Format(number, buffer)]), number)
					: null;
			case FieldType.Cidr4:
				return PrefixText.TryParseIPv4(text, out uint prefix, out int prefixLength)
					? new TypedCell(type, text, text, prefix, 0, prefixLength)
					: null;
			case FieldType.Cidr6:
				return PrefixText.TryParseIPv6(text, out ulong first, out ulong last, out int bitCount)
					? new TypedCell(type, text, CanonicalOf(text, buffer[..PrefixText.Format(first, last, bitCount, buffer)]), last, first, bitCount)
					: null;
			default:
				return null;
		}
	}

	/// <summary>
	/// Gets the string of a canonical text, reusing the captured text when the two are equal.
	/// </summary>
	/// <param name="text">The captured text.</param>
	/// <param name="canonical">The canonical text, written in a buffer.</param>
	/// <returns><paramref name="text"/> when it equals <paramref name="canonical"/>, otherwise a new string.</returns>
	private static string CanonicalOf(string text, ReadOnlySpan<char> canonical) =>
		canonical.SequenceEqual(text) ? text : new string(canonical);
}
