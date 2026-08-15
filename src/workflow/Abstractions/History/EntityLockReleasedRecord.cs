// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.History;

/// <summary>
/// Releases one durable entity from a critical section.
/// </summary>
/// <remarks>
/// Sent to every entity in the lock set when the caller leaves the section, and ignored by an entity whose lock
/// is held by somebody else — so a stale release, from a caller whose lock already lapsed and was reclaimed,
/// cannot free a section its successor is relying on. An entity that rejects a lock request sends it too, on the
/// caller's behalf, to the entities that had already taken the section for that request.
/// </remarks>
public sealed class EntityLockReleasedRecord : WorkflowEvent
{
	/// <inheritdoc/>
	public override WorkflowEventType EventType => WorkflowEventType.EntityLockReleased;

	/// <summary>Gets the instance id of the workflow releasing the lock.</summary>
	/// <remarks>Matched against the holder recorded on the entity; a mismatch is ignored rather than obeyed.</remarks>
	public required string LockedBy { get; init; }
}
