// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Fortinet;

/// <summary>
/// The block structure of the FortiOS command line, as far as the engine follows it: where a prompt says a block is open, and how many lines of a send a device still holds when an <c>abort</c> discards the block
/// that held a rejected line.
/// </summary>
/// <remarks>
/// <para>
/// FortiOS keeps what a <c>config</c> or <c>edit</c> block has collected until the block ends. <c>end</c> (or <c>next</c>) applies it, <c>abort</c> discards it, and the prompt shows the open block,
/// <c>FGT-01 (port1) #</c>. A block can hold blocks: <c>config</c> opens one at any depth, <c>edit</c> opens an entry, <c>next</c> closes the entry on top, and <c>end</c> closes the innermost <c>config</c> together
/// with the entries inside it.
/// </para>
/// </remarks>
internal static partial class FortinetBlocks
{
	private const int MATCH_TIMEOUT_MS = 5000;

	private const string CONFIG = "config";

	private const string EDIT = "edit";

	private const string NEXT = "next";

	private const string END = "end";

	private const string ABORT = "abort";

	private const string EXIT = "exit";

	private const string QUIT = "quit";

	private static readonly string[] _blockKeywords = [CONFIG, EDIT, NEXT, END, ABORT, EXIT, QUIT];

	/// <summary>Determines whether a prompt shows an open block (<c>FGT-01 (port1) #</c>) rather than the top level (<c>FGT-01 #</c>).</summary>
	/// <param name="prompt">The prompt, cut and trimmed; it may be empty when no prompt was read.</param>
	/// <returns><see langword="true"/> when the prompt holds a parenthesized context before its terminator.</returns>
	internal static bool ShowsBlock(string prompt)
	{
		ArgumentNullException.ThrowIfNull(prompt);

		return ContextPromptRegex().IsMatch(prompt);
	}

	/// <summary>Counts the lines of a send that came before the outermost block that was still open at a rejected line, that is, the lines an <c>abort</c> leaves on the device.</summary>
	/// <param name="commands">The lines of the send.</param>
	/// <param name="rejectedIndex">The zero-based index of the rejected line.</param>
	/// <returns>
	/// The index of the line that opened the outermost open block, or <paramref name="rejectedIndex"/> when no block was open; <see langword="null"/> when the depth cannot be established (a line of the send is an
	/// <c>abort</c>, <c>exit</c> or <c>quit</c> or a shortened form of a block command, or the index is not one of the lines).
	/// </returns>
	/// <remarks>
	/// <para>
	/// Only the lines before the rejected one are followed: the rejected line did not open anything. <c>config</c> and <c>edit</c> open a block, <c>next</c> closes the <c>edit</c> on top, and <c>end</c> closes the
	/// innermost <c>config</c> together with what is inside it. A <c>next</c> does not apply the entry until the outermost block ends, which is why an entry that was closed inside a block that is still open is
	/// discarded with it. Nothing about a line other than its first word is looked at, and no line is quoted anywhere.
	/// </para>
	/// <para>The model is checked against the scripted device only; it is not verified against a FortiGate.</para>
	/// </remarks>
	internal static int? LinesBeforeOutermostOpenBlock(IReadOnlyList<string> commands, int rejectedIndex)
	{
		ArgumentNullException.ThrowIfNull(commands);

		if (rejectedIndex < 0 || rejectedIndex > commands.Count)
		{
			return null;
		}

		List<(bool IsConfig, int Index)> open = [];
		for (int index = 0; index < rejectedIndex; index++)
		{
			string word = FirstWord(commands[index]);
			if (string.Equals(word, CONFIG, StringComparison.OrdinalIgnoreCase))
			{
				open.Add((true, index));
			}
			else if (string.Equals(word, EDIT, StringComparison.OrdinalIgnoreCase))
			{
				open.Add((false, index));
			}
			else if (string.Equals(word, END, StringComparison.OrdinalIgnoreCase))
			{
				// Closes the innermost config block, and the entries inside it.
				while (open.Count > 0)
				{
					(bool isConfig, int _) = open[^1];
					open.RemoveAt(open.Count - 1);
					if (isConfig)
					{
						break;
					}
				}
			}
			else if (string.Equals(word, NEXT, StringComparison.OrdinalIgnoreCase))
			{
				if (open.Count > 0 && !open[^1].IsConfig)
				{
					open.RemoveAt(open.Count - 1);
				}
			}
			else if (string.Equals(word, ABORT, StringComparison.OrdinalIgnoreCase)
				|| string.Equals(word, EXIT, StringComparison.OrdinalIgnoreCase)
				|| string.Equals(word, QUIT, StringComparison.OrdinalIgnoreCase))
			{
				// The caller's own abort discards lines that are not the last ones, and an exit ends the session: a leading count no longer describes the device.
				return null;
			}
			else if (IsAbbreviationOfBlockKeyword(word))
			{
				// The device accepts command abbreviations (conf, ed, en, nex, abo): a line that may be a block command in disguise makes the depth unknown.
				return null;
			}
		}

		return open.Count == 0 ? rejectedIndex : open[0].Index;
	}

	/// <summary>Determines whether a word is a shortened form (two characters or more) of a command that opens, closes or leaves a block.</summary>
	/// <param name="word">The first word of a line.</param>
	/// <returns><see langword="true"/> when the word is a proper prefix of <c>config</c>, <c>edit</c>, <c>next</c>, <c>end</c>, <c>abort</c>, <c>exit</c> or <c>quit</c>, ignoring case.</returns>
	/// <remarks>The device accepts the shortest unambiguous form of a command. The model does not follow such a line, so the count is not known when there is one; a word that is a prefix of two of the commands (<c>ex</c>) is refused as well, which only makes the count unknown.</remarks>
	private static bool IsAbbreviationOfBlockKeyword(string word)
	{
		if (word.Length < 2)
		{
			return false;
		}

		foreach (string keyword in _blockKeywords)
		{
			if (word.Length < keyword.Length && keyword.StartsWith(word, StringComparison.OrdinalIgnoreCase))
			{
				return true;
			}
		}

		return false;
	}

	/// <summary>Gets the first word of a line, without its leading white space.</summary>
	/// <param name="line">The line.</param>
	/// <returns>The characters up to the first space or tab.</returns>
	private static string FirstWord(string line)
	{
		ReadOnlySpan<char> text = line.AsSpan().TrimStart();
		int end = text.IndexOfAny(' ', '\t');
		return (end < 0 ? text : text[..end]).ToString();
	}

	// A prompt inside a block shows it in parentheses before the terminator: FGT-01 (port1) # (a plain prompt is FGT-01 #).
	[GeneratedRegex(@"\s\([^)\r\n]+\)\s*[#$]\s*$", RegexOptions.CultureInvariant, MATCH_TIMEOUT_MS)]
	private static partial Regex ContextPromptRegex();
}
