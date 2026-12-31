// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt.Evidence;

/// <summary>One thing that a verification found.</summary>
public sealed record LogVerificationFinding
{
	/// <summary>Gets what was found.</summary>
	/// <value>The outcome.</value>
	public required LogVerificationOutcome Outcome { get; init; }

	/// <summary>Gets the checkpoint concerned.</summary>
	/// <value>Its sequence number, or <see langword="null"/>.</value>
	public long? Sequence { get; init; }

	/// <summary>Gets the month concerned.</summary>
	/// <value>The table name, or <see langword="null"/>.</value>
	public string? Partition { get; init; }

	/// <summary>Gets the recorded exports that overlap a retired month.</summary>
	/// <value>Empty for other findings.</value>
	public IReadOnlyList<string> Exports { get; init; } = [];
}
