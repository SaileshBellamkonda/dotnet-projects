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
internal sealed class McpSettings : CheckSettings
{
	[CommandOption("--exclude-trait <TRAIT>")]
	[Description("A name=value trait whose tests are left out and reported as not run. Repeat it for each one.")]
	public string[]? ExcludedTraits { get; init; }

	/// <inheritdoc/>
	public override Spectre.Console.ValidationResult Validate()
	{
		if (BaseRef is not null || Json)
		{
			return Spectre.Console.ValidationResult.Error("--base and --json do not apply: the client passes the base ref to a tool, and the results are JSON.");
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
