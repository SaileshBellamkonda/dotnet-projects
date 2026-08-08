// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.Typing;

/// <summary>
/// Reads and writes the address texts of the <c>ipv6</c> type.
/// </summary>
/// <remarks>
/// <para>
/// A text is accepted in a form of RFC 4291 section 2.2: eight groups of one to four hexadecimal digits in either case, with one
/// <c>::</c> standing for a run of one or more zero groups, or with an IPv4 tail (a dotted quad that follows the rule of
/// <see cref="Ipv4Text"/>) in place of the last two groups. A zone (<c>%eth0</c>) and a prefix length (<c>/64</c>) are not part
/// of the type.
/// </para>
/// <para>
/// The canonical text follows RFC 5952: lower case, no leading zero in a group, and the first longest run of two or more zero groups
/// written as <c>::</c> (a single zero group is written <c>0</c>). One exception: an address of the block <c>::ffff:0:0/96</c>
/// keeps a dotted tail whatever way it was written, and every other address is written in groups only.
/// </para>
/// </remarks>
internal static class Ipv6Text
{
	/// <summary>
	/// The longest canonical text: eight groups of four digits and seven colons.
	/// </summary>
	internal const int MAX_LENGTH = 39;

	/// <summary>
	/// The number of 16-bit groups of an address.
	/// </summary>
	private const int GROUP_COUNT = 8;

	/// <summary>
	/// The longest text of a group.
	/// </summary>
	private const int MAX_GROUP_DIGITS = 4;

	/// <summary>
	/// The value of the sixth group of an address of the block <c>::ffff:0:0/96</c> (the high 80 bits are zero).
	/// </summary>
	private const ulong MAPPED_PREFIX = 0xFFFF;

	/// <summary>
	/// Reads an address.
	/// </summary>
	/// <param name="text">The text to read, in full.</param>
	/// <param name="high">Receives the first 64 bits of the address, or zero when the text is not valid.</param>
	/// <param name="low">Receives the last 64 bits of the address, or zero when the text is not valid.</param>
	/// <returns><see langword="true"/> when the text is an address in a form of RFC 4291 section 2.2.</returns>
	internal static bool TryParse(ReadOnlySpan<char> text, out ulong high, out ulong low)
	{
		high = 0;
		low = 0;
		Span<ushort> groups = stackalloc ushort[GROUP_COUNT];
		if (!TryReadGroups(text, groups, out int count, out int compressAt))
		{
			return false;
		}

		if (compressAt < 0)
		{
			if (count != GROUP_COUNT)
			{
				return false;
			}
		}
		else
		{
			// The "::" stands for at least one group, so at most seven groups are written.
			if (count >= GROUP_COUNT)
			{
				return false;
			}

			int after = count - compressAt;
			groups.Slice(compressAt, after).CopyTo(groups[(GROUP_COUNT - after)..]);
			groups.Slice(compressAt, GROUP_COUNT - after - compressAt).Clear();
		}

		for (int i = 0; i < GROUP_COUNT / 2; i++)
		{
			high = (high << 16) | groups[i];
			low = (low << 16) | groups[(GROUP_COUNT / 2) + i];
		}

		return true;
	}

	/// <summary>
	/// Writes the canonical text of an address.
	/// </summary>
	/// <param name="high">The first 64 bits of the address.</param>
	/// <param name="low">The last 64 bits of the address.</param>
	/// <param name="destination">The buffer; at least <see cref="MAX_LENGTH"/> characters.</param>
	/// <returns>The number of characters written.</returns>
	internal static int Format(ulong high, ulong low, Span<char> destination)
	{
		int length = 0;
		if (high == 0 && (low >> 32) == MAPPED_PREFIX)
		{
			"::ffff:".CopyTo(destination);
			length = 7;
			return length + Ipv4Text.Format((uint)low, destination[length..]);
		}

		Span<ushort> groups = stackalloc ushort[GROUP_COUNT];
		for (int i = 0; i < GROUP_COUNT / 2; i++)
		{
			int shift = 48 - (16 * i);
			groups[i] = (ushort)(high >> shift);
			groups[(GROUP_COUNT / 2) + i] = (ushort)(low >> shift);
		}

		FindLongestZeroRun(groups, out int runStart, out int runLength);
		for (int i = 0; i < GROUP_COUNT;)
		{
			if (i == runStart)
			{
				destination[length++] = ':';
				destination[length++] = ':';
				i += runLength;
				continue;
			}

			if (length > 0 && destination[length - 1] != ':')
			{
				destination[length++] = ':';
			}

			length += WriteGroup(groups[i], destination[length..]);
			i++;
		}

		return length;
	}

	/// <summary>
	/// Reads the groups of a text, noting where a <c>::</c> stood.
	/// </summary>
	/// <param name="text">The text to read.</param>
	/// <param name="groups">Receives the groups in the order written; an IPv4 tail takes two.</param>
	/// <param name="count">Receives the number of groups written.</param>
	/// <param name="compressAt">Receives the number of groups before the <c>::</c>, or <c>-1</c> when there is none.</param>
	/// <returns><see langword="true"/> when the text has the shape of an address; the number of groups is not checked.</returns>
	private static bool TryReadGroups(ReadOnlySpan<char> text, Span<ushort> groups, out int count, out int compressAt)
	{
		count = 0;
		compressAt = -1;
		int position = 0;
		if (text.IsEmpty)
		{
			return false;
		}

		if (text[0] == ':')
		{
			if (text.Length < 2 || text[1] != ':')
			{
				return false;
			}

			compressAt = 0;
			position = 2;
		}

		while (position < text.Length)
		{
			int start = position;
			int value = 0;
			while (position < text.Length && TryGetHexValue(text[position], out int digit))
			{
				value = (value << 4) | digit;
				position++;
				if (position - start > MAX_GROUP_DIGITS)
				{
					return false;
				}
			}

			if (position < text.Length && text[position] == '.')
			{
				// An IPv4 tail takes the place of the last two groups and runs to the end of the text.
				if (count > GROUP_COUNT - 2 || !Ipv4Text.TryParse(text[start..], out uint tail))
				{
					return false;
				}

				groups[count++] = (ushort)(tail >> 16);
				groups[count++] = (ushort)tail;
				return true;
			}

			if (position == start || count >= GROUP_COUNT)
			{
				return false;
			}

			groups[count++] = (ushort)value;
			if (position == text.Length)
			{
				return true;
			}

			if (text[position] != ':')
			{
				return false;
			}

			position++;
			if (position == text.Length)
			{
				return false;
			}

			if (text[position] == ':')
			{
				if (compressAt >= 0)
				{
					return false;
				}

				compressAt = count;
				position++;
				if (position < text.Length && text[position] == ':')
				{
					return false;
				}
			}
		}

		return true;
	}

	/// <summary>
	/// Finds the first longest run of zero groups, if it has two or more.
	/// </summary>
	/// <param name="groups">The eight groups.</param>
	/// <param name="start">Receives the position of the run, or <c>-1</c> when no run has two groups.</param>
	/// <param name="length">Receives the length of the run, or zero.</param>
	private static void FindLongestZeroRun(ReadOnlySpan<ushort> groups, out int start, out int length)
	{
		start = -1;
		length = 0;
		int runStart = -1;
		for (int i = 0; i < groups.Length; i++)
		{
			if (groups[i] != 0)
			{
				runStart = -1;
				continue;
			}

			if (runStart < 0)
			{
				runStart = i;
			}

			// Only a longer run replaces the best one, so the first of equal runs wins.
			if (i - runStart + 1 > length)
			{
				start = runStart;
				length = i - runStart + 1;
			}
		}

		if (length < 2)
		{
			start = -1;
			length = 0;
		}
	}

	/// <summary>
	/// Writes a group in lower-case hexadecimal without leading zeros.
	/// </summary>
	/// <param name="group">The group.</param>
	/// <param name="destination">The buffer; at least four characters.</param>
	/// <returns>The number of characters written.</returns>
	private static int WriteGroup(ushort group, Span<char> destination)
	{
		int digits = group > 0xFFF ? 4 : group > 0xFF ? 3 : group > 0xF ? 2 : 1;
		int value = group;
		for (int i = digits - 1; i >= 0; i--)
		{
			destination[i] = "0123456789abcdef"[value & 0xF];
			value >>= 4;
		}

		return digits;
	}

	/// <summary>
	/// Reads a hexadecimal digit in either case.
	/// </summary>
	/// <param name="c">The character.</param>
	/// <param name="value">Receives the value of the digit, or zero.</param>
	/// <returns><see langword="true"/> for <c>0</c> to <c>9</c>, <c>a</c> to <c>f</c> and <c>A</c> to <c>F</c>.</returns>
	internal static bool TryGetHexValue(char c, out int value)
	{
		if ((uint)(c - '0') <= 9)
		{
			value = c - '0';
			return true;
		}

		int lower = c | 0x20;
		if ((uint)(lower - 'a') <= 5)
		{
			value = lower - 'a' + 10;
			return true;
		}

		value = 0;
		return false;
	}
}
