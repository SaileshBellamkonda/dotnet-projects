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
	[Description("Select the test projects that the change reaches. Required.")]
	public bool Affected { get; init; }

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
		if (Affected == BuildMap)
		{
			return Spectre.Console.ValidationResult.Error("Only affected tests can be run: add --affected, or --build-map to record the coverage map.");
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
