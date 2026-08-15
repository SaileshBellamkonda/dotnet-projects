// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.History;

/// <summary>
/// Records that a called durable-entity operation did not complete, and why.
/// </summary>
/// <remarks>
/// <strong>Every call gets exactly one of this or <see cref="EntityCallCompletedRecord"/>, on every path.</strong>
/// An operation that threw, an entity whose name no worker has registered, an instance id that does not parse —
/// each still owes the caller an answer, because the caller is parked on an awaiter that nothing else can
/// resolve and the batch's messages are consumed either way. Silence here is not a failed call; it is a workflow
/// that stays <c>Running</c> for the rest of the deployment's life.
/// </remarks>
public sealed class EntityCallFailedRecord : WorkflowEvent
{
	/// <inheritdoc/>
	public override WorkflowEventType EventType => WorkflowEventType.EntityCallFailed;

	/// <summary>Gets the <see cref="WorkflowEvent.EventId"/> of the <see cref="EntityCallScheduledRecord"/> this failure answers.</summary>
	public required int TaskScheduledId { get; init; }

	/// <summary>Gets a short, human-readable failure reason.</summary>
	public string? Reason { get; init; }

	/// <summary>Gets the structured details of the failure.</summary>
	public FailureDetails? FailureDetails { get; init; }
}
