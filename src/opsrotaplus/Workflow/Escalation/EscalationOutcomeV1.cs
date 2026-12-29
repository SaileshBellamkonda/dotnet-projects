// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Workflow.Escalation;

/// <summary>
/// How a run of the escalation ended.
/// </summary>
internal enum EscalationOutcomeV1
{
	/// <summary>Someone acknowledged the alert.</summary>
	Acknowledged,

	/// <summary>The alert was resolved.</summary>
	Resolved,

	/// <summary>The levels were used up and nobody acknowledged.</summary>
	Unacknowledged,

	/// <summary>The group has no escalation level that applies to the alert.</summary>
	NoPolicy,

	/// <summary>A newer run holds the alert.</summary>
	Superseded
}
