// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Apps.Cli.TextExtract;

/// <summary>
/// Reads the command line of the <c>test</c> command: its two positional arguments.
/// </summary>
/// <remarks>
/// <para>
/// The grammar is <c>test &lt;bundle-dir&gt; &lt;fixtures-dir&gt;</c>. The command has no option, so an argument that starts with
/// <c>-</c> is an unknown option; a lone <c>-</c> is an ordinary argument.
/// </para>
/// </remarks>
internal static class TestArgumentsParser
{
	/// <summary>
	/// The name of the command.
	/// </summary>
	internal const string COMMAND = "test";

	/// <summary>
	/// The synopsis of the command, shown with a usage error of the command line.
	/// </summary>
	internal const string SYNOPSIS = "test <bundle-dir> <fixtures-dir>";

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
		[NotNullWhen(true)] out TestArguments? arguments,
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

		arguments = new TestArguments { BundleDirectory = positionals[0], FixturesDirectory = positionals[1] };
		error = null;
		return true;
	}
}
