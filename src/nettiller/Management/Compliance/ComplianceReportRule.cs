// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance;

/// <summary>
/// What a report says about a rule of its pack.
/// </summary>
public sealed record ComplianceReportRule
{
	/// <summary>Gets the identifier of the rule.</summary>
	public required string Id { get; init; }

	/// <summary>Gets what the rule asks for, in a few words.</summary>
	public required string Title { get; init; }

	/// <summary>Gets how much the rule matters.</summary>
	public required ComplianceSeverity Severity { get; init; }

	/// <summary>Gets what the pack says about meeting the rule, or <see langword="null"/>.</summary>
	public string? Remediation { get; init; }
}
