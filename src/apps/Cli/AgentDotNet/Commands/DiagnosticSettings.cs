// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.ComponentModel;

using Spectre.Console.Cli;

namespace GoldBull.Apps.Cli.AgentDotNet.Commands;

/// <summary>
/// The arguments and options of <c>hook stop</c>, which reports diagnostics and answers in the JSON of Claude Code.
/// </summary>
internal class DiagnosticSettings : ChangeSettings
{
	[CommandOption("--max-diagnostics <COUNT>")]
	[Description("How many groups of diagnostics to report.")]
	[DefaultValue(20)]
	public int MaxDiagnostics { get; init; }

	/// <inheritdoc/>
	public override Spectre.Console.ValidationResult Validate()
		=> MaxDiagnostics < 1
			? Spectre.Console.ValidationResult.Error("A count must be at least 1.")
			: base.Validate();
}
