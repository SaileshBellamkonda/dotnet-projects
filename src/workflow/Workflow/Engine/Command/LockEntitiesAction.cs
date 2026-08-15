// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine.Command;

/// <summary>
/// Requests exclusive access to a set of durable entities, and waits until every one of them is held.
/// </summary>
/// <remarks><see cref="InstanceIds"/> is already sorted and de-duplicated by the run context — the canonical order is what makes the acquisition chain deadlock-free.</remarks>
public sealed class LockEntitiesAction : WorkflowAction
{
	/// <summary>Gets the entity instance ids to lock, in the canonical order they are acquired in.</summary>
	public required IReadOnlyList<string> InstanceIds { get; init; }
}
