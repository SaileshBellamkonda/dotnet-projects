// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.ComponentModel;

using Spectre.Console.Cli;

namespace GoldBull.Apps.Cli.AgentDotNet.Commands;

/// <summary>
/// The arguments and options of the <c>rename</c> command.
/// </summary>
internal sealed class RenameSettings : RefactoringSettings
{
	[CommandArgument(1, "<NEW_NAME>")]
	[Description("The new name.")]
	public string NewName { get; init; } = string.Empty;

	[CommandArgument(2, "[SOLUTION]")]
	[Description("A solution, solution filter or project. Without it, the only solution of the folder or above it.")]
	public override string? Solution { get; init; }
}
