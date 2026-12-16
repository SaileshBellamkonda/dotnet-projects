// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Client;

/// <summary>Asks for a finished execution to be run again from one of its tasks.</summary>
public sealed record RerunWorkflowRequest
{
	/// <summary>Gets the execution the task was picked in. The request is refused if the instance has moved on from it.</summary>
	public required string ExpectedExecutionId { get; init; }

	/// <summary>Gets the <see cref="WorkflowHistoryEventResponse.SequenceNumber"/> of the record that scheduled the picked task.</summary>
	/// <remarks>A step, sub-workflow, entity call or approval.</remarks>
	public required long SequenceNumber { get; init; }

	/// <summary>Gets the operator-supplied reason, recorded in the new execution's history.</summary>
	public string? Reason { get; init; }
}
