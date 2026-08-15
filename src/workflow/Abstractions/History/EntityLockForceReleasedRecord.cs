// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.History;

/// <summary>
/// Releases one durable entity from a critical section on an operator's behalf, from outside the workflow that
/// acquired it.
/// </summary>
/// <remarks>
/// A distinct type from <see cref="EntityLockReleasedRecord"/> rather than a reuse of it, even though the
/// dispatcher applies the identical holder-match check to both: every other control operation in this engine
/// (terminate, suspend, resume, rewind) is its own first-class wire type, and reusing an existing type here would
/// make every future ordinary release indistinguishable, in the entity's own durable history, from an operator's
/// forced override. "Force" describes where this message came from, not a bypass of the one correctness check
/// that protects a legitimate successor's lock.
/// </remarks>
public sealed class EntityLockForceReleasedRecord : WorkflowEvent
{
	/// <inheritdoc/>
	public override WorkflowEventType EventType => WorkflowEventType.EntityLockForceReleased;

	/// <summary>Gets the instance id recorded as the lock's holder at the moment this was queued.</summary>
	/// <remarks>Matched against the holder recorded on the entity, exactly like an ordinary release — a stale or mismatched force-release is ignored rather than obeyed.</remarks>
	public required string LockedBy { get; init; }

	/// <summary>Gets the operator-supplied reason, recorded in the entity's history.</summary>
	public string? Reason { get; init; }
}
