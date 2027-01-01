// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Model;

namespace GoldBull.Lode.Canonical;

/// <summary>
/// The order of map entries in the sorted form: by the code points of their keys.
/// </summary>
internal static class SortedForm
{
	/// <summary>Gets the entries of a map in the sorted order.</summary>
	/// <param name="map">The map.</param>
	/// <returns>A new array.</returns>
	public static KeyValuePair<string, LodeNode>[] Order(LodeMap map)
	{
		KeyValuePair<string, LodeNode>[] entries = [.. map.Entries];
		Array.Sort(entries, static (first, second) => CompareByCodePoint(first.Key, second.Key));
		return entries;
	}

	// The ordinal order of UTF-16 code units puts U+E000 to U+FFFF after the characters that take two units.
	private static int CompareByCodePoint(string first, string second)
	{
		int common = first.AsSpan().CommonPrefixLength(second);
		return common == first.Length || common == second.Length
			? first.Length.CompareTo(second.Length)
			: Rank(first[common]).CompareTo(Rank(second[common]));
	}

	private static int Rank(char unit)
	{
		if (char.IsSurrogate(unit))
		{
			return unit + 0x2000;
		}

		return unit >= 0xE000 ? unit - 0x800 : unit;
	}
}
