// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.History;

/// <summary>
/// Asks a durable entity to enter a critical section on a caller's behalf, and — once granted — records that it
/// is in one.
/// </summary>
/// <remarks>
/// <strong>One record, two jobs, deliberately.</strong> It travels as the lock request, and the entity that
/// grants it keeps the very same record in its own history for as long as the lock is held. A separate
/// "lock held" type would carry the same three fields and could disagree with the request that produced it;
/// keeping one means the thing that says <em>who asked</em> is the thing that says <em>who holds</em>.
/// <para>
/// <strong>The entity's history is the only place this can live.</strong> An entity's state is its execution's
/// input, which is the bare user state a store returns verbatim, and custom status is written but never read
/// back into a work item. The dispatcher owns the entity's history outright, so the lock is carried forward in
/// the seed of each rotation.
/// </para>
/// <para>
/// <strong><see cref="LockSet"/> is sorted, and that is what makes the protocol deadlock-free.</strong> Locks
/// are acquired in one canonical order by every caller, so two workflows locking overlapping sets can never each
/// hold what the other needs next. Sorting happens once, at the caller, and every entity in the chain forwards
/// the list in that order. An entity that already holds the section for an earlier request of the same execution
/// leaves itself out of what it forwards, so that a rejection further along does not release it.
/// </para>
/// </remarks>
public sealed class EntityLockRequestedRecord : WorkflowEvent
{
	/// <inheritdoc/>
	public override WorkflowEventType EventType => WorkflowEventType.EntityLockRequested;

	/// <summary>Gets the entity instance ids of the critical section, in the canonical order they are acquired in.</summary>
	public required IReadOnlyList<string> LockSet { get; init; }

	/// <summary>Gets the instance id of the workflow acquiring the lock.</summary>
	/// <remarks>Also the lock's owner once granted: an operation is admitted while the lock is held only if it comes from this instance.</remarks>
	public required string ReplyToInstanceId { get; init; }

	/// <summary>Gets the execution id of the workflow acquiring the lock.</summary>
	public string? ReplyToExecutionId { get; init; }

	/// <summary>Gets the <see cref="WorkflowEvent.EventId"/> of the caller's pending lock request, echoed back on the grant.</summary>
	public required int TaskScheduledId { get; init; }

	/// <summary>Gets the UTC instant before which this message must not be delivered, or <see langword="null"/> to deliver it as soon as possible.</summary>
	/// <remarks>Set when an entity defers a message it cannot act on yet — one addressed to an entity already inside somebody else's critical section. Without it the deferral would be re-delivered immediately and spin.</remarks>
	public DateTime? DeliverAt { get; init; }

	/// <summary>Gets the trace context linking the entity's batch back to the acquiring turn, in W3C <c>traceparent</c> form.</summary>
	public string? TraceParent { get; init; }

	/// <summary>Gets the W3C <c>tracestate</c> accompanying <see cref="TraceParent"/>.</summary>
	public string? TraceState { get; init; }
}
