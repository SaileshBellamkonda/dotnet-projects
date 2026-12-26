// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Workflow.Escalation;

/// <summary>
/// What a run of the escalation does.
/// </summary>
internal enum EscalationModeV1
{
	/// <summary>Pages level by level until someone acknowledges or resolves the alert.</summary>
	Escalate,

	/// <summary>Watches the deadline of an acknowledged alert.</summary>
	Watch
}
