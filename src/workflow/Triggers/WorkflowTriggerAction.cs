// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Triggers;

/// <summary>What a subscription does with a message.</summary>
public enum WorkflowTriggerAction
{
	/// <summary>Starts an instance of the configured workflow.</summary>
	Start = 0,

	/// <summary>Raises the configured event on an instance of the configured workflow.</summary>
	RaiseEvent = 1,
}
