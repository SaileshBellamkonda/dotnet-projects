// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance;

/// <summary>
/// How many results of each kind a report holds.
/// </summary>
/// <param name="Passed">The rules that were met.</param>
/// <param name="Failed">The rules that were not met.</param>
/// <param name="NotApplicable">The rules that are not meant for the device.</param>
/// <param name="Error">The rules that could not be decided.</param>
public sealed record ComplianceCounts(int Passed, int Failed, int NotApplicable, int Error)
{
	internal static ComplianceCounts Of(IEnumerable<ComplianceRuleResult> results)
	{
		ILookup<ComplianceOutcome, ComplianceRuleResult> outcomes = results.ToLookup(static result => result.Outcome);
		return new ComplianceCounts(
			outcomes[ComplianceOutcome.Passed].Count(),
			outcomes[ComplianceOutcome.Failed].Count(),
			outcomes[ComplianceOutcome.NotApplicable].Count(),
			outcomes[ComplianceOutcome.Error].Count());
	}
}
