// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.ComponentModel;

using Spectre.Console.Cli;

namespace GoldBull.Apps.Cli.AgentDotNet.Commands;

/// <summary>
/// The arguments and options of the <c>mcp</c> command, which takes those of <c>check</c> that hold for a whole session.
/// </summary>
internal sealed class McpSettings : RunSettings
{
	[CommandOption("--max-diagnostics <COUNT>")]
	[Description("How many groups of diagnostics to report.")]
	[DefaultValue(20)]
	public int MaxDiagnostics { get; init; }

	[CommandOption("--parallel-projects <COUNT>")]
	[Description("How many test projects may run side by side. Without it, a quarter of the processors, from 1 to 4.")]
	public int? ParallelProjects { get; init; }

	[CommandOption("--exclude-trait <TRAIT>")]
	[Description("A name=value trait whose tests are left out and reported as not run. Repeat it for each one.")]
	public string[]? ExcludedTraits { get; init; }

	/// <inheritdoc/>
	public override Spectre.Console.ValidationResult Validate()
	{
		if (MaxDiagnostics < 1 || ParallelProjects < 1)
		{
			return Spectre.Console.ValidationResult.Error("A count must be at least 1.");
		}

		try
		{
			_ = new ExecutionSettings { ExcludedTraits = ExcludedTraits ?? [] };
		}
		catch (ArgumentException)
		{
			return Spectre.Console.ValidationResult.Error("A trait to exclude is written as name=value.");
		}

		return base.Validate();
	}
}
