// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Workflow.Escalation;

/// <summary>
/// What happened to an alert while a run waits.
/// </summary>
internal enum AlertActionKindV1
{
	/// <summary>The alert was acknowledged.</summary>
	Acknowledged,

	/// <summary>The alert was resolved.</summary>
	Resolved,

	/// <summary>The deadline of the alert may have changed.</summary>
	DeadlineChanged
}
