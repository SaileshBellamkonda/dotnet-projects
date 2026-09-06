// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Engine;

namespace GoldBull.NetTiller.Core.Sessions;

/// <content>
/// Preparing the text of a read for the caller.
/// </content>
public sealed partial class DeviceSession
{
	/// <summary>Names the parts <see cref="CleanReply"/> takes out of a reply.</summary>
	/// <param name="RemoveEcho">Whether the echo of the command is taken out.</param>
	/// <param name="SentCommand">The command as it was written; <see langword="null"/> or blank when there is nothing to look for. It only matters when <paramref name="RemoveEcho"/> is set.</param>
	/// <param name="RemovePromptLine">Whether the prompt goes from the end of the reply.</param>
	private readonly record struct ReplyCleanup(bool RemoveEcho, string? SentCommand, bool RemovePromptLine);

	/// <summary>Takes the parts that a <see cref="ReplyCleanup"/> names out of the text a read collected; the echo at the start goes before the prompt line at the end.</summary>
	/// <param name="text">The collected text, which begins with the echo of the command when the echo was read.</param>
	/// <param name="cleanup">What to take out.</param>
	/// <returns>The text without those parts.</returns>
	private string CleanReply(string text, ReplyCleanup cleanup)
	{
		string body = cleanup.RemoveEcho ? RemoveEchoedCommand(text, cleanup.SentCommand) : text;

		return cleanup.RemovePromptLine ? TakeOffPrompt(body) : body;
	}

	// The echo is looked for at the start of the text only, so a line of the output that mentions the command stays.
	private string RemoveEchoedCommand(string text, string? commandString)
	{
		string command = commandString?.Trim() ?? string.Empty;
		if (command.Length == 0)
		{
			return text;
		}

		string echo = EchoPattern(command);
		string terminator = _context.Prompt.AnyTerminator;

		// A log message of the device can follow the echo on its line.
		string message = _driver.Platform.Prompt.LogMessagePattern is { } pattern ? $@"(?:[ \t]*(?:{pattern}))?" : string.Empty;

		// A prompt that was already waiting can stand in front of the echo. After it the line ends, or is redrawn: with a backspace or a carriage return, or by writing the command again behind a prompt.
		// The expressions come from the command, so they are built for this one call and not cached.
		Match line = PatternCache.Build(
			$@"\A[ \t\r\n\x08]*(?:[^\r\n]*?{terminator}[ \t]*)??{echo}(?:{message}[ \t\r]*(?:\n|\z)|[^\n]*(?:\x08|\r[^\n])[^\n]*(?:\n|\z)|[^\n]*?{terminator}[ \t]*{echo}[ \t\r]*(?:\n|\z))",
			RegexOptions.None).Match(text);
		if (!line.Success)
		{
			return text;
		}

		int start = line.Length;
		string basePrompt = _context.Prompt.KnownBase;
		if (basePrompt.Length > 0)
		{
			// A carriage return that ends no line reaches this point as a line feed, so a line that the device drew again follows as a line of its own: the prompt of this device and the command.
			Regex redrawn = PatternCache.Build($@"\A(?:[ \t\r]*\n)*\r*{_context.Prompt.PromptAtStart(basePrompt)}[ \t]*{echo}[ \t\r]*(?:\n|\z)", RegexOptions.None);

			// The index moves over the text and the rest is copied once: a device can draw the line many times over.
			for (Match again = redrawn.Match(text, start, text.Length - start); again.Success; again = redrawn.Match(text, start, text.Length - start))
			{
				start += again.Length;
			}
		}

		return text[start..];
	}
}
