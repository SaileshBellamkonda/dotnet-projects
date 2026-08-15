// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.History;

/// <summary>
/// Records that every entity in a critical section has been locked, and the caller may proceed.
/// </summary>
/// <remarks>
/// Sent by the <em>last</em> entity in the sorted lock set, not by the first: the request travels the chain and
/// only the entity that has nothing left to forward to knows the whole set is held.
/// </remarks>
public sealed class EntityLockGrantedRecord : WorkflowEvent
{
	/// <inheritdoc/>
	public override WorkflowEventType EventType => WorkflowEventType.EntityLockGranted;

	/// <summary>Gets the <see cref="WorkflowEvent.EventId"/> of the <see cref="EntityLockRequestedRecord"/> this grant answers.</summary>
	public required int TaskScheduledId { get; init; }
}
