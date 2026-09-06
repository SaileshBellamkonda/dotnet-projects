// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Drivers;

/// <summary>
/// The text a device prints when it rejects the command that displays a configuration, as one expression every platform shares.
/// </summary>
/// <remarks>
/// <para>
/// The expression is matched against the first line of text of the reply only, with <see cref="RegexOptions.IgnoreCase"/> and <see cref="RegexOptions.Multiline"/>, so it stays specific to the start of a line.
/// Every alternative ends at a boundary: a keyword that is followed by more of a word ("failover") or by a hyphen ("fail-safe") is not the rejection. A platform adds its own patterns to the
/// descriptor with <see cref="ErrorScope.Retrieval"/>.
/// </para>
/// </remarks>
internal static class ConfigRetrievalErrors
{
	private const string WORD_END = @"(?![\w-])";

	// After a phrase that names a rejection but that ordinary text can continue ("command not found handler"): the end of the line or punctuation.
	private const string CLAUSE_END = @"[ \t]*(?:[.:,;!(\['""]|->|$)";

	/// <summary>The expression that recognizes the rejection of a command that displays a configuration.</summary>
	internal const string PATTERN =
		@"^[ \t]*(?:"

		// "% Invalid input detected at '^' marker." (IOS, IOS-XE, IOS-XR, NX-OS, EOS), "% Incomplete command.", "% Ambiguous command: ...", "% Authorization failed.",
		// "% Authorization denied for command ..." (EOS), "% Command authorization failed".
		+ @"%[ \t]*(?:invalid[ \t]+(?:input|command)|(?:incomplete|ambiguous|unrecognized|unknown)[ \t]+command|(?:command[ \t]+)?authorization[ \t]+(?:failed|denied)|access[ \t]+denied|permission[ \t]+denied|unauthorized)" + WORD_END

		// The same texts without the percent sign: the bare "Command authorization failed." that IOS and ASA print when TACACS+ denies the command, and
		// devices that leave the sign out. Without the sign, "invalid input" and "invalid command" must be followed by what a device prints after them
		// ("detected at", "found", "at", "near", "name", a quote or an arrow, or the end of the sentence), because "invalid input filter" and "invalid command-line option" are ordinary text.
		+ @"|invalid[ \t]+(?:input|command)(?:[ \t]+(?:detected|found|at|near|name)" + WORD_END + "|" + CLAUSE_END + ")"
		+ @"|(?:incomplete|ambiguous)[ \t]+command" + WORD_END
		+ @"|(?:command[ \t]+)?authorization[ \t]+(?:failed|denied)" + WORD_END

		// "ERROR: % Invalid input detected ..." (ASA), "Error: Unrecognized command found at '^' position." (VRP), "error: permission denied".
		+ @"|error[ \t]*:"
		+ @"|(?:(?:unknown|unrecognized)[ \t]+(?:command|action|syntax)|invalid[ \t]+(?:action|syntax))" + WORD_END
		+ @"|command[ \t]+(?:parse[ \t]+error|fail(?:ed|ure)?)" + WORD_END
		+ @"|command[ \t]+not[ \t]+found" + CLAUSE_END
		+ @"|syntax[ \t]+error" + WORD_END
		+ @"|(?:permission|access)[ \t]+denied" + WORD_END
		+ @"|no[ \t]+such[ \t]+file[ \t]+or[ \t]+directory" + WORD_END

		// A shell replying to a command it cannot run: "bash: show: command not found", "cat: /x: Permission denied".
		+ @"|[^\r\n:]{1,120}:[^\r\n]{0,160}(?:command[ \t]+not[ \t]+found|permission[ \t]+denied|no[ \t]+such[ \t]+file[ \t]+or[ \t]+directory|operation[ \t]+not[ \t]+permitted|is[ \t]+a[ \t]+directory)[ \t.]*$"
		+ ")";
}
