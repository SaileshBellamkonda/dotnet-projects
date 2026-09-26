// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.TextExtract;

/// <summary>
/// Prepares text for a line of the report or of a message: a control character would end the line early, so it is
/// replaced, and text that comes from a file name is cut like the text of every other diagnostic.
/// </summary>
internal static class DiagnosticText
{
	/// <summary>
	/// The number of characters of foreign text that a diagnostic holds.
	/// </summary>
	private const int MAX_CHARS = 64;

	/// <summary>
	/// Replaces every control character (Unicode category Cc, tab included) with <c>?</c>.
	/// </summary>
	/// <param name="text">The text.</param>
	/// <returns>The text without control characters; the same instance when it has none.</returns>
	internal static string Sanitize(string text)
	{
		ArgumentNullException.ThrowIfNull(text);

		int first = -1;
		for (int i = 0; i < text.Length; i++)
		{
			if (char.IsControl(text[i]))
			{
				first = i;
				break;
			}
		}

		if (first < 0)
		{
			return text;
		}

		char[] buffer = text.ToCharArray();
		for (int i = first; i < buffer.Length; i++)
		{
			if (char.IsControl(buffer[i]))
			{
				buffer[i] = '?';
			}
		}

		return new string(buffer);
	}

	/// <summary>
	/// Shortens text that comes from a file name to the length of a diagnostic excerpt and replaces its control
	/// characters.
	/// </summary>
	/// <param name="text">The text.</param>
	/// <returns>
	/// At most 64 characters of the text with <c>...</c> appended when it was longer; the cut never splits a surrogate
	/// pair, and control characters are replaced by <c>?</c>.
	/// </returns>
	internal static string Cut(string text)
	{
		ArgumentNullException.ThrowIfNull(text);

		if (text.Length <= MAX_CHARS)
		{
			return Sanitize(text);
		}

		int keep = MAX_CHARS;
		if (char.IsHighSurrogate(text[keep - 1]) && char.IsLowSurrogate(text[keep]))
		{
			keep--;
		}

		return Sanitize(text[..keep]) + "...";
	}
}
