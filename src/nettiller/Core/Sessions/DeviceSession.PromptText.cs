// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Engine;

namespace GoldBull.NetTiller.Core.Sessions;

/// <content>
/// Taking the prompt off the end of an output.
/// </content>
public sealed partial class DeviceSession
{
	/// <summary>Takes the prompt off the end of a text.</summary>
	/// <param name="text">The output of a command, with its line ends normalized.</param>
	/// <returns>The text without its prompt.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
	/// <exception cref="DeviceReadException">A pattern of the platform ran out of match time on the text; the inner exception is the <see cref="RegexMatchTimeoutException"/>. It is not retriable, because the same text would run out of time again, and nothing was sent.</exception>
	public string StripPrompt(string text)
	{
		ArgumentNullException.ThrowIfNull(text);

		try
		{
			return TakeOffPrompt(text);
		}
		catch (RegexMatchTimeoutException timeout)
		{
			throw new DeviceReadException("Regular expression evaluation timed out.", timeout) { IsRetriable = false, DeviceStateImpact = DeviceStateImpact.None };
		}
	}

	// Only a line feed ends a line here; a carriage return stays with the line it is in.
	private string TakeOffPrompt(string text)
	{
		PromptState prompt = _context.Prompt;
		if (prompt.Base.Length == 0 && text.EndsWith('\n'))
		{
			return text[..^1];
		}

		// A platform that learns no base prompt still has the prompt the last read ended at.
		if (prompt.KnownBase.Length == 0)
		{
			return text;
		}

		PromptSpec rules = _driver.Platform.Prompt;
		int lastStart = LineStart(text, text.Length);
		string last = text[lastStart..];
		int length;
		if (prompt.IsPromptLine(last))
		{
			int block = prompt.MultiLineStart(text);
			length = BeforeLine(block >= 0 ? block : lastStart);
			if (rules.BlankLineBeforePrompt)
			{
				length = WithoutBlankLine(text, length);
			}

			// A block holds its own context line.
			if (block < 0)
			{
				length = WithoutContextLine(text, length);
			}
		}
		else
		{
			length = WithoutContextLine(text, text.Length);

			// Behind the prompt of another device nothing is taken off, the lines inside the output included.
			if (length == text.Length && _context.Prompt.PromptStart()?.IsMatch(last) != true && _context.Patterns.Get(_context.PromptPattern, rules.PatternOptions).IsMatch(last))
			{
				return text;
			}
		}

		string kept = text[..length];
		return rules.StripsEveryPromptLine ? WithoutPromptLines(kept) : kept;
	}

	// Where the last line of the first characters of a text starts.
	private static int LineStart(string text, int length) => text.AsSpan(0, length).LastIndexOf('\n') + 1;

	// The length of what stays when the text goes from the start of a line on: the line feed in front of it goes too.
	private static int BeforeLine(int lineStart) => Math.Max(0, lineStart - 1);

	private static int WithoutBlankLine(string text, int length)
	{
		int start = LineStart(text, length);
		return length > 0 && text.AsSpan(start, length - start).IsWhiteSpace() ? BeforeLine(start) : length;
	}

	private int WithoutContextLine(string text, int length)
	{
		PromptSpec rules = _driver.Platform.Prompt;
		if (length == 0 || rules.ContextLinePattern is not { } pattern)
		{
			return length;
		}

		int start = LineStart(text, length);
		return _context.Patterns.Get(pattern, rules.ContextLinePatternOptions).IsMatch(text[start..length]) ? BeforeLine(start) : length;
	}

	// For a platform that repeats its prompt line in an output (PromptSpec.StripsEveryPromptLine): the lines that begin with the whole prompt go, and a line that only mentions it stays.
	private string WithoutPromptLines(string text)
	{
		if (_context.Prompt.PromptStart() is not { } promptStart)
		{
			return text;
		}

		string[] lines = text.Split('\n');
		string[] data = [.. lines.Where(line => !promptStart.IsMatch(line))];
		return data.Length == lines.Length ? text : string.Join('\n', data);
	}
}
