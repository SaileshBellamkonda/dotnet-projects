// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Slack.Internal;

/// <summary>Treats text that goes to Slack and text that comes back from it.</summary>
internal static class SlackText
{
	/// <summary>Escapes the characters that Slack reads as markup, so that a text holds no mention and no link of its own.</summary>
	/// <param name="text">The text.</param>
	/// <returns>The text with <c>&amp;</c>, <c>&lt;</c> and <c>&gt;</c> written as entities.</returns>
	public static string Escape(string text)
		// The ampersand goes first, so that the entities written after it stay as they are
		=> text.Replace("&", "&amp;", StringComparison.Ordinal)
			.Replace("<", "&lt;", StringComparison.Ordinal)
			.Replace(">", "&gt;", StringComparison.Ordinal);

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
}
