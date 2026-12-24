// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance;

/// <summary>
/// How much a rule matters.
/// </summary>
public enum ComplianceSeverity
{
	/// <summary>A matter of good order.</summary>
	Low,

	/// <summary>A weakness that needs another one to do harm.</summary>
	Medium,

	/// <summary>A weakness that can do harm on its own.</summary>
	High,

	/// <summary>A weakness that must be fixed at once.</summary>
	Critical,
}
