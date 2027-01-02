// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.ComponentModel;

using Spectre.Console.Cli;

namespace GoldBull.Apps.Cli.AgentDotNet.Commands;

/// <summary>
/// The arguments and options of the <c>test</c> command, which takes those of <c>check</c> too.
/// </summary>
internal sealed class TestSettings : CheckSettings
{
	[CommandOption("--affected")]
	[Description("Select the test projects that the change reaches. This, --project or --build-map is required.")]
	public bool Affected { get; init; }

	[CommandOption("--project <NAME>")]
	[Description("Run only this test project, named without extension or by its path, whatever the change.")]
	public string? Project { get; init; }

	[CommandOption("--class <NAME>")]
	[Description("With --project, run only this test class, named with its namespace (xUnit v3).")]
	public string? TestClass { get; init; }

	[CommandOption("--parallel-projects <COUNT>")]
	[Description("How many test projects may run side by side. Without it, a quarter of the processors, from 1 to 4.")]
	public int? ParallelProjects { get; init; }

	[CommandOption("--stop-at-first-failure")]
	[Description("Start no further test project after one with a failed test.")]
	public bool StopAtFirstFailure { get; init; }

	[CommandOption("--defer-project <NAME>")]
	[Description("A test project, named without extension, to build but not run; the result is not clean. Repeat it for each one.")]
	public string[]? DeferredProjects { get; init; }

	[CommandOption("--defer-slower-than <SECONDS>")]
	[Description("Do not run a project whose last run took longer than this; the result is not clean.")]
	public int? DeferSlowerThan { get; init; }

	[CommandOption("--list")]
	[Description("List the selection with its reasons and run no test.")]
	public bool List { get; init; }

	[CommandOption("--build-map")]
	[Description("Record with one coverage run per test class which files each class executes. Slow; for the background or CI.")]
	public bool BuildMap { get; init; }

	[CommandOption("--map-project <NAME>")]
	[Description("With --build-map, map only this test project, named without extension. Repeat it for each one.")]
	public string[]? MapProjects { get; init; }

	[CommandOption("--no-map")]
	[Description("Run every test class of a selected project, even where a coverage map is current.")]
	public bool NoMap { get; init; }

	[CommandOption("--exclude-trait <TRAIT>")]
	[Description("A name=value trait whose tests are left out and reported as not run. Repeat it for each one.")]
	public string[]? ExcludedTraits { get; init; }

	/// <inheritdoc/>
	public override Spectre.Console.ValidationResult Validate()
	{
		if ((Affected ? 1 : 0) + (BuildMap ? 1 : 0) + (Project is null ? 0 : 1) != 1)
		{
			return Spectre.Console.ValidationResult.Error("Add one of --affected, --project, or --build-map to record the coverage map.");
		}

		if (Project is not null && string.IsNullOrWhiteSpace(Project))
		{
			return Spectre.Console.ValidationResult.Error("--project needs the name of a test project.");
		}

		if (TestClass is not null && Project is null)
		{
			return Spectre.Console.ValidationResult.Error("--class needs --project.");
		}

		if (ParallelProjects < 1 || DeferSlowerThan < 0)
		{
			return Spectre.Console.ValidationResult.Error("A count must be at least 1, and a time must not be negative.");
		}

		if (BuildMap && (StopAtFirstFailure || ParallelProjects is not null || DeferredProjects is { Length: > 0 } || DeferSlowerThan is not null))
		{
			return Spectre.Console.ValidationResult.Error("A map is built from every test, one project after the other.");
		}

		if (BuildMap && (List || ExcludedTraits is { Length: > 0 }))
		{
			return Spectre.Console.ValidationResult.Error("A map is built from every test: remove --list and --exclude-trait.");
		}

		if (!BuildMap && MapProjects is { Length: > 0 })
		{
			return Spectre.Console.ValidationResult.Error("--map-project needs --build-map.");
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
