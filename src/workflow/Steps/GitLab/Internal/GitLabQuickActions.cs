// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.Workflow.Steps.GitLab.Internal;

/// <summary>Takes the meaning of a quick action from a text of workflow input.</summary>
/// <remarks>
/// GitLab runs a line that starts with <c>/</c>, in the description of an issue or a merge request and in a note, as a command with the rights of
/// the token. A <c>\</c> before the <c>/</c> is a Markdown escape that shows the <c>/</c> alone. Every such line is escaped, also in code, where
/// the <c>\</c> shows: GitLab does not document which lines it passes over, and a reading of the Markdown that differs from its own would leave a
/// command in place.
/// </remarks>
internal static class GitLabQuickActions
{
	/// <summary>Gives a text as it is sent.</summary>
	/// <param name="text">The text of workflow input.</param>
	/// <param name="allow">Whether the request allows quick actions.</param>
	/// <returns>The text with every line that starts with <c>/</c>, after blanks, escaped; unchanged when quick actions are allowed.</returns>
	public static string Apply(string text, bool allow)
	{
		if (allow || !text.Contains('/', StringComparison.Ordinal))
		{
			return text;
		}

		StringBuilder sent = new(text.Length + 8);
		bool atStart = true;
		foreach (char character in text)
		{
			if (character is '\n' or '\r' or '\u0085' or '\u2028' or '\u2029')
			{
				atStart = true;
			}
			else if (atStart && character == '/')
			{
				_ = sent.Append('\\');
				atStart = false;
			}
			else if (!char.IsWhiteSpace(character) && char.GetUnicodeCategory(character) != UnicodeCategory.Format)
			{
				// Blanks and marks of no width, such as a byte order mark, may be dropped before the line is read
				atStart = false;
			}

			_ = sent.Append(character);
		}

		return sent.ToString();
	}
}
