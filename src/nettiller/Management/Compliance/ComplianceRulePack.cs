// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance;

/// <summary>
/// A versioned set of compliance rules. A pack comes from <see cref="ComplianceRulePackLoader"/> only, so every pack in use has passed its refusals.
/// </summary>
public sealed class ComplianceRulePack
{
	internal ComplianceRulePack()
	{
	}

	/// <summary>Gets the identifier of the pack.</summary>
	public string Id { get; internal init; } = string.Empty;

	/// <summary>Gets the version of the pack, as its author wrote it.</summary>
	public string Version { get; internal init; } = string.Empty;

	/// <summary>Gets the rules, in the order of the file.</summary>
	public IReadOnlyList<ComplianceRule> Rules { get; internal init; } = [];

	/// <summary>Gets the SHA-256 of the bytes the pack was loaded from, in lower case hexadecimal, so that a report names exactly what it was checked against.</summary>
	public string Sha256 { get; internal init; } = string.Empty;
}
