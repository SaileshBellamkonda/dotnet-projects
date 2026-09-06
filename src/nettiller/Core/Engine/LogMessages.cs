// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Engine;

/// <summary>
/// The expressions of a read that has to look past the log messages a device prints into the exchange (<see cref="PromptSpec.LogMessagePattern"/>): after the prompt it drew, and inside the echo of a line.
/// </summary>
/// <remarks>
/// <para>
/// Nothing is taken out of what the device printed for these reads: a command that lists the log of the device has messages of the same form as its output.
/// </para>
/// </remarks>
internal static class LogMessages
{
	// What a redraw of the echo line can put between two characters of a line: the line break where a long line wraps (with the blank some terminals write first), or backspaces.
	private const string ECHO_BREAKS = @"(?:[ ]?[\r\n]|\x08)*";

	/// <summary>Gets the expression that stands where a prompt pattern ends the text.</summary>
	/// <param name="message">The expression for one message, or <see langword="null"/> for a platform that names none.</param>
	/// <returns><c>\z</c> without a message; otherwise a lookahead that also lets whole messages follow, which are no part of the match.</returns>
	internal static string EndOfText(string? message) =>
		message is null ? @"\z" : $@"(?=(?:(?:[\r\n]*(?:{message})(?=[\r\n]|\z))+[\r\n]*)?\z)";

	/// <summary>Gets the expression for the echo of a line as the device may draw it.</summary>
	/// <param name="line">The line without white space around it; not empty.</param>
	/// <param name="message">The expression for one message, or <see langword="null"/> for a platform that names none.</param>
	/// <returns>The expression. The boundary at its end keeps a longer word that starts like the end of the line from counting.</returns>
	internal static string Echo(string line, string? message)
	{
		string breaks = message is null ? ECHO_BREAKS : $@"(?:[ ]?[\r\n]|\x08|(?:{message})(?=[\r\n]))*";
		string text = string.Join(breaks, line.Select(static character => Regex.Escape(character.ToString())));
		if (!char.IsLetterOrDigit(line[^1]))
		{
			return text;
		}

		// A message that starts with a letter can follow the last character without a blank.
		return message is null ? text + @"\b" : $@"{text}(?:\b|(?={message}))";
	}
}
