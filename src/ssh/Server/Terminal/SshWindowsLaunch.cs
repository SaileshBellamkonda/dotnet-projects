// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.Ssh.Server.Terminal;

/// <summary>The texts a Windows program is started with: its command line and its environment block.</summary>
/// <remarks>
/// <para>
/// Windows hands a program one line of text, which the program takes apart itself. The command processor does so by its
/// own rules: with <c>/s</c> it removes the first and the last quote and keeps everything between them. Other programs
/// follow the rules of the C runtime, where backslashes before a quote are doubled.
/// </para>
/// <para>This type calls nothing of the system, so that it is tested everywhere.</para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
internal static class SshWindowsLaunch
{
	// The limit of CreateProcessW, without the zero that ends the line.
	private const int LONGEST_COMMAND_LINE = 32766;

	/// <summary>Builds the line that starts the shell, to run a command or to read commands.</summary>
	/// <param name="shell">The path of the shell.</param>
	/// <param name="command">The command as the client sent it, or <see langword="null"/> for an interactive shell.</param>
	/// <returns>The command line.</returns>
	public static string CommandLine(string shell, string? command)
	{
		// The system runs a batch file through the command processor, which would read the arguments by other rules.
		if (shell.Contains('"', StringComparison.Ordinal) || shell.Contains('\0', StringComparison.Ordinal)
			|| shell.EndsWith(".bat", StringComparison.OrdinalIgnoreCase) || shell.EndsWith(".cmd", StringComparison.OrdinalIgnoreCase))
		{
			throw new IOException("The shell must be a program, not a batch file, and its path holds no quote.");
		}

		string name = shell[(shell.LastIndexOfAny(['\\', '/']) + 1)..];
		bool processor = name.Equals("cmd.exe", StringComparison.OrdinalIgnoreCase) || name.Equals("cmd", StringComparison.OrdinalIgnoreCase);
		string line;

		if (command is null)
		{
			// No AutoRun commands of the registry.
			line = processor ? $"\"{shell}\" /d" : Quote(shell);
		}
		else
		{
			// A zero ends the line and the command processor stops at a line break: what would be cut off is refused.
			if (command.Contains('\0', StringComparison.Ordinal) || (processor && command.AsSpan().ContainsAny('\r', '\n')))
			{
				throw new ArgumentException("The command holds a character that would cut it short.", nameof(command));
			}

			line = processor ? $"\"{shell}\" /d /s /c \"{command}\"" : $"{Quote(shell)} -c {Quote(command)}";
		}

		return line.Length <= LONGEST_COMMAND_LINE ? line : throw new ArgumentException("The command is too long.", nameof(command));
	}

	/// <summary>Builds a Unicode environment block: each variable and a zero, in the order of the names, then a zero.</summary>
	/// <param name="variables">Name and value; of two names that differ only in case, the later wins.</param>
	/// <returns>The block.</returns>
	public static string EnvironmentBlock(IEnumerable<KeyValuePair<string, string>> variables)
	{
		SortedDictionary<string, string> sorted = new(StringComparer.OrdinalIgnoreCase);

		foreach ((string name, string value) in variables)
		{
			// A name with '=' would set another variable, and a zero would cut the block short.
			if (name.Length > 0 && !name.AsSpan().ContainsAny('=', '\0') && !value.Contains('\0', StringComparison.Ordinal))
			{
				sorted[name] = value;
			}
		}

		StringBuilder block = new();

		foreach ((string name, string value) in sorted)
		{
			block.Append(name).Append('=').Append(value).Append('\0');
		}

		// An empty block still ends with two zeros.
		return (block.Length == 0 ? block.Append('\0') : block).Append('\0').ToString();
	}

	// One argument as the C runtime reads it back.
	private static string Quote(string argument)
	{
		StringBuilder quoted = new("\"");
		int backslashes = 0;

		foreach (char character in argument)
		{
			if (character == '\\')
			{
				backslashes++;

				continue;
			}

			// Before a quote every backslash is doubled, and one more escapes the quote.
			quoted.Append('\\', character == '"' ? (2 * backslashes) + 1 : backslashes).Append(character);
			backslashes = 0;
		}

		// Those at the end stand before the closing quote.
		return quoted.Append('\\', 2 * backslashes).Append('"').ToString();
	}
}
