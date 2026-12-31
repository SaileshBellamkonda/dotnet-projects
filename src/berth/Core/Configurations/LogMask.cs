// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Berth.Configurations;

/// <summary>
/// Patterns that hide secrets where a command that runs in a container is logged.
/// </summary>
/// <remarks>
/// A pattern is matched against the command line: the arguments of the command joined by spaces, where an argument that
/// holds white space or a double quote is put between double quotes, with <c>\</c> before each quote and backslash in it.
/// Every match is logged as <c>***</c>. The command itself is run unchanged.
/// </remarks>
[PublicAPI]
public static class LogMask
{
	private const string HIDDEN = "***";

	private static readonly TimeSpan _matchTimeout = TimeSpan.FromSeconds(1);

	/// <summary>Creates a pattern that hides the value of an option, as in <c>-P value</c> or <c>--password=value</c>.</summary>
	/// <param name="options">The names of the options, such as <c>-P</c> and <c>--password</c>.</param>
	/// <returns>A pattern that matches the values of those options.</returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="options" /> is empty.</exception>
	public static Regex ValueOf(params string[] options)
	{
		ArgumentNullException.ThrowIfNull(options);
		ArgumentOutOfRangeException.ThrowIfZero(options.Length);

		string names = string.Join('|', options.Select(Regex.Escape));

		// An option can also stand inside a quoted argument, such as the script of a shell.
		return new Regex($"""(?<=(?:^|[ "'])(?:{names})(?: |=))(?:"(?:[^"\\]|\\.)*"|[^\s"]+)""", RegexOptions.CultureInvariant, _matchTimeout);
	}

	internal static string Apply(IEnumerable<string> command, IEnumerable<Regex> masks)
	{
		string commandLine = string.Join(' ', command.Select(Quote));

		try
		{
			return masks.Aggregate(commandLine, static (line, mask) => mask.Replace(line, HIDDEN));
		}
		catch (RegexMatchTimeoutException)
		{
			// Nothing of a line that could not be searched is safe to show.
			return HIDDEN;
		}
	}

	private static string Quote(string argument)
	{
		if (!argument.Any(static character => char.IsWhiteSpace(character) || character == '"'))
		{
			return argument;
		}

		StringBuilder quoted = new("\"");
		foreach (char character in argument)
		{
			if (character is '"' or '\\')
			{
				_ = quoted.Append('\\');
			}

			_ = quoted.Append(character);
		}

		return quoted.Append('"').ToString();
	}
}
