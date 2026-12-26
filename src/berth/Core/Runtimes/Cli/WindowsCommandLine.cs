#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace GoldBull.Berth.Runtimes.Cli;

/// <summary>
/// Builds the command line of a Windows process from a list of arguments, so that the program reads the same list back.
/// No shell reads the line.
/// </summary>
internal static class WindowsCommandLine
{
	/// <summary>
	/// Builds a command line.
	/// </summary>
	/// <param name="fileName">The executable, as a path or a name that is searched for.</param>
	/// <param name="arguments">The arguments, one element each.</param>
	/// <returns>The command line, quoted by the rules of <c>CommandLineToArgvW</c> and the Microsoft C runtime.</returns>
	/// <exception cref="ArgumentException">Thrown when the name is empty or holds a quote, or a value holds a null character.</exception>
	public static string Build(string fileName, IReadOnlyList<string> arguments)
	{
		ArgumentException.ThrowIfNullOrEmpty(fileName);
		ArgumentNullException.ThrowIfNull(arguments);

		// The program name is read up to the next quote, without escapes, and a path cannot hold one.
		if (fileName.AsSpan().ContainsAny('"', '\0'))
		{
			throw new ArgumentException("The name of an executable holds no quote and no null character.", nameof(fileName));
		}

		StringBuilder line = new();
		_ = line.Append('"').Append(fileName).Append('"');

		foreach (string argument in arguments)
		{
			// A null character would end the command line early and drop what follows it.
			if (argument.Contains('\0', StringComparison.Ordinal))
			{
				throw new ArgumentException("An argument holds no null character.", nameof(arguments));
			}

			Append(line.Append(' '), argument);
		}

		return line.ToString();
	}

	// Backslashes are literal, except before a quote, where each is doubled and the quote gets one more.
	private static void Append(StringBuilder line, string argument)
	{
		if (argument.Length > 0 && !argument.Any(static character => char.IsWhiteSpace(character) || character == '"'))
		{
			_ = line.Append(argument);
			return;
		}

		_ = line.Append('"');
		int backslashes = 0;

		foreach (char character in argument)
		{
			if (character == '\\')
			{
				backslashes++;
				continue;
			}

			_ = character == '"'
				? line.Append('\\', (2 * backslashes) + 1)
				: line.Append('\\', backslashes);
			_ = line.Append(character);
			backslashes = 0;
		}

		// The closing quote follows, so the backslashes at the end are doubled.
		_ = line.Append('\\', 2 * backslashes).Append('"');
	}
}
