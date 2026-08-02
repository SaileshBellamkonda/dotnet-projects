// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.JmesPath.Internal;

/// <summary>
/// Searches a sequence for another one in time proportional to their lengths together, so that no needle makes a search quadratic.
/// </summary>
internal static class TextSearch
{
	/// <summary>
	/// Gets the work of a search, in the units of the work limit.
	/// </summary>
	/// <param name="subjectLength">The length of the sequence searched.</param>
	/// <param name="searchLength">The length of the sequence looked for.</param>
	/// <returns>The units to charge.</returns>
	public static long Cost(int subjectLength, int searchLength)
		=> ((long)subjectLength + searchLength) / 4;

	/// <summary>
	/// Finds the first or the last place a sequence occurs in another.
	/// </summary>
	/// <typeparam name="T">The element type.</typeparam>
	/// <param name="subject">The sequence searched.</param>
	/// <param name="search">The sequence looked for.</param>
	/// <param name="fromEnd">Whether to find the last place instead of the first.</param>
	/// <returns>
	/// The index of the first element of the match; -1 when there is none. An empty <paramref name="search"/> is found at the start,
	/// or at the end when <paramref name="fromEnd"/> is set.
	/// </returns>
	public static int IndexOf<T>(ReadOnlySpan<T> subject, ReadOnlySpan<T> search, bool fromEnd = false)
		where T : IEquatable<T>
	{
		int length = search.Length;
		if (length == 0)
		{
			return fromEnd ? subject.Length : 0;
		}

		if (length > subject.Length)
		{
			return -1;
		}

		// Looking for the last place is looking for the first one in both sequences read backwards.
		int[] failure = new int[length];
		for (int index = 1, matched = 0; index < length; index++)
		{
			while (matched > 0 && !At(search, index, fromEnd).Equals(At(search, matched, fromEnd)))
			{
				matched = failure[matched - 1];
			}

			if (At(search, index, fromEnd).Equals(At(search, matched, fromEnd)))
			{
				matched++;
			}

			failure[index] = matched;
		}

		for (int index = 0, matched = 0; index < subject.Length; index++)
		{
			while (matched > 0 && !At(subject, index, fromEnd).Equals(At(search, matched, fromEnd)))
			{
				matched = failure[matched - 1];
			}

			if (At(subject, index, fromEnd).Equals(At(search, matched, fromEnd)))
			{
				matched++;
			}

			if (matched == length)
			{
				return fromEnd ? subject.Length - 1 - index : index - length + 1;
			}
		}

		return -1;
	}

	private static T At<T>(ReadOnlySpan<T> sequence, int index, bool backwards)
		=> backwards ? sequence[sequence.Length - 1 - index] : sequence[index];
}
