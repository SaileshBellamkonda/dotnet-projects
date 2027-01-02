// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.ComponentModel;

using Spectre.Console.Cli;

namespace GoldBull.Apps.Cli.AgentDotNet.Commands;

/// <summary>
/// What the <c>rename</c> and <c>change-signature</c> commands have in common.
/// </summary>
internal abstract class RefactoringSettings : CommandSettings
{
	[CommandArgument(0, "<SYMBOL>")]
	[Description("The name of a type or member, simple or qualified, such as Type.Member.")]
	public string Symbol { get; init; } = string.Empty;

	// Spectre hands out values in the order the arguments are declared, base class first, so the last one is declared below.
	public abstract string? Solution { get; init; }

	[CommandOption("--id <ID>")]
	[Description("The id that picks one symbol of an ambiguous name, in quotes; the name is then not looked up.")]
	public string? Id { get; init; }

	[CommandOption("--apply")]
	[Description("Write the change. Without it, the change is only shown.")]
	public bool Apply { get; init; }

	[CommandOption("--preview-id <ID>")]
	[Description("With --apply, write only if the change is still the one of this preview.")]
	public string? PreviewId { get; init; }

	[CommandOption("--json")]
	[Description("Write the result as JSON.")]
	public bool Json { get; init; }

	[CommandOption("--max-results <COUNT>")]
	[Description("How many files, changes and other entries to report.")]
	[DefaultValue(20)]
	public int MaxResults { get; init; }

	[CommandOption("-c|--configuration <NAME>")]
	[Description("The build configuration.")]
	[DefaultValue("Debug")]
	public string Configuration { get; init; } = "Debug";

	[CommandOption("--directory <PATH>")]
	[Description("The folder to start from. Without it, the current folder.")]
	public string? Directory { get; init; }

	/// <inheritdoc/>
	public override Spectre.Console.ValidationResult Validate()
	{
		if (MaxResults < 1)
		{
			return Spectre.Console.ValidationResult.Error("A count must be at least 1.");
		}

		if (string.IsNullOrWhiteSpace(Symbol) || string.IsNullOrWhiteSpace(Configuration))
		{
			return Spectre.Console.ValidationResult.Error("The symbol and the configuration must not be blank.");
		}

		if (PreviewId is not null && !Apply)
		{
			return Spectre.Console.ValidationResult.Error("--preview-id needs --apply.");
		}

		return Id is not null && (Id.IndexOf('|', StringComparison.Ordinal) <= 0 || Id.EndsWith('|'))
			? Spectre.Console.ValidationResult.Error("An id is an assembly name, '|' and a documentation comment id.")
			: Spectre.Console.ValidationResult.Success();
	}
}
