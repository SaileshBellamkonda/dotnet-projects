// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Engine;

/// <summary>
/// What the read engine needs to know to tell a prompt that is still arriving from a prompt that has arrived.
/// </summary>
/// <remarks>
/// <para>
/// A device writes its prompt in one or more pieces. When a read matched the base prompt (the prompt without its terminator) and the line stops in the middle of a word, the rest of the prompt
/// is probably on its way: the read waits for the next piece, at most <see cref="PieceWait"/> for each and <see cref="TotalWait"/> altogether, so a check of the prompt never looks at half of it.
/// </para>
/// </remarks>
/// <param name="BasePrompt">The base prompt: the prompt without its terminator. Empty when it is not known, which switches the assembly off.</param>
/// <param name="Terminators">The characters or strings a prompt ends with.</param>
/// <param name="PieceWait">How long to wait for the next piece of the prompt.</param>
/// <param name="TotalWait">How long to wait for the prompt altogether.</param>
/// <param name="LogMessage">The expression for a log message at the start of a text, or <see langword="null"/> for a platform that prints none into the exchange.</param>
internal sealed record PromptAssembly(string BasePrompt, IReadOnlyList<string> Terminators, TimeSpan PieceWait, TimeSpan TotalWait, Regex? LogMessage = null)
{
	// The last characters of a prompt line on every supported platform family; the terminators of the platform are added to them.
	private const string COMMON_TERMINATORS = "#$>%]";

	/// <summary>Determines whether the last line of a text holds the base prompt.</summary>
	/// <param name="text">The text, which ends with the text a prompt pattern matched.</param>
	/// <returns><see langword="true"/> when the base prompt is known and the last line contains it.</returns>
	internal bool IsPromptLine(ReadOnlySpan<char> text) =>
		BasePrompt.Length > 0 && text[(text.LastIndexOf('\n') + 1)..].Contains(BasePrompt, StringComparison.Ordinal);

	/// <summary>Determines whether a log message of the device follows the matched prompt: it is then no part of the prompt line.</summary>
	/// <param name="text">The text after the match.</param>
	/// <returns><see langword="true"/> when the text begins with a message.</returns>
	/// <exception cref="RegexMatchTimeoutException">The expression ran out of match time.</exception>
	internal bool BeginsWithLogMessage(ReadOnlySpan<char> text) => LogMessage?.IsMatch(text) is true;

	/// <summary>Determines whether the last line of a text is a prompt line that has not been read to its end.</summary>
	/// <param name="text">The text, which ends with the text a prompt pattern matched.</param>
	/// <returns><see langword="true"/> when the last line contains the base prompt but does not end in a prompt terminator, and no escape sequence follows the prompt.</returns>
	internal bool IsIncomplete(ReadOnlySpan<char> text)
	{
		// Not a prompt line: another pattern matched, so there is no prompt to complete.
		if (!IsPromptLine(text))
		{
			return false;
		}

		ReadOnlySpan<char> line = text[(text.LastIndexOf('\n') + 1)..];
		int promptIndex = line.IndexOf(BasePrompt, StringComparison.Ordinal);

		if (line[promptIndex..].Contains('\u001b'))
		{
			// An escape sequence after the prompt (bracketed paste and the like) means the device has finished writing it.
			return false;
		}

		ReadOnlySpan<char> trimmed = line.TrimEnd();
		if (trimmed.IsEmpty || COMMON_TERMINATORS.Contains(trimmed[^1], StringComparison.Ordinal))
		{
			return false;
		}

		foreach (string terminator in Terminators)
		{
			if (terminator.Length > 0 && trimmed.EndsWith(terminator, StringComparison.Ordinal))
			{
				return false;
			}
		}

		return true;
	}
}
