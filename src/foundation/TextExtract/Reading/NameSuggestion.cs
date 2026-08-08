// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.Reading;

/// <summary>
/// Chooses the name or word that was probably meant when a reading error is about an unknown one.
/// </summary>
/// <remarks>
/// <para>
/// A candidate is close to the written name when one edit turns one into the other, or at most two when the written name has six
/// or more characters. An edit inserts, deletes or replaces one character, so two swapped characters are two edits; characters are
/// compared exactly, case included. A suggestion is made only when exactly one candidate is close. A candidate whose length differs
/// by more than the number of edits is not compared, so a very long unknown word costs nothing more.
/// </para>
/// <para>
/// The words of the format that are candidates are those that the format version of the template reads in that place. The written
/// name is never one of the candidates: it would not be unknown.
/// </para>
/// </remarks>
internal static class NameSuggestion
{
	private const int LONG_NAME_LENGTH = 6;

	private static readonly string[] _versionOneKeywords = [Keywords.TEXTEXTRACT, Keywords.FIELD, Keywords.AT_END, Keywords.STATE, Keywords.MATCH];
	private static readonly string[] _versionTwoKeywords = [.. _versionOneKeywords, Keywords.EXAMPLE, Keywords.INPUT, Keywords.EXPECT];
	private static readonly string[] _versionThreeKeywords = [.. _versionTwoKeywords, Keywords.FRAGMENT];

	private static readonly string[] _versionOneOptions = [Keywords.CARRY, Keywords.BACKFILL, Keywords.COLLECT, Keywords.REQUIRED, Keywords.KEY, Keywords.PLACEHOLDER];
	private static readonly string[] _versionTwoOptions = [.. _versionOneOptions, Keywords.AS];
	private static readonly string[] _versionThreeOptions = [.. _versionTwoOptions, Keywords.DEFAULT];

	/// <summary>
	/// Finds the keyword that was probably meant by an unknown word at the start of a line.
	/// </summary>
	/// <param name="word">The word that was written.</param>
	/// <param name="formatVersion">The format version in force.</param>
	/// <returns>The keyword, or <see langword="null"/> when none or more than one is close.</returns>
	internal static string? Keyword(string word, int formatVersion) =>
		Find(word, formatVersion >= 3 ? _versionThreeKeywords : formatVersion >= 2 ? _versionTwoKeywords : _versionOneKeywords);

	/// <summary>
	/// Finds the field option that was probably meant by an unknown word after a field pattern.
	/// </summary>
	/// <param name="word">The word that was written.</param>
	/// <param name="formatVersion">The format version in force.</param>
	/// <returns>The option, or <see langword="null"/> when none or more than one is close.</returns>
	internal static string? FieldOption(string word, int formatVersion) =>
		Find(word, formatVersion >= 3 ? _versionThreeOptions : formatVersion >= 2 ? _versionTwoOptions : _versionOneOptions);

	/// <summary>
	/// Finds the type word that was probably meant by an unknown word after <c>as</c>.
	/// </summary>
	/// <param name="word">The word that was written.</param>
	/// <param name="formatVersion">The format version in force.</param>
	/// <returns>The type word, or <see langword="null"/> when none or more than one is close.</returns>
	internal static string? TypeWord(string word, int formatVersion) =>
		Find(word, Enum.GetValues<FieldType>().Select(FieldTypeWords.GetWord).Where(candidate => FieldTypeWords.TryParse(candidate, formatVersion, out _)));

	/// <summary>
	/// Finds the name that was probably meant among the declared names.
	/// </summary>
	/// <param name="name">The name that was written.</param>
	/// <param name="candidates">The names it may have meant, each once and none equal to <paramref name="name"/>.</param>
	/// <returns>The only close candidate, or <see langword="null"/> when none or more than one is close.</returns>
	internal static string? Find(string name, IEnumerable<string> candidates)
	{
		int edits = name.Length >= LONG_NAME_LENGTH ? 2 : 1;
		string? found = null;
		foreach (string candidate in candidates)
		{
			if (!IsWithin(name, candidate, edits))
			{
				continue;
			}

			if (found is not null)
			{
				return null;
			}

			found = candidate;
		}

		return found;
	}

	// Whether at most the given number of edits turn one text into the other. The common start costs no edit; after it, the first
	// difference is replaced, or a character of one side is dropped. The depth of the recursion is at most the number of edits.
	private static bool IsWithin(ReadOnlySpan<char> left, ReadOnlySpan<char> right, int edits)
	{
		if (Math.Abs(left.Length - right.Length) > edits)
		{
			return false;
		}

		int common = left.CommonPrefixLength(right);
		left = left[common..];
		right = right[common..];
		if (left.IsEmpty || right.IsEmpty)
		{
			return true;
		}

		return edits > 0
			&& (IsWithin(left[1..], right[1..], edits - 1)
				|| IsWithin(left[1..], right, edits - 1)
				|| IsWithin(left, right[1..], edits - 1));
	}
}
