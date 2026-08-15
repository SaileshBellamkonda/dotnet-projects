// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Contracts;

/// <summary>The recent runs of one workflow.</summary>
internal sealed record WorkflowRunsResponse
{
	/// <summary>Gets the workflow name that was asked for.</summary>
	public required string Name { get; init; }

	/// <summary>Gets the runs, newest first: the current execution of each instance of the name.</summary>
	public required IReadOnlyList<WorkflowRunResponse> Runs { get; init; }
}

/// <summary>One run of a workflow.</summary>
internal sealed record WorkflowRunResponse
{
	/// <summary>Gets the instance identifier.</summary>
	public required string InstanceId { get; init; }

	/// <summary>Gets the identifier of the execution this describes.</summary>
	public string? ExecutionId { get; init; }

	/// <summary>Gets the workflow version, when one was recorded.</summary>
	public string? Version { get; init; }

	/// <summary>Gets the execution's runtime status.</summary>
	public required WorkflowStatus Status { get; init; }

	/// <summary>Gets when the execution was created.</summary>
	public required DateTime CreatedTime { get; init; }

	/// <summary>Gets when the execution completed, when it has.</summary>
	public DateTime? CompletedTime { get; init; }

	/// <summary>Gets the step names the execution asked for, in the order first asked for, and where each stands.</summary>
	public required IReadOnlyList<WorkflowRunStepResponse> Steps { get; init; }

	/// <summary>Gets a value indicating whether the history is longer than what was read, so steps may be missing or out of date.</summary>
	public required bool IsTruncated { get; init; }
}

/// <summary>Where one step name of a run stands: its latest call.</summary>
internal sealed record WorkflowRunStepResponse
{
	/// <summary>Gets the step name.</summary>
	public required string Name { get; init; }

	/// <summary>Gets <c>Completed</c> or <c>Failed</c>, or <c>Scheduled</c> for a call that has no answer yet.</summary>
	public required string State { get; init; }
}
