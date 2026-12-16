// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Client;

/// <summary>A task that would run again.</summary>
public sealed record RerunTaskResponse
{
	/// <summary>Gets the sequence number, in the history run again, of the record that scheduled the task.</summary>
	public required long SequenceNumber { get; init; }

	/// <summary>Gets the task's id.</summary>
	public required int TaskId { get; init; }

	/// <summary>Gets the kind of record that scheduled the task, as a <see cref="WorkflowHistoryEventResponse.EventType"/>.</summary>
	/// <remarks><c>StepScheduled</c>, <c>SubWorkflowCreated</c>, <c>EntityCallScheduled</c> or <c>ApprovalRequested</c>.</remarks>
	public required string Kind { get; init; }

	/// <summary>Gets the step or sub-workflow name, the entity operation name, or the approving group's name.</summary>
	public required string Name { get; init; }
}
