// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance;

/// <summary>A banner that starts on a line.</summary>
/// <param name="Command">The part of the first line that is configuration: the command up to where the text begins.</param>
/// <param name="End">The index of the last line of the banner; that of the first line when the banner is on one line.</param>
internal readonly record struct ConfigBanner(string Command, int End);

/// <summary>
/// Finds the banners of a configuration, and the bodies of the named macros of IOS, so that their text is not read as configuration.
/// </summary>
/// <remarks>
/// <para>
/// A wrong end of a banner would take configuration for its text, and a check would then pass because it did not see it. So the text is refused when the end is
/// not certain: no closing line; a closing delimiter with something after it; another banner or a command that starts where the end would be; a delimiter that is
/// masked, missing, or a letter or digit. A device does not print these, but a mask can take a closing delimiter with the value before it.
/// </para>
/// </remarks>
internal static class ConfigBanners
{
	private const string NAMED_MACRO = "macro name ";

	private const string CARET_C = "^C";

	// The control character that a device prints as ^C.
	private const string CONTROL_C = "\u0003";

	// The commands of the Cisco families that take a text between delimiters. "banner" is followed by the name of the banner.
	private static readonly string[] _delimitedCommands = ["banner ", "aaa authentication banner ", "aaa authentication fail-message ", "vacant-message ", "refuse-message "];

	// The quoted values of the other platforms that hold a banner, in the set form and in the brace form.
	private static readonly string[] _quotedInside = [" login banner ", " login-banner ", " login message ", " login announcement ", " motd-and-banner "];

	private static readonly string[] _quotedAtStart = ["set buffer ", "pre-login ", "post-login ", "message ", "announcement "];

	/// <summary>Finds the banner that starts on a line.</summary>
	/// <param name="lines">The lines of the configuration.</param>
	/// <param name="index">The line to look at.</param>
	/// <param name="style">How the platform writes banners.</param>
	/// <returns>The banner, or <see langword="null"/> when none starts on the line.</returns>
	/// <exception cref="InvalidDataException">A banner starts on the line and its end is not certain. The message names the line by its number.</exception>
	internal static ConfigBanner? Find(string[] lines, int index, ConfigBannerStyle style)
	{
		string line = lines[index].Trim();
		return style switch
		{
			ConfigBannerStyle.Delimited => FindDelimited(lines, index, line),
			ConfigBannerStyle.Header => FindHeader(lines, index, line),
			ConfigBannerStyle.EndWord => FindEndWord(lines, index, line),
			ConfigBannerStyle.Quoted => FindQuoted(lines, index, line),
			_ => null,
		};
	}

	/// <summary>Tests whether a line holds a quote of a kind that it does not close.</summary>
	/// <param name="line">The line.</param>
	/// <param name="quote">The quote character.</param>
	/// <returns><see langword="true"/> when the line holds an odd number of quotes that no backslash escapes.</returns>
	internal static bool LeavesAQuoteOpen(string line, char quote)
	{
		bool open = false;
		for (int index = 0; index < line.Length; index++)
		{
			if (line[index] == '\\')
			{
				index++;
			}
			else if (line[index] == quote)
			{
				open = !open;
			}
		}

		return open;
	}

	private static InvalidDataException Refused(int index) =>
		new(string.Create(CultureInfo.InvariantCulture, $"Line {index + 1} of the configuration opens a banner or a macro whose end cannot be told."));

	private static ConfigBanner? FindDelimited(string[] lines, int index, string line)
	{
		if (line.StartsWith(NAMED_MACRO, StringComparison.Ordinal))
		{
			return Macro(lines, index, line);
		}

		foreach (string command in _delimitedCommands)
		{
			if (!line.StartsWith(command, StringComparison.Ordinal))
			{
				continue;
			}

			int start = command.Length;
			if (command == "banner ")
			{
				int space = line.IndexOf(' ', start);
				string name = space < 0 ? line[start..] : line[start..space];
				if (name == "file")
				{
					// Names a file, not a text.
					return null;
				}

				if (name.Length > 1 && name.All(static character => char.IsAsciiLetter(character) || character == '-'))
				{
					start += name.Length;
				}
			}

			return Delimited(lines, index, line, start);
		}

		return FindCaret(lines, index, line);
	}

	// The commands of a named IOS macro, which are run only when the macro is applied, up to a line that is "@".
	private static ConfigBanner Macro(string[] lines, int index, string line)
	{
		for (int end = index + 1; end < lines.Length; end++)
		{
			string body = lines[end].Trim();
			if (body == "@")
			{
				return new ConfigBanner(line, end);
			}

			if (body.StartsWith(NAMED_MACRO, StringComparison.Ordinal))
			{
				break;
			}
		}

		throw Refused(index);
	}

	private static ConfigBanner? FindHeader(string[] lines, int index, string line)
	{
		const string INFORMATION = " information ";

		int information = line.StartsWith("header ", StringComparison.Ordinal) ? line.IndexOf(INFORMATION, StringComparison.Ordinal) : -1;
		return information < 0 ? FindCaret(lines, index, line) : Delimited(lines, index, line, information + INFORMATION.Length);
	}

	// Any other text that a device prints between two ^C, such as the title of a menu: an odd number of them on a line leaves one open.
	private static ConfigBanner? FindCaret(string[] lines, int index, string line)
	{
		foreach (string delimiter in (ReadOnlySpan<string>)[CARET_C, CONTROL_C])
		{
			if (line.Split(delimiter).Length % 2 == 0)
			{
				return Delimited(lines, index, line, line.IndexOf(delimiter, StringComparison.Ordinal));
			}
		}

		return null;
	}

	// The delimiter stands at the given place of the line, after white space.
	private static ConfigBanner Delimited(string[] lines, int index, string line, int start)
	{
		while (start < line.Length && char.IsWhiteSpace(line[start]))
		{
			start++;
		}

		string rest = line[start..];
		string delimiter = rest switch
		{
			"" => throw Refused(index),
			_ when rest.StartsWith(ConfigRedactor.MASK, StringComparison.Ordinal) => throw Refused(index),
			['^', char letter, ..] when char.IsAsciiLetter(letter) => rest[..2],
			[char first, ..] when char.IsLetterOrDigit(first) => throw Refused(index),
			_ => rest[..1],
		};

		string command = line[..(start + delimiter.Length)];
		int closing = rest.IndexOf(delimiter, delimiter.Length, StringComparison.Ordinal);
		if (closing >= 0)
		{
			return closing + delimiter.Length == rest.Length ? new ConfigBanner(command, index) : throw Refused(index);
		}

		for (int end = index + 1; end < lines.Length; end++)
		{
			string body = lines[end].Trim();
			if (Array.Exists(_delimitedCommands, other => body.StartsWith(other, StringComparison.Ordinal)))
			{
				break;
			}

			int found = body.IndexOf(delimiter, StringComparison.Ordinal);
			if (found >= 0)
			{
				return found + delimiter.Length == body.Length ? new ConfigBanner(command, end) : throw Refused(index);
			}
		}

		throw Refused(index);
	}

	private static ConfigBanner? FindEndWord(string[] lines, int index, string line)
	{
		if (!line.StartsWith("banner ", StringComparison.Ordinal))
		{
			return null;
		}

		for (int end = index + 1; end < lines.Length; end++)
		{
			string body = lines[end].Trim();
			if (body == "EOF")
			{
				return new ConfigBanner(line, end);
			}

			if (body.StartsWith("banner ", StringComparison.Ordinal))
			{
				break;
			}
		}

		throw Refused(index);
	}

	private static ConfigBanner? FindQuoted(string[] lines, int index, string line)
	{
		bool holdsBanner = Array.Exists(_quotedAtStart, start => line.StartsWith(start, StringComparison.Ordinal))
			|| (line.StartsWith("set ", StringComparison.Ordinal) && Array.Exists(_quotedInside, inside => line.Contains(inside, StringComparison.Ordinal)));
		int opening = holdsBanner ? line.AsSpan().IndexOfAny('"', '\'') : -1;
		if (opening < 0)
		{
			return null;
		}

		char quote = line[opening];
		string command = line[..(opening + 1)];
		if (!LeavesAQuoteOpen(line, quote))
		{
			return new ConfigBanner(command, index);
		}

		for (int end = index + 1; end < lines.Length; end++)
		{
			if (!LeavesAQuoteOpen(lines[end], quote))
			{
				continue;
			}

			string closing = lines[end].Trim().TrimEnd(';');
			return closing.EndsWith(quote) && !closing.StartsWith("set ", StringComparison.Ordinal) && !Array.Exists(_quotedAtStart, start => closing.StartsWith(start, StringComparison.Ordinal))
				? new ConfigBanner(command, end)
				: throw Refused(index);
		}

		throw Refused(index);
	}
}
