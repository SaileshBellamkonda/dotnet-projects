// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow;

/// <summary>
/// Identifies the parent workflow instance that created a sub-workflow.
/// </summary>
public sealed record ParentWorkflowInfo
{
	/// <summary>Gets the parent workflow's registered name, or <see langword="null"/> when the storage provider that reconstructed this linkage doesn't persist it.</summary>
	/// <remarks>
	/// Not always recoverable: this repo's own <c>WORKFLOW.EXECUTIONS</c> schema persists only the parent's instance,
	/// execution, and task-scheduled linkage (<c>PARENT_INSTANCE_ID</c>/<c>PARENT_EXECUTION_ID</c>/
	/// <c>PARENT_TASK_SCHEDULED_ID</c>) — not the parent's registered name/version — so a <see cref="ParentWorkflowInfo"/>
	/// reconstructed from storage may carry <see langword="null"/> here.
	/// </remarks>
	public string? Name { get; init; }

	/// <summary>Gets the parent workflow's registered version, or <see langword="null"/> when the storage provider that reconstructed this linkage doesn't persist it.</summary>
	/// <remarks>Same recoverability caveat as <see cref="Name"/>.</remarks>
	public string? Version { get; init; }

	/// <summary>Gets the event id of the <see cref="History.SubWorkflowCreatedRecord"/> the parent wrote to create this sub-workflow.</summary>
	/// <remarks>
	/// The property keeps the <c>TaskScheduleId</c> spelling because it is a wire field name, not an
	/// event-type value — unlike the <see cref="History.WorkflowEventType"/> members, the JSON property
	/// names stay pinned so a persisted row still loads.
	/// </remarks>
	public required int TaskScheduleId { get; init; }

	/// <summary>Gets the parent workflow instance's identity.</summary>
	/// <remarks>
	/// The <c>[JsonPropertyName]</c> pin reproduces the wire goldens' <c>orchestrationInstance</c> field name
	/// (see <c>test/workflow/Goldens/WorkflowSnapshot.json</c>'s <c>parentInstance</c> object).
	/// </remarks>
	[JsonPropertyName("orchestrationInstance")]
	public required WorkflowInstanceId Instance { get; init; }
}
