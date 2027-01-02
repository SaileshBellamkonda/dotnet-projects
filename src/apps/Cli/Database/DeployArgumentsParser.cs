// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.Database;

/// <summary>
/// Reads the command line of the tool.
/// </summary>
/// <remarks>
/// <para>
/// The first argument is the command. The options may stand anywhere after it; <c>--schema</c> may be repeated and the others
/// are given at most once. An option takes the next argument as its value, unless that argument is missing or starts with
/// <c>--</c>. <c>--help</c> or <c>-h</c> anywhere asks for the help.
/// </para>
/// <para>
/// A connection string can end up in any argument, through a missing quote or a wrong option, so an error never repeats an
/// argument as given.
/// </para>
/// </remarks>
internal static class DeployArgumentsParser
{
	/// <summary>
	/// The one line form of the command line.
	/// </summary>
	internal const string SYNOPSIS = "goldbull-db (status|plan|apply) [--schema <name>]... [--path <folder>] [--connection <string>] [--replay] | goldbull-db index-logs [--connection <string>] [--dry-run] | goldbull-db verify-logs --public-key <file>... [--published <file>] [--connection <string>]";

	private const string SCHEMA_OPTION = "--schema";
	private const string PATH_OPTION = "--path";
	private const string CONNECTION_OPTION = "--connection";
	private const string REPLAY_OPTION = "--replay";
	private const string DRY_RUN_OPTION = "--dry-run";
	private const string PUBLIC_KEY_OPTION = "--public-key";
	private const string PUBLISHED_OPTION = "--published";
	private const string OPTION_MARK = "--";

	/// <summary>
	/// Reads a command line.
	/// </summary>
	/// <param name="args">The arguments of the process.</param>
	/// <param name="arguments">The arguments when the command line is valid; otherwise <see langword="null"/>.</param>
	/// <param name="error">A one line reason when the command line is not valid; otherwise <see langword="null"/>.</param>
	/// <returns><see langword="true"/> when the command line is valid.</returns>
	internal static bool TryParse(
		IReadOnlyList<string> args,
		[NotNullWhen(true)] out DeployArguments? arguments,
		[NotNullWhen(false)] out string? error)
	{
		arguments = null;
		if (args.Contains("--help") || args.Contains("-h"))
		{
			arguments = new DeployArguments { Command = DeployCommand.Help };
			error = null;
			return true;
		}

		if (args.Count == 0)
		{
			error = "missing command; usage: " + SYNOPSIS;
			return false;
		}

		DeployCommand? command = args[0] switch
		{
			"status" => DeployCommand.Status,
			"plan" => DeployCommand.Plan,
			"apply" => DeployCommand.Apply,
			"index-logs" => DeployCommand.IndexLogs,
			"verify-logs" => DeployCommand.VerifyLogs,
			_ => null,
		};
		if (command is null)
		{
			error = "unknown command; usage: " + SYNOPSIS;
			return false;
		}

		bool replay = false;
		bool dryRun = false;
		List<string> schemas = [];
		List<string> publicKeys = [];
		Dictionary<string, string> values = new(StringComparer.Ordinal);
		for (int i = 1; i < args.Count; i++)
		{
			string argument = args[i];
			if (command == DeployCommand.IndexLogs && argument is SCHEMA_OPTION or PATH_OPTION or REPLAY_OPTION)
			{
				error = "option '" + argument + "' does not belong to index-logs";
				return false;
			}

			if (command == DeployCommand.VerifyLogs && argument is SCHEMA_OPTION or PATH_OPTION or REPLAY_OPTION)
			{
				error = "option '" + argument + "' does not belong to verify-logs";
				return false;
			}

			if (argument is PUBLIC_KEY_OPTION or PUBLISHED_OPTION && command != DeployCommand.VerifyLogs)
			{
				error = "option '" + argument + "' belongs to verify-logs";
				return false;
			}

			if (argument is SCHEMA_OPTION or PATH_OPTION or CONNECTION_OPTION or PUBLIC_KEY_OPTION or PUBLISHED_OPTION)
			{
				if ((i + 1) >= args.Count || args[i + 1].StartsWith(OPTION_MARK, StringComparison.Ordinal))
				{
					error = "option '" + argument + "' needs a value";
					return false;
				}

				string value = args[++i];
				if (argument == SCHEMA_OPTION)
				{
					schemas.Add(value);
				}
				else if (argument == PUBLIC_KEY_OPTION)
				{
					publicKeys.Add(value);
				}
				else if (!values.TryAdd(argument, value))
				{
					error = "option '" + argument + "' is given more than once";
					return false;
				}
			}
			else if (argument == REPLAY_OPTION)
			{
				if (command == DeployCommand.Status)
				{
					error = "option '" + REPLAY_OPTION + "' belongs to plan and apply";
					return false;
				}

				replay = true;
			}
			else if (argument == DRY_RUN_OPTION)
			{
				if (command != DeployCommand.IndexLogs)
				{
					error = "option '" + DRY_RUN_OPTION + "' belongs to index-logs";
					return false;
				}

				dryRun = true;
			}
			else if (argument.StartsWith('-'))
			{
				// Only the name of the option, without a value that is joined to it.
				string name = string.Concat(argument.TakeWhile(static c => c == '-' || char.IsAsciiLetter(c)));
				error = "unknown option '" + name + "'; usage: " + SYNOPSIS;
				return false;
			}
			else
			{
				error = "surplus argument; usage: " + SYNOPSIS;
				return false;
			}
		}

		if (command == DeployCommand.VerifyLogs && publicKeys.Count == 0)
		{
			error = "verify-logs needs " + PUBLIC_KEY_OPTION + " <file>";
			return false;
		}

		arguments = new DeployArguments
		{
			Command = command.Value,
			PublicKeys = publicKeys,
			Published = values.GetValueOrDefault(PUBLISHED_OPTION),
			Schemas = schemas,
			Replay = replay,
			DryRun = dryRun,
			ScriptFolder = values.GetValueOrDefault(PATH_OPTION),
			ConnectionString = values.GetValueOrDefault(CONNECTION_OPTION),
		};
		error = null;
		return true;
	}
}
