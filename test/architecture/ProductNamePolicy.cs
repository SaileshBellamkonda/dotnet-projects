// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;

namespace GoldBull.Architecture;

/// <summary>
/// One occurrence of a banned product name.
/// </summary>
/// <param name="Index">The zero-based offset of the occurrence in the scanned text.</param>
/// <param name="Length">The length of the occurrence.</param>
/// <param name="Name">The banned name that matched, in lower case.</param>
internal readonly record struct NameHit(int Index, int Length, string Name);

/// <summary>
/// Finds the third-party product names that the product-name policy bans from the repository's own code and tests.
/// </summary>
/// <remarks>
/// <para>
/// Matching is by word, not by substring, because the short names (<c>ntc</c>, <c>ttp</c>) sit inside ordinary words
/// (<c>ClientCancellation</c>, <c>HttpClient</c>). Text is cut into runs of letters and digits; a run matches when it is a
/// banned name as a whole (<c>pyATS</c>, <c>NAPALM</c>) or when one of its camel-case segments is (<c>NtcIndex</c>,
/// <c>EmbeddedNtcTemplateProvider</c>, <c>napalm</c> in <c>napalm-style</c>). The comparison ignores case.
/// </para>
/// <para>
/// File names are scanned with the same function: the path separators, dots, hyphens and underscores cut a path into runs.
/// </para>
/// </remarks>
internal static partial class ProductNameMatcher
{
	/// <summary>
	/// The shortest banned name; a run or camel-case segment shorter than this cannot match.
	/// </summary>
	private const int MIN_NAME_LENGTH = 3;

	/// <summary>
	/// The banned product and library names. Format and protocol names (TextFSM, NETCONF, YANG, ...) are not on the list.
	/// </summary>
	public static readonly ImmutableArray<string> Names =
		["napalm", "scrapli", "nornir", "genie", "pyats", "unicon", "paramiko", "ncclient", "ntc", "ttp", "oxidized", "netconan", "rancid"];

	private static readonly FrozenSet<string> _nameSet = Names.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

	private static readonly SearchValues<string> _substrings = SearchValues.Create([.. Names], StringComparison.OrdinalIgnoreCase);

	/// <summary>
	/// Finds every banned name in a text.
	/// </summary>
	/// <param name="text">The text to scan.</param>
	/// <returns>The occurrences in text order; empty when the text is clean.</returns>
	public static IReadOnlyList<NameHit> Find(string text)
	{
		ArgumentNullException.ThrowIfNull(text);

		if (!text.AsSpan().ContainsAny(_substrings))
		{
			return [];
		}

		FrozenSet<string>.AlternateLookup<ReadOnlySpan<char>> lookup = _nameSet.GetAlternateLookup<ReadOnlySpan<char>>();
		List<NameHit> hits = [];

		foreach (ValueMatch run in WordRegex().EnumerateMatches(text))
		{
			ReadOnlySpan<char> word = text.AsSpan(run.Index, run.Length);

			if (word.Length < MIN_NAME_LENGTH || !word.ContainsAny(_substrings))
			{
				continue;
			}

			if (lookup.TryGetValue(word, out string? whole))
			{
				hits.Add(new NameHit(run.Index, run.Length, whole));
				continue;
			}

			int segmentStart = 0;

			for (int position = 1; position <= word.Length; position++)
			{
				if (position != word.Length && !IsBoundary(word, position))
				{
					continue;
				}

				ReadOnlySpan<char> segment = word[segmentStart..position];

				if (segment.Length >= MIN_NAME_LENGTH && lookup.TryGetValue(segment, out string? matched))
				{
					hits.Add(new NameHit(run.Index + segmentStart, segment.Length, matched));
				}

				segmentStart = position;
			}
		}

		return hits;
	}

	/// <summary>
	/// Reports whether a camel-case segment of a run ends before a position: a lower-case letter followed by an upper-case
	/// one, the last capital of an acronym followed by a lower-case letter, or a switch between letters and digits.
	/// </summary>
	/// <param name="word">The run of letters and digits.</param>
	/// <param name="position">The index of the character that would start a new segment; at least 1 and below the length.</param>
	/// <returns><see langword="true"/> when a segment boundary lies between the characters before and at the position.</returns>
	private static bool IsBoundary(ReadOnlySpan<char> word, int position)
	{
		char previous = word[position - 1];
		char current = word[position];

		if (char.IsLower(previous) && char.IsUpper(current))
		{
			return true;
		}

		if (char.IsUpper(previous) && char.IsUpper(current) && position + 1 < word.Length && char.IsLower(word[position + 1]))
		{
			return true;
		}

		return char.IsLetter(previous) != char.IsLetter(current);
	}

	[GeneratedRegex("[A-Za-z0-9]+", RegexOptions.CultureInvariant)]
	private static partial Regex WordRegex();
}
