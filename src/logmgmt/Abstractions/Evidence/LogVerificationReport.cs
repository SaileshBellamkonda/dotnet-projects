// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt.Evidence;

/// <summary>The result of a verification.</summary>
public sealed record LogVerificationReport
{
	/// <summary>Gets the number of checkpoints in the database.</summary>
	/// <value>The count.</value>
	public required int Checkpoints { get; init; }

	/// <summary>Gets whether published copies were compared.</summary>
	/// <value><see langword="false"/> when the removal of the newest checkpoints cannot be seen.</value>
	public required bool PublishedCompared { get; init; }

	/// <summary>Gets what was found.</summary>
	/// <value>Empty when everything sealed is intact.</value>
	public required IReadOnlyList<LogVerificationFinding> Findings { get; init; }

	/// <summary>Gets whether something was altered, removed or added.</summary>
	/// <value><see langword="true"/> when a finding says so.</value>
	public bool IsAltered => Findings.Any(static finding => finding.Outcome is not (LogVerificationOutcome.UnknownKey
		or LogVerificationOutcome.Retired or LogVerificationOutcome.RetiredWithoutFullCoverage));

	/// <summary>Gets whether something cannot be proven.</summary>
	/// <value><see langword="true"/> for a key that is not trusted and for a month dropped without full coverage.</value>
	public bool IsUnproven => Findings.Any(static finding => finding.Outcome is LogVerificationOutcome.UnknownKey
		or LogVerificationOutcome.RetiredWithoutFullCoverage);
}
