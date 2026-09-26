// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Apps.Cli.TextExtract;

/// <summary>
/// Reads the command line of the <c>import</c> command: its two positional arguments.
/// </summary>
/// <remarks>
/// <para>
/// The grammar is <c>import &lt;template.textfsm&gt; &lt;output.textextract&gt;</c>. The command has no option, so an argument
/// that starts with <c>-</c> is an unknown option; a lone <c>-</c> is an ordinary argument. The command word itself is read by
/// the application, which dispatches on it before this parser is called.
/// </para>
/// </remarks>
internal static class ImportArgumentsParser
{
	/// <summary>
	/// The name of the command.
	/// </summary>
	internal const string COMMAND = "import";

	/// <summary>
	/// The synopsis of the command, shown with a usage error of the command line.
	/// </summary>
	internal const string SYNOPSIS = "import <template.textfsm> <output.textextract>";

	/// <summary>
	/// Reads the command line.
	/// </summary>
	/// <param name="args">The arguments of the process, the command first; the caller has already checked that the command is <see cref="COMMAND"/>.</param>
	/// <param name="arguments">The arguments of the command when the command line is valid; otherwise <see langword="null"/>.</param>
	/// <param name="error">A one-line reason when the command line is not valid; otherwise <see langword="null"/>.</param>
	/// <returns><see langword="true"/> when the command line is valid.</returns>
	/// <remarks>
	/// The command line is not valid for an option and for a missing or surplus positional argument. Nothing is checked against
	/// the file system here.
	/// </remarks>
	internal static bool TryParse(
		IReadOnlyList<string> args,
		[NotNullWhen(true)] out ImportArguments? arguments,
		[NotNullWhen(false)] out string? error)
	{
		ArgumentNullException.ThrowIfNull(args);

		arguments = null;

		List<string> positionals = [];

		for (int i = 1; i < args.Count; i++)
		{
			string argument = args[i];

			if (argument.Length > 1 && argument[0] == '-')
			{
				error = "unknown option '" + argument + "'";
				return false;
			}

			positionals.Add(argument);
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

		arguments = new ImportArguments { InputFile = positionals[0], OutputFile = positionals[1] };
		error = null;
		return true;
	}
}
