// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract;

/// <summary>
/// Shortens text that comes from the template author or from the input so that a diagnostic never echoes more than a
/// short excerpt.
/// </summary>
/// <remarks>
/// <para>
/// The cut keeps at most 64 characters and appends <c>...</c> when the text was longer. It never splits a surrogate
/// pair: when the 64th character would be the first half of a pair, the cut is one character earlier. Every control
/// character (Unicode category Cc, tab included) is replaced by <c>?</c>.
/// </para>
/// </remarks>
internal static class TextCutter
{
	/// <summary>
	/// The number of characters of author text that a diagnostic may hold.
	/// </summary>
	internal const int MAX_CHARS = 64;

	/// <summary>
	/// Cuts a text to the length of a diagnostic excerpt and replaces its control characters.
	/// </summary>
	/// <param name="text">The text to shorten.</param>
	/// <returns>The excerpt, with <c>...</c> appended when the text was cut.</returns>
	internal static string Cut(string text)
	{
		ArgumentNullException.ThrowIfNull(text);

		int keep = text.Length;
		bool cut = keep > MAX_CHARS;
		if (cut)
		{
			keep = MAX_CHARS;
			if (char.IsHighSurrogate(text[keep - 1]) && char.IsLowSurrogate(text[keep]))
			{
				keep--;
			}
		}

		bool hasControl = false;
		for (int i = 0; i < keep; i++)
		{
			if (char.IsControl(text[i]))
			{
				hasControl = true;
				break;
			}
		}

		if (!cut && !hasControl)
		{
			return text;
		}

		char[] buffer = new char[keep + (cut ? 3 : 0)];
		for (int i = 0; i < keep; i++)
		{
			buffer[i] = char.IsControl(text[i]) ? '?' : text[i];
		}

		if (cut)
		{
			buffer[keep] = '.';
			buffer[keep + 1] = '.';
			buffer[keep + 2] = '.';
		}

		return new string(buffer);
	}
}
