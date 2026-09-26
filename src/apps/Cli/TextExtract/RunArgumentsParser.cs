// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Apps.Cli.TextExtract;

/// <summary>
/// Reads the command lines of the <c>run</c> and <c>schema</c> commands.
/// </summary>
/// <remarks>
/// <para>
/// Both commands name a template either with a positional path or with the three options <c>--catalog</c>, <c>--platform</c> and
/// <c>--command</c>. <c>run</c> then takes one input, a path or <c>-</c>, and the options <c>--format json|csv</c> (json when it is
/// not given), <c>--stats</c>, <c>--trace</c> and <c>--strict-types</c>; <c>schema</c> takes nothing else. The options may stand
/// anywhere after the command, each at most once. An option with a value takes the next argument, unless that argument is missing
/// or starts with <c>--</c>. An argument that starts with <c>-</c> and is not an option of the command is an unknown option; a lone
/// <c>-</c> is an ordinary argument.
/// </para>
/// </remarks>
internal static class RunArgumentsParser
{
	/// <summary>
	/// The name of the command that runs templates.
	/// </summary>
	internal const string COMMAND = "run";

	/// <summary>
	/// The name of the command that prints the schema of a record.
	/// </summary>
	internal const string SCHEMA_COMMAND = "schema";

	/// <summary>
	/// The synopsis of <c>run</c>, shown with a usage error of the command line.
	/// </summary>
	internal const string SYNOPSIS = "run (<template> | --catalog <dir> --platform <platform> --command <command>) <input|-> [--format json|csv] [--stats] [--trace (holds input text)] [--strict-types]";

	/// <summary>
	/// The synopsis of <c>schema</c>, shown with a usage error of the command line.
	/// </summary>
	internal const string SCHEMA_SYNOPSIS = "schema (<template> | --catalog <dir> --platform <platform> --command <command>)";

	private const string FORMAT_OPTION = "--format";
	private const string CATALOG_OPTION = "--catalog";
	private const string PLATFORM_OPTION = "--platform";
	private const string COMMAND_OPTION = "--command";
	private const string STATS_OPTION = "--stats";
	private const string TRACE_OPTION = "--trace";
	private const string STRICT_TYPES_OPTION = "--strict-types";
	private const string OPTION_MARK = "--";
	private const string JSON_FORMAT = "json";
	private const string CSV_FORMAT = "csv";

	/// <summary>
	/// Reads the command line of <c>run</c> or <c>schema</c>.
	/// </summary>
	/// <param name="args">The arguments of the process, the command first; the caller has already checked that the command is <see cref="COMMAND"/> or <see cref="SCHEMA_COMMAND"/>.</param>
	/// <param name="arguments">The arguments of the command when the command line is valid; otherwise <see langword="null"/>.</param>
	/// <param name="error">A one-line reason when the command line is not valid; otherwise <see langword="null"/>.</param>
	/// <returns><see langword="true"/> when the command line is valid.</returns>
	/// <remarks>Nothing is checked against the file system here.</remarks>
	internal static bool TryParse(
		IReadOnlyList<string> args,
		[NotNullWhen(true)] out RunArguments? arguments,
		[NotNullWhen(false)] out string? error)
	{
		ArgumentNullException.ThrowIfNull(args);

		arguments = null;
		bool isRun = string.Equals(args[0], COMMAND, StringComparison.Ordinal);
		string synopsis = isRun ? SYNOPSIS : SCHEMA_SYNOPSIS;

		Dictionary<string, string> values = new(StringComparer.Ordinal);
		HashSet<string> flags = new(StringComparer.Ordinal);
		List<string> positionals = [];
		for (int i = 1; i < args.Count; i++)
		{
			string argument = args[i];
			if (argument is CATALOG_OPTION or PLATFORM_OPTION or COMMAND_OPTION || (isRun && argument == FORMAT_OPTION))
			{
				if (values.ContainsKey(argument))
				{
					error = "option '" + argument + "' is given more than once";
					return false;
				}

				if ((i + 1) >= args.Count || args[i + 1].StartsWith(OPTION_MARK, StringComparison.Ordinal))
				{
					error = "option '" + argument + "' needs a value";
					return false;
				}

				values.Add(argument, args[++i]);
			}
			else if (isRun && argument is STATS_OPTION or TRACE_OPTION or STRICT_TYPES_OPTION)
			{
				if (!flags.Add(argument))
				{
					error = "option '" + argument + "' is given more than once";
					return false;
				}
			}
			else if (argument.Length > 1 && argument[0] == '-')
			{
				error = "unknown option '" + argument + "'";
				return false;
			}
			else
			{
				positionals.Add(argument);
			}
		}

		string? format = values.GetValueOrDefault(FORMAT_OPTION);
		if (format is not (null or JSON_FORMAT or CSV_FORMAT))
		{
			error = "the format '" + format + "' is not '" + JSON_FORMAT + "' or '" + CSV_FORMAT + "'";
			return false;
		}

		string? catalog = values.GetValueOrDefault(CATALOG_OPTION);
		string? platform = values.GetValueOrDefault(PLATFORM_OPTION);
		string? command = values.GetValueOrDefault(COMMAND_OPTION);
		if (catalog is null && (platform ?? command) is not null)
		{
			error = "options '" + PLATFORM_OPTION + "' and '" + COMMAND_OPTION + "' need '" + CATALOG_OPTION + "'";
			return false;
		}

		if (catalog is not null && (platform is null || command is null))
		{
			error = "option '" + CATALOG_OPTION + "' needs '" + PLATFORM_OPTION + "' and '" + COMMAND_OPTION + "'";
			return false;
		}

		int expected = (catalog is null ? 1 : 0) + (isRun ? 1 : 0);
		if (positionals.Count < expected)
		{
			error = "missing argument; usage: " + synopsis;
			return false;
		}

		if (positionals.Count > expected)
		{
			error = "surplus argument '" + positionals[expected] + "'; usage: " + synopsis;
			return false;
		}

		arguments = new RunArguments
		{
			TemplatePath = catalog is null ? positionals[0] : null,
			CatalogDirectory = catalog,
			Platform = platform,
			Command = command,
			InputPath = isRun ? positionals[^1] : null,
			Csv = format == CSV_FORMAT,
			Statistics = flags.Contains(STATS_OPTION),
			Trace = flags.Contains(TRACE_OPTION),
			StrictTypes = flags.Contains(STRICT_TYPES_OPTION),
		};
		error = null;
		return true;
	}
}
