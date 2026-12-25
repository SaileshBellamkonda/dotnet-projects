// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance.Workflow;

/// <summary>
/// What the scan of one device found. The configuration itself stays in the archive.
/// </summary>
/// <param name="Capture">What the capture did to the archive.</param>
/// <param name="ArchiveVersionId">The id of the archive version that holds the configuration.</param>
public sealed record ComplianceScanV1(ComplianceCaptureStatus Capture, string ArchiveVersionId)
{
	/// <summary>Gets the drift status, or <see langword="null"/> when the scan compared nothing.</summary>
	public ComplianceDriftStatus? Drift { get; init; }

	/// <summary>Gets the number of lines the drift added.</summary>
	public int AddedCount { get; init; }

	/// <summary>Gets the number of lines the drift removed.</summary>
	public int RemovedCount { get; init; }

	/// <summary>Gets how the rules of the pack came out, or <see langword="null"/> when the scan had no rule pack.</summary>
	public ComplianceRuleCountsV1? Rules { get; init; }

	/// <summary>Gets the ids of the failed rules, at most <see cref="ComplianceWorkflowConstants.MAX_FAILED_RULE_IDS"/>.</summary>
	public IReadOnlyList<string> FailedRuleIds { get; init; } = [];

	/// <summary>
	/// Gets the redacted lines that made rules fail, at most <see cref="ComplianceWorkflowConstants.MAX_EVIDENCE_LINES"/>;
	/// empty unless the request asked for evidence and the host allows it.
	/// </summary>
	public IReadOnlyList<ComplianceEvidenceV1> Evidence { get; init; } = [];
}
