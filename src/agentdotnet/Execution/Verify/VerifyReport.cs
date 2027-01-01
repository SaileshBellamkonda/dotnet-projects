// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Execution.Verify;

/// <summary>
/// Represents what a verification established.
/// </summary>
public sealed record VerifyReport
{
	/// <summary>Gets the combined outcome.</summary>
	/// <value>The outcome.</value>
	public required CheckOutcome Outcome { get; init; }

	/// <summary>Gets what stands behind the outcome.</summary>
	/// <value>The label.</value>
	public VerifyEvidence Evidence { get; init; }

	/// <summary>Gets why nothing was run.</summary>
	/// <value>The explanation, or <see langword="null"/>.</value>
	public string? Detail { get; init; }

	/// <summary>Gets the root folder of the workspace.</summary>
	/// <value>The full path, or <see langword="null"/> when no workspace was found.</value>
	public string? WorkspaceRoot { get; init; }

	/// <summary>Gets the verified test projects.</summary>
	/// <value>The results; empty when nothing was run.</value>
	public IReadOnlyList<VerifyProjectResult> Projects { get; init; } = [];
}
