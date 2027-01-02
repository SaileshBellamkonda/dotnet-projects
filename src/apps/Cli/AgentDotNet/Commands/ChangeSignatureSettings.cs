// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.ComponentModel;

using Spectre.Console.Cli;

namespace GoldBull.Apps.Cli.AgentDotNet.Commands;

/// <summary>
/// The arguments and options of the <c>change-signature</c> command.
/// </summary>
internal sealed class ChangeSignatureSettings : RefactoringSettings
{
	[CommandArgument(1, "<PARAMETERS>")]
	[Description("All parameters afterwards, in quotes: a name keeps one, a missing one is removed, 'Type name = value' adds one.")]
	public string Parameters { get; init; } = string.Empty;

	[CommandArgument(2, "[SOLUTION]")]
	[Description("A solution, solution filter or project. Without it, the only solution of the folder or above it.")]
	public override string? Solution { get; init; }
}
