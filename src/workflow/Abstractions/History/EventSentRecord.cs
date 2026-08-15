// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.History;

/// <summary>
/// Records that an external event was sent to another workflow instance.
/// </summary>
public sealed class EventSentRecord : WorkflowEvent
{
	/// <inheritdoc/>
	public override WorkflowEventType EventType => WorkflowEventType.EventSent;

	/// <summary>Gets the identifier of the workflow instance the event was sent to.</summary>
	public required string InstanceId { get; init; }

	/// <summary>Gets the event's name.</summary>
	public required string Name { get; init; }

	/// <summary>Gets the event's serialized payload, or <see langword="null"/> if none was supplied.</summary>
	public string? Input { get; init; }
}
