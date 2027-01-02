// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Execution.Optional;

/// <summary>
/// Represents the breaking public API changes of the changed libraries against a baseline.
/// </summary>
public sealed record ApiCheckReport
{
	/// <summary>Gets the combined outcome; a breaking change is a finding.</summary>
	/// <value>The outcome.</value>
	public required CheckOutcome Outcome { get; init; }

	/// <summary>Gets the ref that was compared with.</summary>
	/// <value>The ref.</value>
	public required string Baseline { get; init; }

	/// <summary>Gets why nothing was compared, or what the comparison does not cover.</summary>
	/// <value>The explanation, or <see langword="null"/>.</value>
	public string? Detail { get; init; }

	/// <summary>Gets the root folder of the workspace.</summary>
	/// <value>The full path, or <see langword="null"/> when no workspace was found.</value>
	public string? WorkspaceRoot { get; init; }

	/// <summary>Gets the compared libraries.</summary>
	/// <value>The results; empty when nothing was compared.</value>
	public IReadOnlyList<ApiProjectResult> Projects { get; init; } = [];
}
