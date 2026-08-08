// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.Linting;

/// <summary>
/// A set of characters, coarse enough to be a value of three words: every ASCII character has a bit of its own, and the characters
/// above ASCII are told apart by their category (a letter, a digit, a space or any other character) and, within a category, by one of
/// sixteen buckets.
/// </summary>
/// <remarks>
/// <para>
/// The linter only asks whether two sets share a character, so this is enough to keep <c>\s</c> and <c>\S</c>, or <c>\d</c> and
/// <c>\D</c>, apart outside ASCII as well, and to keep two different literal characters above ASCII apart (unless they fall into the
/// same bucket of the same category, which makes the check report a little more, never less). A class that names a range above ASCII
/// contains the whole category of each of the characters <c>U+00E9</c>, <c>U+0663</c>, <c>U+00A0</c> and <c>U+20AC</c> that the range
/// holds; a class escape such as <c>\w</c> contains the whole category.
/// </para>
/// </remarks>
/// <param name="Low">The characters U+0000 to U+003F, one bit each.</param>
/// <param name="High">The characters U+0040 to U+007F, one bit each.</param>
/// <param name="Extra">The characters above ASCII: sixteen bits for each of four categories, in the order letter, digit, space and any other character.</param>
internal readonly record struct CharacterSet(ulong Low, ulong High, ulong Extra)
{
	private const int BUCKETS = 16;
	private const int BUCKET_MASK = BUCKETS - 1;
	private const ulong LETTER_BUCKETS = 0xFFFFUL;
	private const ulong DIGIT_BUCKETS = LETTER_BUCKETS << BUCKETS;
	private const ulong SPACE_BUCKETS = LETTER_BUCKETS << (2 * BUCKETS);
	private const ulong OTHER_BUCKETS = LETTER_BUCKETS << (3 * BUCKETS);
	private const int ASCII_LIMIT = 128;
	private const int LOW_BITS = 64;
	private const int CASE_BIT = 32;
	private const ulong DIGITS = 0x3FFUL << '0';
	private const ulong WHITESPACE = (0x1FUL << '\t') | (1UL << ' ');
	private const ulong UPPER_CASE = 0x3FFFFFFUL << ('A' - LOW_BITS);
	private const ulong LOWER_CASE = 0x3FFFFFFUL << ('a' - LOW_BITS);
	private const ulong UNDERSCORE = 1UL << ('_' - LOW_BITS);

	// A character of each category above ASCII: a letter, a digit, a space and a symbol.
	private const char LETTER_PROBE = (char)0x00E9;
	private const char DIGIT_PROBE = (char)0x0663;
	private const char SPACE_PROBE = (char)0x00A0;
	private const char OTHER_PROBE = (char)0x20AC;

	/// <summary>
	/// Gets the set that holds no character.
	/// </summary>
	internal static CharacterSet Empty => default;

	/// <summary>
	/// Gets the set of the dot: every character except the line feed.
	/// </summary>
	internal static CharacterSet Dot => new(ulong.MaxValue & ~(1UL << '\n'), ulong.MaxValue, ulong.MaxValue);

	/// <summary>
	/// Gets the set of <c>\d</c>.
	/// </summary>
	internal static CharacterSet Digit => new(DIGITS, 0, DIGIT_BUCKETS);

	/// <summary>
	/// Gets the set of <c>\w</c>.
	/// </summary>
	internal static CharacterSet Word => new(DIGITS, UPPER_CASE | LOWER_CASE | UNDERSCORE, LETTER_BUCKETS | DIGIT_BUCKETS);

	/// <summary>
	/// Gets the set of <c>\s</c>.
	/// </summary>
	internal static CharacterSet Space => new(WHITESPACE, 0, SPACE_BUCKETS);

	/// <summary>
	/// Creates the set of one character.
	/// </summary>
	/// <param name="character">The character.</param>
	/// <returns>The set; a character above ASCII is represented by one bucket of its category.</returns>
	internal static CharacterSet Of(char character)
	{
		if (character < LOW_BITS)
		{
			return new CharacterSet(1UL << character, 0, 0);
		}

		if (character < ASCII_LIMIT)
		{
			return new CharacterSet(0, 1UL << (character - LOW_BITS), 0);
		}

		return new CharacterSet(0, 0, Classify(character));
	}

	/// <summary>
	/// Creates the set of one character as a case-insensitive pattern reads it.
	/// </summary>
	/// <param name="character">The character.</param>
	/// <returns>The set of the character, its lower-case form and its upper-case form (invariant culture).</returns>
	internal static CharacterSet OfIgnoringCase(char character)
	{
		return Of(character).Union(Of(char.ToLowerInvariant(character))).Union(Of(char.ToUpperInvariant(character)));
	}

	/// <summary>
	/// Creates the set of an inclusive range of characters.
	/// </summary>
	/// <param name="first">The first character of the range.</param>
	/// <param name="last">The last character of the range.</param>
	/// <returns>The set; empty when <paramref name="first"/> is above <paramref name="last"/>.</returns>
	internal static CharacterSet Range(char first, char last)
	{
		CharacterSet set = Empty;
		if (first > last)
		{
			return set;
		}

		for (int c = first; c <= last && c < ASCII_LIMIT; c++)
		{
			set = set.Union(Of((char)c));
		}

		ulong extra = 0;
		extra |= Covers(first, last, LETTER_PROBE) ? LETTER_BUCKETS : 0;
		extra |= Covers(first, last, DIGIT_PROBE) ? DIGIT_BUCKETS : 0;
		extra |= Covers(first, last, SPACE_PROBE) ? SPACE_BUCKETS : 0;
		extra |= Covers(first, last, OTHER_PROBE) ? OTHER_BUCKETS : 0;
		return set.Union(new CharacterSet(0, 0, extra));
	}

	/// <summary>
	/// Creates the union of this set and another.
	/// </summary>
	/// <param name="other">The other set.</param>
	/// <returns>The characters of either set.</returns>
	internal CharacterSet Union(CharacterSet other) => new(Low | other.Low, High | other.High, Extra | other.Extra);

	/// <summary>
	/// Creates the complement of this set.
	/// </summary>
	/// <returns>The characters that are not in this set.</returns>
	internal CharacterSet Complement() => new(~Low, ~High, ~Extra);

	/// <summary>
	/// Creates the set that a case-insensitive pattern reads for a class that holds this set.
	/// </summary>
	/// <returns>This set with the other case of each ASCII letter in it.</returns>
	internal CharacterSet FoldCase()
	{
		ulong upper = High & UPPER_CASE;
		ulong lower = High & LOWER_CASE;
		return new CharacterSet(Low, High | (upper << CASE_BIT) | (lower >> CASE_BIT), Extra);
	}

	/// <summary>
	/// Tells whether this set and another share a character.
	/// </summary>
	/// <param name="other">The other set.</param>
	/// <returns><see langword="true"/> when some character is in both.</returns>
	internal bool Intersects(CharacterSet other) => ((Low & other.Low) | (High & other.High)) != 0 || (Extra & other.Extra) != 0;

	private static bool Covers(char first, char last, char probe) => first <= probe && probe <= last;

	private static ulong Classify(char character)
	{
		int category;
		if (char.IsLetter(character))
		{
			category = 0;
		}
		else if (char.IsDigit(character))
		{
			category = 1;
		}
		else
		{
			category = char.IsWhiteSpace(character) ? 2 : 3;
		}

		return 1UL << ((category * BUCKETS) + (character & BUCKET_MASK));
	}
}
