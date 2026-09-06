// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Engine;

/// <summary>
/// The clean-up that device output goes through before a prompt is looked for in it: uniform line ends, no terminal control sequences, and the helpers for backspaces and for the unfinished last line.
/// </summary>
/// <remarks>
/// Every member is a pure function of its arguments. There is no state, nothing is cached, and any number of threads may call them at once.
/// </remarks>
internal static class TerminalText
{
	private const char ESC = '\u001b';

	private const char BACKSPACE = '\b';

	private const string BACKSPACE_TEXT = "\b";

	private const char LINE_FEED = '\n';

	private const string LIMIT_NOTE = "The limit applies to the length of the output after its insert-line control sequences are expanded.";

	/// <summary>Turns each line end of a text into one separator.</summary>
	/// <param name="text">The text.</param>
	/// <param name="outputNewLine">What a line end becomes.</param>
	/// <param name="sequences">The line ends of a platform, which replace the built-in ones, or <see langword="null"/>.</param>
	/// <returns>The text with its line ends replaced; <paramref name="text"/> itself when nothing changes.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="text"/> or <paramref name="outputNewLine"/> is <see langword="null"/>.</exception>
	/// <exception cref="RegexMatchTimeoutException"><paramref name="sequences"/> ran out of match time.</exception>
	/// <remarks>
	/// <para>
	/// The built-in line end is a line feed with every carriage return directly in front of it. Each carriage return that no line end takes becomes <paramref name="outputNewLine"/> too.
	/// </para>
	/// </remarks>
	internal static string ReplaceLineEnds(string text, string outputNewLine, Regex? sequences = null)
	{
		ArgumentNullException.ThrowIfNull(text);
		ArgumentNullException.ThrowIfNull(outputNewLine);

		return TerminalTextLineEnds.Replace(text, outputNewLine, sequences);
	}

	/// <summary>Removes the terminal control sequences from a text.</summary>
	/// <param name="text">The text.</param>
	/// <param name="enterSequence">The line break the engine writes where a control sequence has to leave one.</param>
	/// <param name="maxLength">The most characters the cleaned text may have.</param>
	/// <returns>The text without its control sequences; <paramref name="text"/> itself when it holds none.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="text"/> or <paramref name="enterSequence"/> is <see langword="null"/>.</exception>
	/// <exception cref="DeviceOutputLimitExceededException">The cleaned text would be longer than <paramref name="maxLength"/>.</exception>
	internal static string RemoveEscapeSequences(string text, string enterSequence, int maxLength = int.MaxValue)
	{
		ArgumentNullException.ThrowIfNull(text);
		ArgumentNullException.ThrowIfNull(enterSequence);

		if (!text.Contains(ESC, StringComparison.Ordinal))
		{
			return text;
		}

		TerminalTextEscapeScanner scanner = new(text);
		long length = 0;
		while (scanner.MoveNext())
		{
			length += scanner.Repeat > 0 ? (long)scanner.Repeat * enterSequence.Length : scanner.Length;
		}

		if (!scanner.Changed)
		{
			return text;
		}

		if (scanner.Expands)
		{
			OutputLimit.EnsureWithin(length, maxLength, LIMIT_NOTE);
		}

		return string.Create(checked((int)length), (text, enterSequence), static (destination, state) => Build(destination, state.text, state.enterSequence));
	}

	/// <summary>Removes every backspace from a text.</summary>
	/// <param name="text">The text.</param>
	/// <returns>The text without its backspaces; <paramref name="text"/> itself when it has none.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// Only the backspace character is removed. The character in front of it is not deleted, and the other control characters (bell, tab, delete) stay.
	/// </para>
	/// </remarks>
	internal static string RemoveBackspaces(string text)
	{
		ArgumentNullException.ThrowIfNull(text);

		return text.Replace(BACKSPACE_TEXT, string.Empty, StringComparison.Ordinal);
	}

	/// <summary>Determines whether a text holds a backspace.</summary>
	/// <param name="text">The text.</param>
	/// <returns><see langword="true"/> when <paramref name="text"/> holds at least one backspace.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
	internal static bool ContainsBackspace(string text)
	{
		ArgumentNullException.ThrowIfNull(text);

		return text.Contains(BACKSPACE, StringComparison.Ordinal);
	}

	/// <summary>Gets the unfinished last line of a text.</summary>
	/// <param name="text">The text.</param>
	/// <returns>The text after the last line feed; the whole text when it has no line feed, and an empty string when it ends in one.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// Only a line feed ends a line here. A carriage return does not, because the text is expected to have its line ends normalized already.
	/// </para>
	/// </remarks>
	internal static string LastLine(string text)
	{
		ArgumentNullException.ThrowIfNull(text);

		int index = text.LastIndexOf(LINE_FEED);
		return index < 0 ? text : text[(index + 1)..];
	}

	private static void Build(Span<char> destination, string text, string enterSequence)
	{
		TerminalTextEscapeScanner scanner = new(text);
		int position = 0;
		while (scanner.MoveNext())
		{
			if (scanner.Repeat > 0)
			{
				for (int line = 0; line < scanner.Repeat; line++)
				{
					enterSequence.CopyTo(destination[position..]);
					position += enterSequence.Length;
				}

				continue;
			}

			text.AsSpan(scanner.Start, scanner.Length).CopyTo(destination[position..]);
			position += scanner.Length;
		}
	}
}
