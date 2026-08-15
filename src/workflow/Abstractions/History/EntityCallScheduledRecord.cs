// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.History;

/// <summary>
/// Records that a workflow called a durable-entity operation and is waiting for its reply.
/// </summary>
/// <remarks>
/// <strong>A call is a distinct event type from a signal, deliberately.</strong> A signal is an
/// <see cref="EventSentRecord"/> and completes the moment it is sent; a call parks an awaiter that only a
/// matching <see cref="EntityCallCompletedRecord"/> or <see cref="EntityCallFailedRecord"/> can resolve.
/// Carrying both on one record type discriminated by a nullable field would make editing a signal into a call
/// replay <em>clean</em> — the workflow would then wait forever for a reply the recorded history never asked
/// for, instead of failing as a non-determinism violation.
/// <para>
/// This record travels in both directions: it is written to the caller's history <em>and</em> delivered to the
/// entity as the message that asks for the operation. The entity tells a call from a signal by this type alone,
/// which is what lets it know a reply is owed.
/// </para>
/// </remarks>
public sealed class EntityCallScheduledRecord : WorkflowEvent
{
	/// <inheritdoc/>
	public override WorkflowEventType EventType => WorkflowEventType.EntityCallScheduled;

	/// <summary>Gets the target entity's instance id, in <c>@name@key</c> form.</summary>
	public required string InstanceId { get; init; }

	/// <summary>Gets the operation to invoke on the entity.</summary>
	public required string Name { get; init; }

	/// <summary>Gets the operation's serialized input, or <see langword="null"/> if it carries none.</summary>
	public string? Input { get; init; }

	/// <summary>Gets the instance id the reply must be delivered to.</summary>
	/// <remarks>Set on the copy sent to the entity; the entity has no other way to know who asked.</remarks>
	public string? ReplyToInstanceId { get; init; }

	/// <summary>Gets the execution id the reply must be delivered to.</summary>
	/// <remarks>
	/// <strong>The execution, not just the instance — this is what makes a stale reply safe.</strong> Task ids
	/// restart at zero in every new execution, so a reply that arrives after the caller continued as new would
	/// otherwise resolve whatever the new generation happens to have scheduled under the same id. Addressing the
	/// reply to the execution that asked lets the dispatcher's stale-message rule drop it instead.
	/// </remarks>
	public string? ReplyToExecutionId { get; init; }

	/// <summary>Gets the UTC instant before which this message must not be delivered, or <see langword="null"/> to deliver it as soon as possible.</summary>
	/// <remarks>Set when an entity defers a message it cannot act on yet — one addressed to an entity already inside somebody else's critical section. Without it the deferral would be re-delivered immediately and spin.</remarks>
	public DateTime? DeliverAt { get; init; }

	/// <summary>Gets the trace context to link the entity's batch back to the calling turn, in W3C <c>traceparent</c> form.</summary>
	public string? TraceParent { get; init; }

	/// <summary>Gets the W3C <c>tracestate</c> accompanying <see cref="TraceParent"/>.</summary>
	public string? TraceState { get; init; }
}
