// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine.Command;

/// <summary>
/// Requests that an external event be sent to another workflow instance.
/// </summary>
public sealed class SendEventAction : WorkflowAction
{
	/// <summary>Gets the identifier of the workflow instance to receive the event.</summary>
	public required string InstanceId { get; init; }

	/// <summary>Gets the event's name.</summary>
	public required string EventName { get; init; }

	/// <summary>Gets the event's serialized payload, or <see langword="null"/> if none was supplied.</summary>
	public string? EventData { get; init; }

	/// <summary>Gets the UTC instant before which the event must not be delivered, or <see langword="null"/> to deliver it as soon as possible.</summary>
	/// <remarks>A durable delay, not a wait: the sending workflow does not block on it, and the message is enqueued invisible until this instant.</remarks>
	public DateTime? DeliverAt { get; init; }
}
