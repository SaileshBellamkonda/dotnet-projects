// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.ComponentModel;

using Spectre.Console.Cli;

namespace GoldBull.Apps.Cli.AgentDotNet.Commands;

/// <summary>
/// The arguments and options of the <c>check</c> command.
/// </summary>
internal class CheckSettings : DiagnosticSettings
{
	[CommandOption("--json")]
	[Description("Write the result as JSON.")]
	public bool Json { get; init; }
}
