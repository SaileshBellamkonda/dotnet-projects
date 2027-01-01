// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.ComponentModel;

using Spectre.Console.Cli;

namespace GoldBull.Apps.Cli.AgentDotNet.Commands;

/// <summary>
/// The arguments and options of the <c>check</c> command.
/// </summary>
internal sealed class CheckSettings : CommandSettings
{
	[CommandArgument(0, "[SOLUTION]")]
	[Description("A solution, solution filter or project. Without it, the only solution of the folder or above it.")]
	public string? Solution { get; init; }

	[CommandOption("--base <REF>")]
	[Description("Also check what changed since this commit, branch or tag.")]
	public string? BaseRef { get; init; }

	[CommandOption("--json")]
	[Description("Write the result as JSON.")]
	public bool Json { get; init; }

	[CommandOption("--max-diagnostics <COUNT>")]
	[Description("How many groups of diagnostics to report.")]
	[DefaultValue(20)]
	public int MaxDiagnostics { get; init; }

	[CommandOption("--prefix <ARGUMENT>")]
	[Description("A program, then its arguments, that the build runs behind. Repeat it for each one, as --prefix=<ARGUMENT>.")]
	public string[]? Prefix { get; init; }

	[CommandOption("--max-parallelism <COUNT>")]
	[Description("How many processors the build may use.")]
	public int? MaxParallelism { get; init; }

	[CommandOption("-c|--configuration <NAME>")]
	[Description("The build configuration.")]
	[DefaultValue("Debug")]
	public string Configuration { get; init; } = "Debug";

	[CommandOption("--directory <PATH>")]
	[Description("The folder to check from. Without it, the current folder.")]
	public string? Directory { get; init; }

	[CommandOption("--state-folder <PATH>")]
	[Description("Where the build records are kept from one run to the next.")]
	public string? StateFolder { get; init; }

	/// <inheritdoc/>
	public override Spectre.Console.ValidationResult Validate()
	{
		if (MaxDiagnostics < 1 || MaxParallelism < 1)
		{
			return Spectre.Console.ValidationResult.Error("A count must be at least 1.");
		}

		return string.IsNullOrWhiteSpace(Configuration) || (Prefix?.FirstOrDefault() is { } program && string.IsNullOrWhiteSpace(program))
			? Spectre.Console.ValidationResult.Error("The configuration and the program of the prefix must not be blank.")
			: Spectre.Console.ValidationResult.Success();
	}
}
