// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.Json.JmesPath.Internal;

/// <summary>
/// Strings as code points, which is how expressions count their characters.
/// </summary>
internal static class CodePoints
{
	/// <summary>
	/// Splits a string into its code points.
	/// </summary>
	/// <param name="text">The string.</param>
	/// <returns>The code points; an unpaired surrogate counts as U+FFFD.</returns>
	public static int[] Of(string text)
	{
		int[] codePoints = new int[Count(text)];
		int index = 0;
		foreach (Rune rune in text.EnumerateRunes())
		{
			codePoints[index++] = rune.Value;
		}

		return codePoints;
	}

	/// <summary>
	/// Counts the code points of a string.
	/// </summary>
	/// <param name="text">The string.</param>
	/// <returns>The number of code points.</returns>
	public static int Count(string text)
	{
		int count = 0;
		foreach (Rune _ in text.EnumerateRunes())
		{
			count++;
		}

		return count;
	}

	/// <summary>
	/// Builds a string from code points.
	/// </summary>
	/// <param name="codePoints">Valid code points.</param>
	/// <returns>The string.</returns>
	public static string ToText(ReadOnlySpan<int> codePoints)
	{
		StringBuilder text = new(codePoints.Length);
		Span<char> units = stackalloc char[2];
		foreach (int codePoint in codePoints)
		{
			text.Append(units[..new Rune(codePoint).EncodeToUtf16(units)]);
		}

		return text.ToString();
	}
}
