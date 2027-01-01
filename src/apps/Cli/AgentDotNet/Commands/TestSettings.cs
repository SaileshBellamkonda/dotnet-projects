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

	[CommandOption("--exclude-trait <TRAIT>")]
	[Description("A name=value trait whose tests are left out and reported as not run. Repeat it for each one.")]
	public string[]? ExcludedTraits { get; init; }

	/// <inheritdoc/>
	public override Spectre.Console.ValidationResult Validate()
	{
		if (!Affected)
		{
			return Spectre.Console.ValidationResult.Error("Only affected tests can be run: add --affected.");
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
