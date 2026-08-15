// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.History;

/// <summary>
/// Records that a called durable-entity operation completed and returned its reply.
/// </summary>
/// <remarks>
/// Delivered to the <em>caller</em>, addressed to the execution that made the call, and matched to its awaiter
/// by <see cref="TaskScheduledId"/> exactly as a step or sub-workflow completion is.
/// </remarks>
public sealed class EntityCallCompletedRecord : WorkflowEvent
{
	/// <inheritdoc/>
	public override WorkflowEventType EventType => WorkflowEventType.EntityCallCompleted;

	/// <summary>Gets the <see cref="WorkflowEvent.EventId"/> of the <see cref="EntityCallScheduledRecord"/> this reply answers.</summary>
	public required int TaskScheduledId { get; init; }

	/// <summary>Gets the operation's serialized reply, or <see langword="null"/> if it returned none.</summary>
	public string? Result { get; init; }
}
