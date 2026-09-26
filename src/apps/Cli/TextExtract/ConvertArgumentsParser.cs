// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Apps.Cli.TextExtract;

/// <summary>
/// Reads the command line of the <c>convert</c> command: its two positional arguments and its three options.
/// </summary>
/// <remarks>
/// <para>
/// The grammar is <c>convert &lt;source-directory&gt; &lt;output-directory&gt; [--tag &lt;tag&gt;] [--source-prefix &lt;prefix&gt;]
/// [--platforms &lt;file&gt;]</c>. The options may stand anywhere after the command. An option takes the next argument as its
/// value, unless that argument is missing or starts with <c>--</c>. An argument that starts with <c>-</c> and is not one of the
/// three options is an unknown option; a lone <c>-</c> is an ordinary argument. The command word itself is read by the
/// application, which dispatches on it before this parser is called.
/// </para>
/// </remarks>
internal static class ConvertArgumentsParser
{
	/// <summary>
	/// The name of the command.
	/// </summary>
	internal const string COMMAND = "convert";

	/// <summary>
	/// The synopsis of the command, shown with a usage error of the command line.
	/// </summary>
	internal const string SYNOPSIS = "convert <source-directory> <output-directory> [--tag <tag>] [--source-prefix <prefix>] [--platforms <file>]";

	private const string TAG_OPTION = "--tag";

	private const string SOURCE_PREFIX_OPTION = "--source-prefix";

	private const string PLATFORMS_OPTION = "--platforms";

	private const string OPTION_MARK = "--";

	/// <summary>
	/// Reads the command line.
	/// </summary>
	/// <param name="args">The arguments of the process, the command first; the caller has already checked that the command is <see cref="COMMAND"/>.</param>
	/// <param name="arguments">The arguments of the command when the command line is valid; otherwise <see langword="null"/>.</param>
	/// <param name="error">A one-line reason when the command line is not valid; otherwise <see langword="null"/>.</param>
	/// <returns><see langword="true"/> when the command line is valid.</returns>
	/// <remarks>
	/// The command line is not valid for an unknown or repeated option, an option without its value, and a missing or surplus
	/// positional argument. Nothing else is checked here: an empty value of an option is
	/// valid, and its content is judged later.
	/// </remarks>
	internal static bool TryParse(
		IReadOnlyList<string> args,
		[NotNullWhen(true)] out ConvertArguments? arguments,
		[NotNullWhen(false)] out string? error)
	{
		ArgumentNullException.ThrowIfNull(args);

		arguments = null;

		List<string> positionals = [];
		string? tag = null;
		string? sourcePrefix = null;
		string? platformsFile = null;

		for (int i = 1; i < args.Count; i++)
		{
			string argument = args[i];
			bool isTag = string.Equals(argument, TAG_OPTION, StringComparison.Ordinal);
			bool isSourcePrefix = string.Equals(argument, SOURCE_PREFIX_OPTION, StringComparison.Ordinal);
			bool isPlatforms = string.Equals(argument, PLATFORMS_OPTION, StringComparison.Ordinal);

			if (isTag || isSourcePrefix || isPlatforms)
			{
				if ((isTag && tag is not null) || (isSourcePrefix && sourcePrefix is not null) || (isPlatforms && platformsFile is not null))
				{
					error = "option '" + argument + "' is given more than once";
					return false;
				}

				if ((i + 1) >= args.Count || args[i + 1].StartsWith(OPTION_MARK, StringComparison.Ordinal))
				{
					error = "option '" + argument + "' needs a value";
					return false;
				}

				i++;
				if (isTag)
				{
					tag = args[i];
				}
				else if (isSourcePrefix)
				{
					sourcePrefix = args[i];
				}
				else
				{
					platformsFile = args[i];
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

		if (positionals.Count < 2)
		{
			error = "missing argument; usage: " + SYNOPSIS;
			return false;
		}

		if (positionals.Count > 2)
		{
			error = "surplus argument '" + positionals[2] + "'; usage: " + SYNOPSIS;
			return false;
		}

		arguments = new ConvertArguments
		{
			SourceDirectory = positionals[0],
			OutputDirectory = positionals[1],
			Tag = tag,
			SourcePrefix = sourcePrefix ?? BundleNames.DEFAULT_SOURCE_PREFIX,
			PlatformsFile = platformsFile,
		};
		error = null;
		return true;
	}
}
