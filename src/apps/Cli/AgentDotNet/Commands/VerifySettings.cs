// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.ComponentModel;

using Spectre.Console.Cli;

namespace GoldBull.Apps.Cli.AgentDotNet.Commands;

/// <summary>
/// The arguments and options of the <c>verify</c> command, which takes those of <c>check</c> too.
/// </summary>
internal sealed class VerifySettings : ChangeSettings
{
	[CommandOption("--json")]
	[Description("Write the result as JSON.")]
	public bool Json { get; init; }

	[CommandOption("--project <PATH>")]
	[Description("The only test project to run. Without it, the test projects that the change reaches.")]
	public string? Project { get; init; }

	[CommandOption("--test <NAME>")]
	[Description("The only test method to run, as Namespace.Class.Method (xUnit v3).")]
	public string? Test { get; init; }

	[CommandOption("--seed <SEED>")]
	[Description("A CsCheck seed to replay. Needs --project and --test.")]
	public string? Seed { get; init; }

	[CommandOption("--trace <FILE>")]
	[Description("A Coyote trace file inside the workspace to replay. Needs --project and --test.")]
	public string? Trace { get; init; }

	[CommandOption("--api <REF>")]
	[Description("Also list the breaking public API changes of the changed libraries since this commit, branch or tag. Needs the apicompat local tool.")]
	public string? Api { get; init; }

	[CommandOption("--mutants")]
	[Description("Also mutate the changed files and list the mutants that no test catches. Slow; needs the dotnet-stryker local tool.")]
	public bool Mutants { get; init; }

	/// <inheritdoc/>
	public override Spectre.Console.ValidationResult Validate()
		=> VerifyService.FindProblem(Project, Test, Seed, Trace) is string problem
			? Spectre.Console.ValidationResult.Error(problem)
			: base.Validate();
}
