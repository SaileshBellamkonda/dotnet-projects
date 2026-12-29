// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Text;
using System.Text.RegularExpressions;

namespace GoldBull.Workflow.Steps.Jira.Internal;

/// <summary>Writes a plain text for a field that Jira reads as wiki markup, so that it shows the text and makes nothing of it.</summary>
/// <remarks>
/// <para>
/// The escaping is that of the converter Atlassian publishes for wiki markup; it is not complete. A backslash goes before each character that
/// starts a link, a mention, an image, a macro, a table, a list or a text effect. An invisible word joiner (U+2060) follows each backslash of the
/// text, because two backslashes are a line break, and breaks a heading or a quote at the start of a line.
/// </para>
/// <para>
/// An address is left as it is, since a backslash in it would be shown, and Jira makes a link of it that shows where it leads. An emoticon without
/// brackets, such as <c>:D</c>, and the link that Jira makes of an issue key also remain.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal static partial class JiraWikiText
{
	private const char WORD_JOINER = '\u2060';

	private const int MATCH_TIMEOUT_MILLISECONDS = 1000;

	private static readonly SearchValues<char> _markup = SearchValues.Create("[]{}()!|*_-+^~#");

	/// <summary>Writes a plain text so that it stays one.</summary>
	/// <param name="text">The text.</param>
	/// <returns>The text with the markup escaped, and with a line feed for each line break.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
	public static string Escape(string text)
	{
		ArgumentNullException.ThrowIfNull(text);

		string lines = text.ReplaceLineEndings("\n");
		StringBuilder written = new(lines.Length);
		bool atLineStart = true;
		int index = 0;
		foreach (Match address in Address().Matches(lines))
		{
			AppendEscaped(written, lines, index, address.Index, ref atLineStart);

			// The characters that a link of Jira does not end with stay outside, and are escaped like the rest
			int length = address.ValueSpan.TrimEnd(".,);'").Length;
			_ = written.Append(lines, address.Index, length);
			index = address.Index + length;
			atLineStart = false;
		}

		AppendEscaped(written, lines, index, lines.Length, ref atLineStart);
		return written.ToString();
	}

	private static void AppendEscaped(StringBuilder written, string text, int start, int end, ref bool atLineStart)
	{
		for (int index = start; index < end; index++)
		{
			char current = text[index];
			if (current == '\\')
			{
				_ = written.Append(current).Append(WORD_JOINER);
			}
			else if (atLineStart && StartsBlock(text.AsSpan(index)))
			{
				_ = written.Append(current).Append(WORD_JOINER);
			}
			else
			{
				// A question mark means something only as a pair, which marks a citation
				if (_markup.Contains(current)
					|| (current == '?' && ((index > 0 && text[index - 1] == '?') || (index + 1 < text.Length && text[index + 1] == '?'))))
				{
					_ = written.Append('\\');
				}

				_ = written.Append(current);
			}

			atLineStart = current == '\n' || (atLineStart && current is ' ' or '\t');
		}
	}

	// A heading, h1. to h6., or a quote, bq.
	private static bool StartsBlock(ReadOnlySpan<char> line)
		=> line is ['h', >= '1' and <= '6', '.', ..] or ['b', 'q', '.', ..];

	// What Jira makes a link of. An exclamation mark ends it here, so that none starts an image.
	[GeneratedRegex("(?:(?:https?|ftps?|irc)://|mailto:)[A-Za-z0-9_?~^/#$%&'()*+,.:;<=@-]+", RegexOptions.CultureInvariant, MATCH_TIMEOUT_MILLISECONDS)]
	private static partial Regex Address();
}
