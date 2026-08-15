// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.History;

/// <summary>
/// Records that an external event was raised into this workflow instance.
/// </summary>
public sealed class EventRaisedRecord : WorkflowEvent
{
	/// <inheritdoc/>
	public override WorkflowEventType EventType => WorkflowEventType.EventRaised;

	/// <summary>Gets the event's name.</summary>
	public required string Name { get; init; }

	/// <summary>Gets the event's serialized payload, or <see langword="null"/> if none was supplied.</summary>
	public string? Input { get; init; }

	/// <summary>Gets the UTC instant before which this event must not be delivered, or <see langword="null"/> to deliver it as soon as possible.</summary>
	/// <remarks>
	/// A delayed signal. The store enqueues the message invisible until this instant, exactly as it does a timer —
	/// which is the only mechanism there is, since a message that is merely held in memory does not survive the
	/// process that is holding it.
	/// <para>
	/// Carried on the record rather than derived from the event name where it is enqueued. A durable entity may
	/// address a delayed operation as <c>op@{iso-timestamp}</c>, but decoding that is the entity dispatcher's
	/// business — the transport's job is only to honour a delivery time it has been given.
	/// </para>
	/// </remarks>
	public DateTime? DeliverAt { get; init; }

	/// <summary>Gets the W3C <c>traceparent</c> of the turn that raised this event, or <see langword="null"/> if it was raised outside a trace.</summary>
	/// <remarks>
	/// Read back as an <see cref="System.Diagnostics.ActivityLink"/> on the turn span that observes the event,
	/// not as its parent: the raising turn does not wait for the receiving one, so a parent/child edge would
	/// misstate the causality. See <see cref="ExecutionStartedRecord.TraceParent"/> for why this is a string.
	/// </remarks>
	public string? TraceParent { get; init; }

	/// <inheritdoc cref="StepScheduledRecord.TraceState"/>
	public string? TraceState { get; init; }
}
