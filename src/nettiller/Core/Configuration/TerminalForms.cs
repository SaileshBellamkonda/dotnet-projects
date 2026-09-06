// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Configuration;

/// <summary>
/// What a line of device text that holds terminal control characters can look like to a reader. A keyword that an escape sequence, a backspace or a carriage return splits is no keyword to a rule, so the redaction also reads these forms.
/// </summary>
/// <remarks>
/// Every member is a pure function of one line without its line feed. A carriage return at the very end of a line is part of the line break and is never counted as a control character.
/// </remarks>
internal static partial class TerminalForms
{
	private const char BACKSPACE = '\b';

	private const char DELETE = '\u007f';

	/// <summary>Determines whether a line holds a terminal control character.</summary>
	/// <param name="line">The line, without its line feed.</param>
	/// <returns><see langword="true"/> for a control character other than the tab and a carriage return at the end of the line.</returns>
	internal static bool HoldsControls(ReadOnlySpan<char> line)
	{
		ReadOnlySpan<char> content = line.TrimEnd('\r');
		foreach (char current in content)
		{
			if (char.IsControl(current) && current != '\t')
			{
				return true;
			}
		}

		return false;
	}

	/// <summary>Determines whether a line holds a character or a sequence that can move the cursor, or remove, overwrite or reorder text, after which no form of the line can be relied on. Only what a session hands to its caller while it redacts its output asks this.</summary>
	/// <param name="line">The line, without its line feed.</param>
	/// <returns><see langword="true"/> for a control character or sequence other than a tab, a carriage return, a graphic rendition (colours) and the private modes of the cursor keys, cursor blinking, cursor visibility and bracketed paste.</returns>
	/// <remarks>A carriage return is not judged here: what it hides is judged by the forms of the line.</remarks>
	internal static bool HoldsUnsafe(string line)
	{
		foreach (char current in SafeSequence().Replace(line, string.Empty))
		{
			if (char.IsControl(current) && current is not ('\t' or '\r'))
			{
				return true;
			}
		}

		return false;
	}

	/// <summary>Determines whether a piece of a line shows anything: a character other than the space and the tab once the sequences that cannot rewrite what is shown (those <see cref="HoldsUnsafe"/> allows) are taken out.</summary>
	/// <param name="piece">The piece, without line feeds and carriage returns.</param>
	/// <returns><see langword="true"/> when it shows something, or holds a control character or a sequence that is not one of those.</returns>
	internal static bool ShowsText(string piece) => SafeSequence().Replace(piece, string.Empty).AsSpan().ContainsAnyExcept(' ', '\t');

	/// <summary>Determines whether a line that was made from another still holds every escape sequence and control character of that one, in the same order. The tab and a carriage return at the end are not counted.</summary>
	/// <param name="given">The line.</param>
	/// <param name="made">The line that was made from it.</param>
	/// <returns><see langword="false"/> when one was taken away, split or added.</returns>
	internal static bool KeepsControls(string given, string made) => Controls(given).SequenceEqual(Controls(made), StringComparer.Ordinal);

	/// <summary>Gets the line with its escape sequences and control characters removed, the tab excepted.</summary>
	/// <param name="line">The line.</param>
	/// <returns>The form.</returns>
	internal static string Stripped(string line)
	{
		string plain = EscapeSequence().Replace(line, string.Empty);
		StringBuilder shown = new(plain.Length);
		foreach (char current in plain)
		{
			if (!char.IsControl(current) || current == '\t')
			{
				_ = shown.Append(current);
			}
		}

		return shown.ToString();
	}

	/// <summary>Gets the line as it reads when a backspace takes away the character in front of it.</summary>
	/// <param name="line">The line.</param>
	/// <returns>The form, without escape sequences and other control characters.</returns>
	internal static string Erased(string line)
	{
		string plain = EscapeSequence().Replace(line, string.Empty);
		StringBuilder shown = new(plain.Length);
		foreach (char current in plain)
		{
			if (current is BACKSPACE or DELETE)
			{
				if (shown.Length > 0)
				{
					shown.Length--;
				}
			}
			else if (!char.IsControl(current) || current == '\t')
			{
				_ = shown.Append(current);
			}
		}

		return shown.ToString();
	}

	/// <summary>Gets the line as a terminal shows it: a backspace moves the cursor back, a carriage return moves it to the start, and what follows is written over what was there.</summary>
	/// <param name="line">The line.</param>
	/// <returns>The form, without escape sequences and other control characters.</returns>
	internal static string Overstruck(string line)
	{
		string plain = EscapeSequence().Replace(line, string.Empty);
		StringBuilder shown = new(plain.Length);
		int cursor = 0;
		foreach (char current in plain.AsSpan().TrimEnd('\r'))
		{
			if (current == BACKSPACE)
			{
				cursor = Math.Max(0, cursor - 1);
			}
			else if (current == '\r')
			{
				cursor = 0;
			}
			else if (!char.IsControl(current) || current == '\t')
			{
				if (cursor < shown.Length)
				{
					shown[cursor] = current;
				}
				else
				{
					_ = shown.Append(current);
				}

				cursor++;
			}
		}

		return shown.ToString();
	}

	// An escape sequence of any of the common shapes (control sequence, operating system command, two characters), or a lone escape; and the one-character form of the control sequence start.
	[GeneratedRegex(@"\x1B(?:\[[0-?]*[ -/]*[@-~]|\][^\x07\x1B]*(?:\x07|\x1B\\)?|[ -/]*[0-~])?|\x9B[0-?]*[ -/]*[@-~]", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 500)]
	private static partial Regex EscapeSequence();

	// The sequences that cannot rewrite what is shown: graphic renditions, and the private modes 1 (cursor keys), 12 (cursor blinking), 25 (cursor visibility) and 2004 (bracketed paste), set or reset.
	[GeneratedRegex(@"\x1B\[(?:[0-9;:]*m|\?(?:1|12|25|2004)(?:;(?:1|12|25|2004))*[hl])", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 500)]
	private static partial Regex SafeSequence();

	// An escape sequence of the shapes above, or one control character other than the tab.
	[GeneratedRegex(@"\x1B(?:\[[0-?]*[ -/]*[@-~]|\][^\x07\x1B]*(?:\x07|\x1B\\)?|[ -/]*[0-~])|\x9B[0-?]*[ -/]*[@-~]|(?!\t)\p{Cc}", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 500)]
	private static partial Regex ControlContent();

	private static IEnumerable<string> Controls(string line) => ControlContent().Matches(line.TrimEnd('\r')).Select(static match => match.Value);
}
