// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.ComponentModel;

using Spectre.Console.Cli;

namespace GoldBull.Apps.Cli.AgentDotNet.Commands;

/// <summary>
/// The arguments and options of a command that reads the change.
/// </summary>
internal abstract class ChangeSettings : RunSettings
{
	[CommandOption("--base <REF>")]
	[Description("Also check what changed since this commit, branch or tag.")]
	public string? BaseRef { get; init; }
}
