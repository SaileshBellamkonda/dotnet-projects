// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Diagnostics;

/// <summary>
/// Represents what a check established about one project.
/// </summary>
public sealed record ProjectDiagnostics
{
	/// <summary>Gets the project.</summary>
	/// <value>The project file path.</value>
	public required string Project { get; init; }

	/// <summary>Gets the target framework.</summary>
	/// <value>The target framework moniker, or <see langword="null"/> when the result covers the project as a whole.</value>
	public string? TargetFramework { get; init; }

	/// <summary>Gets what the run established apart from <see cref="Diagnostics"/>.</summary>
	/// <value><see cref="CheckOutcome.Clean"/> only when the diagnostics are complete and current.</value>
	public required CheckOutcome Status { get; init; }

	/// <summary>Gets why <see cref="Status"/> is not clean.</summary>
	/// <value>The explanation, which may quote build output, or <see langword="null"/> when there is none.</value>
	public string? Detail { get; init; }

	/// <summary>Gets the diagnostics of the project.</summary>
	/// <value>The diagnostics; empty by default.</value>
	public IReadOnlyList<BuildDiagnostic> Diagnostics { get; init; } = [];

	/// <summary>Gets the outcome of the project.</summary>
	/// <value><see cref="Status"/> combined with the severities of <see cref="Diagnostics"/>.</value>
	public CheckOutcome Outcome => CheckOutcomeRules.Combine(Status, Diagnostics);
}
