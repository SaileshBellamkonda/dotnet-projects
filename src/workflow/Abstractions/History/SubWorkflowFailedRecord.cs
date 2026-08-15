// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.History;

/// <summary>
/// Records that a sub-workflow instance failed.
/// </summary>
public sealed class SubWorkflowFailedRecord : WorkflowEvent
{
	/// <inheritdoc/>
	public override WorkflowEventType EventType => WorkflowEventType.SubWorkflowFailed;

	/// <summary>Gets the <see cref="WorkflowEvent.EventId"/> of the <see cref="SubWorkflowCreatedRecord"/> this failure corresponds to.</summary>
	public required int TaskScheduledId { get; init; }

	/// <summary>Gets a short, human-readable failure reason.</summary>
	public string? Reason { get; init; }

	/// <summary>Gets additional failure detail text, typically the failing exception's rendered detail.</summary>
	public string? Details { get; init; }

	/// <summary>Gets the structured details of the failure.</summary>
	public FailureDetails? FailureDetails { get; init; }
}
