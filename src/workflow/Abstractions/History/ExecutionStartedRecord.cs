// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.History;

/// <summary>
/// Records that a workflow instance's execution began.
/// </summary>
/// <remarks>
/// Carries <see cref="TraceParent"/>/<see cref="TraceState"/>: plain W3C strings rather than a bespoke
/// correlation object, so a persisted execution can be re-parented into the trace that started it. The record
/// has no <c>Correlation</c> or <c>GenerateNewTrace</c> field; the golden that pins this event carries a
/// <c>generateNewTrace</c> field that the record does not model.
/// </remarks>
public sealed class ExecutionStartedRecord : WorkflowEvent
{
	/// <inheritdoc/>
	public override WorkflowEventType EventType => WorkflowEventType.ExecutionStarted;

	/// <summary>Gets the serialized input this execution started with, or <see langword="null"/> if none was supplied.</summary>
	public string? Input { get; init; }

	/// <summary>Gets the workflow's registered name, when this event is used to create a new (sub-)workflow instance.</summary>
	public string? Name { get; init; }

	/// <summary>Gets the workflow's registered version, when this event is used to create a new (sub-)workflow instance.</summary>
	public string? Version { get; init; }

	/// <summary>Gets the identity of the workflow instance this execution belongs to.</summary>
	[JsonPropertyName("orchestrationInstance")]
	public WorkflowInstanceId? Instance { get; init; }

	/// <summary>Gets the parent workflow that created this instance, if it is a sub-workflow.</summary>
	[JsonPropertyName("parentInstance")]
	public ParentWorkflowInfo? Parent { get; init; }

	/// <summary>Gets the user-supplied, queryable key/value tags attached to this instance.</summary>
	public IReadOnlyDictionary<string, string>? Tags { get; init; }

	/// <summary>Gets the UTC instant this execution was scheduled to start, or <see langword="null"/> if it started as soon as claimed.</summary>
	/// <remarks>
	/// Not copied forward by continue-as-new or by a sub-workflow's own <see cref="ExecutionStartedRecord"/> --
	/// both mint a fresh execution that starts immediately, never a deferred one. A rewind clone is the one
	/// exception, since it reconstructs the same original start faithfully under a new execution id.
	/// </remarks>
	public DateTime? ScheduledStartTime { get; init; }

	/// <summary>Gets the UTC instant this execution must finish by, or <see langword="null"/> for none.</summary>
	/// <remarks>
	/// Not copied forward by continue-as-new -- each generation has no deadline until its own body calls
	/// <c>SetDeadline</c>, mirroring <see cref="ScheduledStartTime"/>'s own "each generation starts fresh"
	/// precedent.
	/// </remarks>
	public DateTime? Deadline { get; init; }

	/// <summary>Gets the W3C <c>traceparent</c> of the operation that started this execution, or <see langword="null"/> if it was started outside a trace.</summary>
	/// <remarks>
	/// A plain string rather than a <see cref="System.Diagnostics.ActivityContext"/>: that is a non-nullable
	/// struct, so the serializer's write-when-not-null rule could not omit it, and its trace/span ids expose no
	/// public instance properties — it would serialize as <c>{}</c> and could not be read back.
	/// <para>
	/// <see langword="init"/>-only, and that is load-bearing. A rewind shares the same event instances between the
	/// terminal execution's history and the new execution's seed, which is only safe because no code mutates an
	/// event after construction.
	/// </para>
	/// </remarks>
	public string? TraceParent { get; init; }

	/// <inheritdoc cref="StepScheduledRecord.TraceState"/>
	public string? TraceState { get; init; }

	/// <summary>Gets the ids of the executions this one was rewound from, oldest first, or <see langword="null"/> if it was not rewound.</summary>
	/// <remarks>
	/// A task still outstanding at a rewind is answered at the execution that asked for it. These ids let this
	/// execution take that answer instead of dropping it as stale. Not copied forward by continue-as-new: task ids
	/// start again there, so an earlier answer would complete an unrelated task.
	/// </remarks>
	public IReadOnlyList<string>? RewoundFromExecutionIds { get; init; }

	/// <summary>Gets the ids of the executions this one was run again from a task of, and of those they were rewound from, or <see langword="null"/> if it was not run again.</summary>
	/// <remarks>
	/// Names the executions kept history was written by, so that a sub-workflow instance id the engine assigned is
	/// recognized as one. Unlike <see cref="RewoundFromExecutionIds"/> it lets no message addressed to them through.
	/// Not copied forward by continue-as-new.
	/// </remarks>
	public IReadOnlyList<string>? RerunFromExecutionIds { get; init; }

	/// <summary>Gets the execution id <c>NewGuid</c> derives its values from, or <see langword="null"/> for this execution's own.</summary>
	/// <remarks>
	/// Set when the execution replaces another through a rewind or a run again from one of its tasks, which keep the
	/// original's identifiers. Continue-as-new does not copy it.
	/// </remarks>
	public string? GuidSeed { get; init; }

	/// <summary>Gets a value indicating whether the instance this execution belongs to is hidden.</summary>
	/// <value><see langword="true"/> if the instance is hidden; otherwise, <see langword="false"/>.</value>
	/// <remarks>
	/// Continue-as-new, a rewind and a run again from a task all copy it. The wire form carries it only when it is
	/// <see langword="true"/>, so a record written without it reads as <see langword="false"/>.
	/// </remarks>
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
	public bool IsHidden { get; init; }

	/// <summary>Gets the fairness key of the instance this execution belongs to, or <see langword="null"/> when it has none.</summary>
	/// <remarks>
	/// The tenant id the host set. Continue-as-new, a rewind and a run again from a task all copy it. It is stored and shown in clear text, also when payload encryption is on, so it must hold no personal data or secret. The
	/// empty string reads as <see langword="null"/>, which the wire form leaves out.
	/// </remarks>
	public string? FairnessKey { get; init => field = string.IsNullOrEmpty(value) ? null : value; }
}
