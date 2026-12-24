// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance;

/// <summary>
/// What a rule says about one configuration.
/// </summary>
public enum ComplianceOutcome
{
	/// <summary>The rule could not be decided. It is the default value, so that a result that was never set does not read as a pass.</summary>
	Error,

	/// <summary>The configuration meets the rule.</summary>
	Passed,

	/// <summary>The configuration does not meet the rule.</summary>
	Failed,

	/// <summary>The rule is not meant for the device.</summary>
	NotApplicable,
}
