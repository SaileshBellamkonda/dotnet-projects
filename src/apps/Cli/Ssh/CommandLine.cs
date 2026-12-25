// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Apps.Cli.Ssh;

/// <summary>A command with its positional arguments and options.</summary>
/// <remarks>
/// The parser never puts an argument into a message: a value that was not expected can be a secret.
/// </remarks>
internal sealed class CommandLine
{
	private const string VERBOSE = "--verbose";

	private static readonly Dictionary<string, Syntax> _commands = new(StringComparer.Ordinal)
	{
		["keygen"] = new(0, ["--out", "--type", "--bits"], ["--overwrite", "--unencrypted"], ["--out"]),
		["add-host"] = new(1, ["--fingerprint", "--known-hosts"], [], ["--fingerprint", "--known-hosts"]),
		["sftp get"] = new(3, ["--known-hosts", "--identity"], ["--recursive", "--overwrite"], ["--known-hosts"]),
		["sftp put"] = new(3, ["--known-hosts", "--identity"], ["--overwrite"], ["--known-hosts"]),
		["sftp ls"] = new(2, ["--known-hosts", "--identity"], [], ["--known-hosts"]),
		["serve"] = new(0, ["--config"], ["--accept-weak"], ["--config"]),
	};

	private readonly Dictionary<string, string> _options = new(StringComparer.Ordinal);
	private readonly List<string> _positionals = [];

	private CommandLine(string command) => Command = command;

	/// <summary>Gets the command, such as <c>keygen</c> or <c>sftp ls</c>.</summary>
	public string Command { get; }

	/// <summary>Gets the arguments that belong to no option.</summary>
	public IReadOnlyList<string> Positionals => _positionals;

	/// <summary>Reads a command line.</summary>
	/// <param name="arguments">The arguments.</param>
	/// <param name="commandLine">The command line, when the arguments are one.</param>
	/// <param name="problem">What is wrong, when they are not.</param>
	/// <returns><see langword="true"/> when the arguments name a command and are what it takes.</returns>
	public static bool TryParse(
		IReadOnlyList<string> arguments,
		[NotNullWhen(true)] out CommandLine? commandLine,
		[NotNullWhen(false)] out string? problem)
	{
		commandLine = null;
		int next = arguments.Count > 1 && arguments[0] == "sftp" ? 2 : 1;

		if (arguments.Count == 0)
		{
			problem = "A command is needed.";

			return false;
		}

		string command = next == 2 ? $"sftp {arguments[1]}" : arguments[0];

		if (!_commands.TryGetValue(command, out Syntax? syntax))
		{
			problem = "The command is not known.";

			return false;
		}

		CommandLine parsed = new(command);

		for (; next < arguments.Count; next++)
		{
			string argument = arguments[next];

			if (!argument.StartsWith("--", StringComparison.Ordinal))
			{
				parsed._positionals.Add(argument);
			}
			else if (argument == VERBOSE || syntax.Flags.Contains(argument))
			{
				parsed._options[argument] = string.Empty;
			}
			else if (!syntax.Values.Contains(argument))
			{
				problem = "An option is not one of the command.";

				return false;
			}
			else if (next + 1 >= arguments.Count || arguments[next + 1].Length == 0 || arguments[next + 1].StartsWith("--", StringComparison.Ordinal))
			{
				problem = $"The option {argument} needs a value.";

				return false;
			}
			else if (!parsed._options.TryAdd(argument, arguments[++next]))
			{
				problem = $"The option {argument} is given twice.";

				return false;
			}
		}

		if (parsed._positionals.Count != syntax.Positionals)
		{
			problem = "The command has the wrong number of arguments.";

			return false;
		}

		if (syntax.Required.FirstOrDefault(option => !parsed._options.ContainsKey(option)) is { } missing)
		{
			problem = $"The option {missing} is needed.";

			return false;
		}

		commandLine = parsed;
		problem = null;

		return true;
	}

	/// <summary>Tells whether a flag or an option is given.</summary>
	/// <param name="option">The option, with its dashes.</param>
	/// <returns><see langword="true"/> when it is.</returns>
	public bool Has(string option) => _options.ContainsKey(option);

	/// <summary>Gets the value of an option.</summary>
	/// <param name="option">The option, with its dashes.</param>
	/// <returns>The value, or <see langword="null"/> when the option is not given.</returns>
	public string? Value(string option) => _options.GetValueOrDefault(option);

	private sealed record Syntax(int Positionals, string[] Values, string[] Flags, string[] Required);
}
