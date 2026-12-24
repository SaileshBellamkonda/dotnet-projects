// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance;

/// <summary>
/// What one rule says about one configuration.
/// </summary>
public sealed record ComplianceRuleResult
{
	/// <summary>Gets the identifier of the rule.</summary>
	public required string RuleId { get; init; }

	/// <summary>Gets how much the rule matters.</summary>
	public required ComplianceSeverity Severity { get; init; }

	/// <summary>Gets the result.</summary>
	public required ComplianceOutcome Outcome { get; init; }

	/// <summary>Gets the lines the result rests on; empty when it rests on none.</summary>
	public IReadOnlyList<ComplianceEvidence> Evidence { get; init; } = [];
}
