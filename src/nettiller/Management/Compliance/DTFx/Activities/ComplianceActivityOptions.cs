// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance.DTFx.Activities;

/// <summary>
/// What a host allows the compliance activities of one credential domain. A host sets it with the verb that registers
/// the activities.
/// </summary>
public sealed class ComplianceActivityOptions
{
	/// <summary>Gets or sets whether a scan returns the lines of failed rules when a request asks for them.</summary>
	/// <value><see langword="true"/> to allow evidence; <see langword="false"/> (the default) to return none.</value>
	/// <remarks>Evidence is configuration text, redacted, and it is kept in the history of the orchestration.</remarks>
	public bool AllowEvidence { get; set; }
}
