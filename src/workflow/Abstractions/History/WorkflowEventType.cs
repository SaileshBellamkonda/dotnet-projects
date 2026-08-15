// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.History;

/// <summary>
/// Discriminates the concrete kind of a <see cref="WorkflowEvent"/> recorded in a workflow's history.
/// </summary>
/// <remarks>
/// <para>
/// Every member name is a wire value: it is the discriminator persisted in a serialized
/// <see cref="WorkflowEvent"/>'s <c>eventType</c> JSON field, and renaming one is a history-format break.
/// The spellings follow this repo's own Workflow/Step vocabulary; <c>Execution*</c> members use "execution"
/// because it is a first-party concept here.
/// </para>
/// <para>
/// Only the <em>names</em> reach storage — <c>WORKFLOW.HISTORY.PAYLOAD</c> holds the serialized event, and the
/// type-level converter writes this enum as a string. No member declares an explicit value, so the ordinals are
/// positional and free to shift; <c>WorkflowEventTypeTests</c> pins the order anyway, because a reordering is
/// almost always an accident and the ordinals do leak into in-memory comparisons.
/// </para>
/// <para>
/// <see cref="ExecutionFailed"/> is intentionally class-less — execution failure is represented by an
/// <see cref="ExecutionCompleted"/>-typed event carrying a populated failure detail. The type-level <see cref="JsonConverterAttribute"/> makes the string contract self-declared, matching
/// <see cref="WorkflowStatus"/>'s convention.
/// </para>
/// </remarks>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum WorkflowEventType
{
	/// <summary>A workflow instance began executing.</summary>
	ExecutionStarted,

	/// <summary>A workflow instance finished executing (successfully or otherwise).</summary>
	ExecutionCompleted,

	/// <summary>Class-less: execution failure is represented via <see cref="ExecutionCompleted"/>.</summary>
	ExecutionFailed,

	/// <summary>A workflow instance was terminated by an explicit termination request.</summary>
	ExecutionTerminated,

	/// <summary>A step was scheduled for execution.</summary>
	StepScheduled,

	/// <summary>A scheduled step completed successfully.</summary>
	StepCompleted,

	/// <summary>A scheduled step failed.</summary>
	StepFailed,

	/// <summary>A sub-workflow instance was created.</summary>
	SubWorkflowCreated,

	/// <summary>A sub-workflow instance completed successfully.</summary>
	SubWorkflowCompleted,

	/// <summary>A sub-workflow instance failed.</summary>
	SubWorkflowFailed,

	/// <summary>A durable timer was created.</summary>
	TimerCreated,

	/// <summary>A durable timer fired.</summary>
	TimerFired,

	/// <summary>A dispatch turn began processing a batch of messages.</summary>
	TurnStarted,

	/// <summary>A dispatch turn finished processing a batch of messages.</summary>
	TurnCompleted,

	/// <summary>An external event was sent to another workflow instance.</summary>
	EventSent,

	/// <summary>An external event was raised into this workflow instance.</summary>
	EventRaised,

	/// <summary>The workflow continued as a new execution.</summary>
	ContinueAsNew,

	/// <summary>The workflow instance's execution was suspended.</summary>
	ExecutionSuspended,

	/// <summary>The workflow instance's execution resumed after being suspended.</summary>
	ExecutionResumed,

	/// <summary>The workflow instance was rewound to an earlier point in its history.</summary>
	ExecutionRewound,

	/// <summary>A workflow called a durable-entity operation and is waiting for its reply.</summary>
	/// <remarks>
	/// Appended, and appended for a reason: the discriminator is serialized by name
	/// (<see cref="System.Text.Json.Serialization.JsonStringEnumConverter"/>), so a member's ordinal is not part
	/// of the wire format and adding one shifts nothing already written.
	/// <para>
	/// <strong>It is still a wire change on the read side.</strong> A worker whose binary predates these members
	/// throws out of the converter on a history row or message that carries one, and that failure is not
	/// retryable — it abandons and re-claims. Roll every worker forward before anything starts emitting entity
	/// calls.
	/// </para>
	/// </remarks>
	EntityCallScheduled,

	/// <summary>A called durable-entity operation completed and returned its reply.</summary>
	EntityCallCompleted,

	/// <summary>A called durable-entity operation did not complete.</summary>
	EntityCallFailed,

	/// <summary>A workflow asked a durable entity to enter a critical section, or an entity is holding one.</summary>
	EntityLockRequested,

	/// <summary>Every entity in a critical section is locked and the caller may proceed.</summary>
	EntityLockGranted,

	/// <summary>A workflow released one entity from a critical section.</summary>
	EntityLockReleased,

	/// <summary>An operator force-released one entity from a critical section, from outside the workflow that acquired it.</summary>
	/// <remarks>
	/// Appended, and appended for a reason: the discriminator is serialized by name, so a member's ordinal is not
	/// part of the wire format and adding one shifts nothing already written. It is still a wire change on the
	/// read side — a worker whose binary predates this member throws out of the converter on a history row or
	/// message that carries it. Roll every worker forward before anything starts emitting force-releases.
	/// </remarks>
	EntityLockForceReleased,

	/// <summary>A workflow's <c>GetVersion</c> call pinned a version value for a version key, on its first evaluation.</summary>
	/// <remarks>
	/// Appended, and appended for a reason: the discriminator is serialized by name, so a member's ordinal is not
	/// part of the wire format and adding one shifts nothing already written. It is still a wire change on the
	/// read side — a worker whose binary predates this member throws out of the converter on a history row or
	/// message that carries it. Roll every worker forward before anything starts emitting version records.
	/// </remarks>
	VersionRecorded,

	/// <summary>A workflow asked a group for an approval.</summary>
	/// <remarks>
	/// Appended, and appended for a reason: the discriminator is serialized by name, so a member's ordinal is not
	/// part of the wire format and adding one shifts nothing already written. It is still a wire change on the
	/// read side — a worker whose binary predates this member throws out of the converter on a history row or
	/// message that carries it. Roll every worker forward before anything asks for an approval. The same holds for
	/// <see cref="ApprovalResolved"/> and <see cref="ApprovalCanceled"/>.
	/// </remarks>
	ApprovalRequested,

	/// <summary>An approval was decided, or expired.</summary>
	ApprovalResolved,

	/// <summary>A workflow withdrew an approval nobody had decided.</summary>
	ApprovalCanceled,

	/// <summary>A finished execution was run again from one of its tasks.</summary>
	/// <remarks>
	/// Appended, and appended for a reason: the discriminator is serialized by name, so a member's ordinal is not part
	/// of the wire format and adding one shifts nothing already written. It is still a wire change on the read side — a
	/// worker whose binary predates this member throws out of the converter on a history row or message that carries it.
	/// Roll every worker forward before asking for a run again.
	/// </remarks>
	ExecutionRerun,
}
