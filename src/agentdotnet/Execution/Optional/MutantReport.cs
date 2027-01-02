// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Execution.Optional;

/// <summary>
/// Represents the mutants of the changed code that no test catches.
/// </summary>
public sealed record MutantReport
{
	/// <summary>Gets the combined outcome; a surviving mutant is a finding.</summary>
	/// <value>The outcome.</value>
	public required CheckOutcome Outcome { get; init; }

	/// <summary>Gets why nothing was mutated, or what the run does not cover.</summary>
	/// <value>The explanation, or <see langword="null"/>.</value>
	public string? Detail { get; init; }

	/// <summary>Gets the root folder of the workspace.</summary>
	/// <value>The full path, or <see langword="null"/> when no workspace was found.</value>
	public string? WorkspaceRoot { get; init; }

	/// <summary>Gets the mutated libraries.</summary>
	/// <value>The results; empty when nothing was mutated.</value>
	public IReadOnlyList<MutantProjectResult> Projects { get; init; } = [];
}
