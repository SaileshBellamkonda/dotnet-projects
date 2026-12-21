// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.Database;

/// <summary>
/// What a deployment did.
/// </summary>
/// <param name="Applied">The scripts that ran and were committed, in the order they ran.</param>
/// <param name="Failure">The script that stopped the deployment, or <see langword="null"/> when every pending script ran.</param>
/// <param name="Refusal">Why nothing was run, or <see langword="null"/> when the plan was not refused.</param>
internal sealed record DeploymentResult(IReadOnlyList<DatabaseScript> Applied, ScriptFailure? Failure, string? Refusal = null)
{
	/// <summary>
	/// Gets the notices of the plan that was run.
	/// </summary>
	internal IReadOnlyList<string> Notices { get; init; } = [];
}
