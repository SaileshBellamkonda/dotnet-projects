// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance;

/// <summary>
/// One rule of a rule pack.
/// </summary>
public sealed class ComplianceRule
{
	internal ComplianceRule()
	{
	}

	/// <summary>Gets the identifier of the rule, unique in its pack.</summary>
	public string Id { get; internal init; } = string.Empty;

	/// <summary>Gets the short name of the rule.</summary>
	public string Title { get; internal init; } = string.Empty;

	/// <summary>Gets how much the rule matters.</summary>
	public ComplianceSeverity Severity { get; internal init; }

	/// <summary>Gets the devices the rule is meant for.</summary>
	public ComplianceAppliesTo AppliesTo { get; internal init; } = new();

	/// <summary>Gets the question the rule asks.</summary>
	public ComplianceCheck Check { get; internal init; } = new();

	/// <summary>Gets the advice on how to meet the rule. It is text for a person and nothing runs it.</summary>
	/// <value>The advice, or <see langword="null"/>.</value>
	public string? Remediation { get; internal init; }

	/// <summary>Gets the documents the rule is based on.</summary>
	public IReadOnlyList<string> References { get; internal init; } = [];
}
