// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.History;

/// <summary>
/// Records that a sub-workflow instance completed successfully.
/// </summary>
public sealed class SubWorkflowCompletedRecord : WorkflowEvent
{
	/// <inheritdoc/>
	public override WorkflowEventType EventType => WorkflowEventType.SubWorkflowCompleted;

	/// <summary>Gets the <see cref="WorkflowEvent.EventId"/> of the <see cref="SubWorkflowCreatedRecord"/> this completion corresponds to.</summary>
	public required int TaskScheduledId { get; init; }

	/// <summary>Gets the sub-workflow's serialized result, or <see langword="null"/> if it produced none.</summary>
	public string? Result { get; init; }
}
