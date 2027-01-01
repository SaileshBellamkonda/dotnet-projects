// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Evaluation;

/// <summary>
/// The arguments of the <c>measure</c> verb.
/// </summary>
internal sealed record MeasureOptions
{
	/// <summary>
	/// The help text.
	/// </summary>
	public const string USAGE = """
		Usage:
		measure [options] -- <command> [arguments]
		measure [options] --scenario <name> --target <project or solution>
		Scenarios: clean-build, unchanged-build, one-file-change (needs --file <file.cs>), test-project.
		Options:
		--prefix <argument>    argument put before every build and test; repeat for each one
		--configuration <name> build configuration, Debug for a scenario
		--directory <path>     where the commands run, the current directory by default
		--output <file>        file to which the JSON line is appended
		""";

	/// <summary>
	/// The scenario name of a command given as it is.
	/// </summary>
	public const string COMMAND = "command";

	/// <summary>
	/// The scenario that rebuilds everything.
	/// </summary>
	public const string CLEAN_BUILD = "clean-build";

	/// <summary>
	/// The scenario that builds again with nothing changed.
	/// </summary>
	public const string UNCHANGED_BUILD = "unchanged-build";

	/// <summary>
	/// The scenario that builds after one source file changed.
	/// </summary>
	public const string ONE_FILE_CHANGE = "one-file-change";

	/// <summary>
	/// The scenario that runs one test project.
	/// </summary>
	public const string TEST_PROJECT = "test-project";

	/// <summary>
	/// Gets the scenario.
	/// </summary>
	/// <value>One of the scenario names.</value>
	public string Scenario { get; private init; } = COMMAND;

	/// <summary>
	/// Gets the command given after <c>--</c>.
	/// </summary>
	/// <value>The command; empty for a scenario.</value>
	public IReadOnlyList<string> Command { get; private init; } = [];

	/// <summary>
	/// Gets the command prefix.
	/// </summary>
	/// <value>The prefix arguments.</value>
	public IReadOnlyList<string> Prefix { get; private init; } = [];

	/// <summary>
	/// Gets the project or solution of a scenario.
	/// </summary>
	/// <value>The target, or <see langword="null"/> for a command.</value>
	public string? Target { get; private init; }

	/// <summary>
	/// Gets the source file that the one-file change touches.
	/// </summary>
	/// <value>The full path, or <see langword="null"/> for any other scenario.</value>
	public string? File { get; private init; }

	/// <summary>
	/// Gets the build configuration.
	/// </summary>
	/// <value>The configuration, or <see langword="null"/> for a command given without one.</value>
	public string? Configuration { get; private init; }

	/// <summary>
	/// Gets the directory the commands run in.
	/// </summary>
	/// <value>The full path.</value>
	public string Directory { get; private init; } = "";

	/// <summary>
	/// Gets the file to which the JSON line is appended.
	/// </summary>
	/// <value>The full path, or <see langword="null"/> when none was asked for.</value>
	public string? Output { get; private init; }

	/// <summary>
	/// Reads the arguments.
	/// </summary>
	/// <param name="arguments">The arguments after the verb.</param>
	/// <returns>The options.</returns>
	/// <exception cref="ArgumentException">Thrown when the arguments do not describe one measurement.</exception>
	public static MeasureOptions Parse(IReadOnlyList<string> arguments)
	{
		ArgumentNullException.ThrowIfNull(arguments);

		ArgumentReader values = new(arguments, "--prefix", "--scenario", "--target", "--file", "--configuration", "--directory", "--output");
		IReadOnlyList<string> command = values.Rest;

		string scenario = values.Last("--scenario") ?? COMMAND;
		if (scenario is not (COMMAND or CLEAN_BUILD or UNCHANGED_BUILD or ONE_FILE_CHANGE or TEST_PROJECT))
		{
			throw new ArgumentException($"Unknown scenario '{scenario}'.");
		}

		string? target = values.Last("--target");
		if (scenario == COMMAND ? command.Count == 0 : command.Count > 0 || target is null)
		{
			throw new ArgumentException("Give either a command after '--' or a scenario with '--target'.");
		}

		string directory = Path.GetFullPath(values.Last("--directory") ?? ".");
		string? file = null;
		if (scenario == ONE_FILE_CHANGE)
		{
			string given = values.Required("--file");
			file = Path.GetFullPath(given, directory);
			if (!file.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) || !System.IO.File.Exists(file))
			{
				throw new ArgumentException($"'{given}' is not an existing C# file.");
			}
		}

		return new MeasureOptions
		{
			Scenario = scenario,
			Command = command,
			Prefix = values.All("--prefix"),
			Target = target,
			File = file,
			Configuration = values.Last("--configuration") ?? (scenario == COMMAND ? null : "Debug"),
			Directory = directory,
			Output = values.Last("--output") is { } output ? Path.GetFullPath(output, directory) : null,
		};
	}
}
