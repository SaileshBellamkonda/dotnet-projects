// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Text;

namespace GoldBull.Ssh.Server.Authentication;

/// <summary>Prepares a string for comparison, so that one text written in different ways compares as equal.</summary>
/// <remarks>
/// <para>
/// The steps are the mapping, the KC normalization, the prohibited characters and the bidirectional rule. The tables of
/// right-to-left characters and of prohibited characters are those of the profile. Its table of left-to-right characters
/// is stood for by the Unicode categories of letters, letter numbers and spacing marks, and its unassigned code points,
/// which count only for a string that is stored, by those the running .NET does not know. Normalization needs
/// globalization data: in the invariant globalization mode of .NET that step returns its input, so two ways of
/// writing one text can compare as different there, while the other steps still apply.
/// </para>
/// <para>
/// Specification: RFC 4013 section 2; RFC 3454 sections 3 to 7 and appendices B to D.
/// </para>
/// </remarks>
internal static class SshStringPreparation
{
	// Non-ASCII spaces are mapped to a space (RFC 3454 table C.1.2).
	private static ReadOnlySpan<int> Spaces =>
		[0x00A0, 0x00A0, 0x1680, 0x1680, 0x2000, 0x200B, 0x202F, 0x202F, 0x205F, 0x205F, 0x3000, 0x3000];

	// Characters mapped to nothing (table B.1).
	private static ReadOnlySpan<int> Nothing =>
		[0x00AD, 0x00AD, 0x034F, 0x034F, 0x1806, 0x1806, 0x180B, 0x180D, 0x200B, 0x200D, 0x2060, 0x2060, 0xFE00, 0xFE0F, 0xFEFF, 0xFEFF];

	// Tables C.1.2, C.2.1, C.2.2, C.3, C.4 without the last two code points of each plane, C.5, C.6, C.7, C.8 and C.9.
	private static ReadOnlySpan<int> Prohibited =>
	[
		0x0000, 0x001F, 0x007F, 0x009F, 0x00A0, 0x00A0, 0x0340, 0x0341, 0x06DD, 0x06DD, 0x070F, 0x070F, 0x1680, 0x1680,
		0x180E, 0x180E, 0x2000, 0x200F, 0x2028, 0x202F, 0x205F, 0x2063, 0x206A, 0x206F, 0x2FF0, 0x2FFB, 0x3000, 0x3000,
		0xD800, 0xF8FF, 0xFDD0, 0xFDEF, 0xFEFF, 0xFEFF, 0xFFF9, 0xFFFD, 0x1D173, 0x1D17A, 0xE0001, 0xE0001,
		0xE0020, 0xE007F, 0xF0000, 0x10FFFF,
	];

	// Characters of a right-to-left script (table D.1).
	private static ReadOnlySpan<int> RightToLeft =>
	[
		0x05BE, 0x05BE, 0x05C0, 0x05C0, 0x05C3, 0x05C3, 0x05D0, 0x05EA, 0x05F0, 0x05F4, 0x061B, 0x061B, 0x061F, 0x061F,
		0x0621, 0x063A, 0x0640, 0x064A, 0x066D, 0x066F, 0x0671, 0x06D5, 0x06DD, 0x06DD, 0x06E5, 0x06E6, 0x06FA, 0x06FE,
		0x0700, 0x070D, 0x0710, 0x0710, 0x0712, 0x072C, 0x0780, 0x07A5, 0x07B1, 0x07B1, 0x200F, 0x200F, 0xFB1D, 0xFB1D,
		0xFB1F, 0xFB28, 0xFB2A, 0xFB36, 0xFB38, 0xFB3C, 0xFB3E, 0xFB3E, 0xFB40, 0xFB41, 0xFB43, 0xFB44, 0xFB46, 0xFBB1,
		0xFBD3, 0xFD3D, 0xFD50, 0xFD8F, 0xFD92, 0xFDC7, 0xFDF0, 0xFDFC, 0xFE70, 0xFE74, 0xFE76, 0xFEFC,
	];

	/// <summary>Prepares a string with the profile for user names and passwords.</summary>
	/// <param name="input">The string as it came.</param>
	/// <param name="stored">Whether the result is kept, which also refuses unassigned code points.</param>
	/// <returns>
	/// A pinned array of exactly the prepared characters, which the caller clears, or <see langword="null"/> when the
	/// profile refuses the string.
	/// </returns>
	public static char[]? Prepare(ReadOnlySpan<char> input, bool stored)
	{
		char[] mapped = GC.AllocateArray<char>(input.Length, pinned: true);
		char[] normalized = [];

		try
		{
			int length = 0;

			foreach (Rune rune in input.EnumerateRunes())
			{
				if (In(Spaces, rune.Value))
				{
					mapped[length++] = ' ';
				}
				else if (IsNonCharacter(rune.Value))
				{
					// Prohibited, and the normalization of .NET does not take them.
					return null;
				}
				else if (!In(Nothing, rune.Value))
				{
					length += rune.EncodeToUtf16(mapped.AsSpan(length));
				}
			}

			ReadOnlySpan<char> source = mapped.AsSpan(0, length);
			normalized = GC.AllocateArray<char>(source.GetNormalizedLength(NormalizationForm.FormKC), pinned: true);

			if (!source.TryNormalize(normalized, out int written, NormalizationForm.FormKC) || !IsAllowed(normalized.AsSpan(0, written), stored))
			{
				return null;
			}

			char[] prepared = GC.AllocateArray<char>(written, pinned: true);
			normalized.AsSpan(0, written).CopyTo(prepared);

			return prepared;
		}
		finally
		{
			Array.Clear(mapped);
			Array.Clear(normalized);
		}
	}

	private static bool IsAllowed(ReadOnlySpan<char> text, bool stored)
	{
		bool rightToLeft = false;
		bool leftToRight = false;
		bool first = false;
		bool last = false;
		bool start = true;

		foreach (Rune rune in text.EnumerateRunes())
		{
			UnicodeCategory category = Rune.GetUnicodeCategory(rune);

			if (In(Prohibited, rune.Value) || IsNonCharacter(rune.Value) || (stored && category == UnicodeCategory.OtherNotAssigned))
			{
				return false;
			}

			last = In(RightToLeft, rune.Value);
			first = start ? last : first;
			start = false;
			rightToLeft |= last;
			leftToRight |= !last && (Rune.IsLetter(rune) || category is UnicodeCategory.LetterNumber or UnicodeCategory.SpacingCombiningMark);
		}

		return !rightToLeft || (!leftToRight && first && last);
	}

	private static bool IsNonCharacter(int value) => (value & 0xFFFE) == 0xFFFE || value is >= 0xFDD0 and <= 0xFDEF;

	// A table holds the first and the last code point of each range, one range after the other.
	private static bool In(ReadOnlySpan<int> ranges, int value)
	{
		for (int i = 0; i < ranges.Length; i += 2)
		{
			if (value >= ranges[i] && value <= ranges[i + 1])
			{
				return true;
			}
		}

		return false;
	}
}
