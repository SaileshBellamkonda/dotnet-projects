// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.TextExtract;

/// <summary>
/// One <c>--max-warnings</c> option of the <c>lint</c> command: the most warnings with one diagnostic code that a run accepts.
/// </summary>
internal sealed record LintCeiling
{
	/// <summary>
	/// Gets the diagnostic code the ceiling is for, for example <c>TX0604</c>.
	/// </summary>
	internal required string Code { get; init; }

	/// <summary>
	/// Gets the most warnings with <see cref="Code"/>, over all templates of the run, that do not exceed the ceiling.
	/// </summary>
	internal required int Maximum { get; init; }
}
