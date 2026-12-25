// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance;

/// <summary>
/// What a check asks of a configuration.
/// </summary>
public enum ComplianceCheckKind
{
	/// <summary>Some line matches.</summary>
	Present,

	/// <summary>No line matches.</summary>
	Absent,

	/// <summary>Every block whose parent line matches meets the nested checks.</summary>
	Section,

	/// <summary>Lines that match appear in the order of the check.</summary>
	Ordered,
}
