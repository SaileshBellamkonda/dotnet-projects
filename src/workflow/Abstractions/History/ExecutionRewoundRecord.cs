// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.History;

/// <summary>
/// Records that a workflow instance was rewound to an earlier point in its history.
/// </summary>
/// <remarks>
/// <see cref="ParentExecutionId"/>/<see cref="InstanceId"/> are populated only on the rewind message sent to a
/// <em>child</em> sub-workflow as part of rewinding its parent — chaining the child's own
/// rewound execution back to the parent execution and instance that triggered it. Both are <see langword="null"/>
/// on the rewind event recorded directly against the instance the rewind request targeted.
/// </remarks>
public sealed class ExecutionRewoundRecord : WorkflowEvent
{
	/// <inheritdoc/>
	public override WorkflowEventType EventType => WorkflowEventType.ExecutionRewound;

	/// <summary>Gets the caller-supplied rewind reason, or <see langword="null"/> if none was supplied.</summary>
	public string? Reason { get; init; }

	/// <summary>Gets the execution id of the parent workflow that triggered this rewind, when this event targets a child sub-workflow.</summary>
	public string? ParentExecutionId { get; init; }

	/// <summary>Gets the instance id this rewind targets, when this event was sent to a child sub-workflow rather than recorded directly against its own instance.</summary>
	public string? InstanceId { get; init; }

	/// <summary>Gets the W3C <c>traceparent</c> of the operation that requested this rewind, or <see langword="null"/> if it was requested outside a trace.</summary>
	/// <remarks>
	/// This is what re-roots a rewound execution. The seed execution's
	/// <see cref="ExecutionStartedRecord.TraceParent"/> is taken from here rather than carried forward from the
	/// original start, so a rewind's turns hang off the rewind the operator actually requested instead of off a
	/// span that ended before they asked for it. See <see cref="ExecutionStartedRecord.TraceParent"/> for why this
	/// is a string.
	/// </remarks>
	public string? TraceParent { get; init; }

	/// <inheritdoc cref="StepScheduledRecord.TraceState"/>
	public string? TraceState { get; init; }
}
