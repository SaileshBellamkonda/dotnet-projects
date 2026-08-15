// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// Which queue a claim is being made against.
/// </summary>
/// <remarks>
/// Workflow and entity work are queued separately because a store may serve them at different rates, and because
/// a worker with no entity dispatcher must be able to leave entity work untouched rather than claiming work it
/// cannot run. The kind carries the routing only — the entity dispatcher is what processes entity work.
/// </remarks>
public enum WorkflowWorkItemKind
{
	/// <summary>Ordinary workflow work: a batch of messages addressed to one workflow instance.</summary>
	Workflow,

	/// <summary>Durable-entity work. Routed away from the workflow dispatcher to the entity dispatcher.</summary>
	Entity,
}
