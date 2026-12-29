// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.Workflow.Steps.Slack.Internal;

/// <summary>Treats text that goes to Slack and text that comes back from it.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal static class SlackText
{
	private const string CUT_MARK = " [cut]";

	/// <summary>Escapes the characters that Slack reads as markup, so that a text holds no mention and no link of its own.</summary>
	/// <param name="text">The text.</param>
	/// <returns>The text with <c>&amp;</c>, <c>&lt;</c> and <c>&gt;</c> written as entities.</returns>
	public static string Escape(string text)
		// The ampersand goes first, so that the entities written after it stay as they are
		=> text.Replace("&", "&amp;", StringComparison.Ordinal)
			.Replace("<", "&lt;", StringComparison.Ordinal)
			.Replace(">", "&gt;", StringComparison.Ordinal);

	/// <summary>Makes a text of a workflow or a user fit for a <c>plain_text</c> object of a card.</summary>
	/// <param name="text">The text, which is not trusted.</param>
	/// <param name="maxLength">The longest result, in UTF-16 characters, the mark of a cut included.</param>
	/// <param name="singleLine">Whether a line break becomes a space.</param>
	/// <returns>
	/// The text escaped as <see cref="Escape"/> does it, with control characters written as spaces and the characters that change the direction of
	/// writing left out. A longer text is cut between two characters or entities and ends in <c>[cut]</c>.
	/// </returns>
	public static string Plain(string text, int maxLength, bool singleLine)
	{
		StringBuilder result = new();

		// How much of the result stays when the mark of a cut has to follow
		int kept = 0;
		foreach (Rune rune in text.EnumerateRunes())
		{
			string shown = Shown(rune, singleLine);
			if (result.Length + shown.Length > maxLength)
			{
				result.Length = kept;
				return result.Append(CUT_MARK).ToString();
			}

			_ = result.Append(shown);
			if (result.Length <= maxLength - CUT_MARK.Length)
			{
				kept = result.Length;
			}
		}

		return result.ToString();
	}

	/// <summary>Cuts a text of an answer to <see cref="SlackLimits.MAX_TEXT_LENGTH"/> without splitting a character.</summary>
	/// <param name="text">The text, with its secrets already taken out.</param>
	/// <returns>The text, or its beginning.</returns>
	public static string Cut(string text)
	{
		if (text.Length <= SlackLimits.MAX_TEXT_LENGTH)
		{
			return text;
		}

		int length = char.IsHighSurrogate(text[SlackLimits.MAX_TEXT_LENGTH - 1]) ? SlackLimits.MAX_TEXT_LENGTH - 1 : SlackLimits.MAX_TEXT_LENGTH;
		return text[..length];
	}

	private static string Shown(Rune rune, bool singleLine) => rune.Value switch
	{
		'&' => "&amp;",
		'<' => "&lt;",
		'>' => "&gt;",
		'\n' or 0x2028 or 0x2029 => singleLine ? " " : "\n",
		'\r' => string.Empty,

		// Marks, embeddings, overrides and isolates, which can show a text in another order than it is written
		0x061C or 0x200E or 0x200F or (>= 0x202A and <= 0x202E) or (>= 0x2066 and <= 0x2069) => string.Empty,
		_ => Rune.IsControl(rune) ? " " : rune.ToString(),
	};
}
