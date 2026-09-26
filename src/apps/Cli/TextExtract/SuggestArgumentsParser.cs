// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace GoldBull.Apps.Cli.TextExtract;

/// <summary>
/// Reads the command line of the <c>suggest</c> command: its sample files and the options <c>--no-types</c> and <c>--output</c>.
/// </summary>
/// <remarks>
/// <para>
/// The grammar is <c>suggest &lt;sample&gt;... [--no-types] [--output &lt;file&gt;]</c>. The options may stand anywhere after the
/// command, each at most once. <c>--output</c> takes the next argument as its value, unless that argument is missing or starts with
/// <c>--</c>. An argument that starts with <c>-</c> and is not an option is an unknown option; a lone <c>-</c> is a sample path.
/// </para>
/// </remarks>
internal static class SuggestArgumentsParser
{
	/// <summary>
	/// The name of the command.
	/// </summary>
	internal const string COMMAND = "suggest";

	/// <summary>
	/// The synopsis of the command, shown with a usage error of the command line.
	/// </summary>
	internal const string SYNOPSIS = "suggest <sample>... [--no-types] [--output <file>]";

	// The suggester accepts no more samples than this.
	private const int MAX_SAMPLES = 16;

	private const string NO_TYPES_OPTION = "--no-types";
	private const string OUTPUT_OPTION = "--output";
	private const string OPTION_MARK = "--";

	/// <summary>
	/// Reads the command line.
	/// </summary>
	/// <param name="args">The arguments of the process, the command first; the caller has already checked that the command is <see cref="COMMAND"/>.</param>
	/// <param name="arguments">The arguments of the command when the command line is valid; otherwise <see langword="null"/>.</param>
	/// <param name="error">A one-line reason when the command line is not valid; otherwise <see langword="null"/>.</param>
	/// <returns><see langword="true"/> when the command line is valid.</returns>
	/// <remarks>Nothing is checked against the file system here.</remarks>
	internal static bool TryParse(
		IReadOnlyList<string> args,
		[NotNullWhen(true)] out SuggestArguments? arguments,
		[NotNullWhen(false)] out string? error)
	{
		ArgumentNullException.ThrowIfNull(args);

		arguments = null;
		List<string> samples = [];
		bool noTypes = false;
		string? output = null;
		for (int i = 1; i < args.Count; i++)
		{
			string argument = args[i];
			if (string.Equals(argument, NO_TYPES_OPTION, StringComparison.Ordinal))
			{
				if (noTypes)
				{
					error = "option '" + argument + "' is given more than once";
					return false;
				}

				noTypes = true;
			}
			else if (string.Equals(argument, OUTPUT_OPTION, StringComparison.Ordinal))
			{
				if (output is not null)
				{
					error = "option '" + argument + "' is given more than once";
					return false;
				}

				if ((i + 1) >= args.Count || args[i + 1].StartsWith(OPTION_MARK, StringComparison.Ordinal))
				{
					error = "option '" + argument + "' needs a value";
					return false;
				}

				output = args[++i];
			}
			else if (argument.Length > 1 && argument[0] == '-')
			{
				error = "unknown option '" + argument + "'";
				return false;
			}
			else
			{
				samples.Add(argument);
			}
		}

		if (samples.Count == 0)
		{
			error = "missing sample; usage: " + SYNOPSIS;
			return false;
		}

		if (samples.Count > MAX_SAMPLES)
		{
			error = "at most " + MAX_SAMPLES.ToString(CultureInfo.InvariantCulture) + " samples are accepted";
			return false;
		}

		arguments = new SuggestArguments { SamplePaths = samples, NoTypes = noTypes, OutputPath = output };
		error = null;
		return true;
	}
}
