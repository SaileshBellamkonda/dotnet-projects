// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Ui.History;

/// <summary>One item of a <see cref="RunGraph"/>.</summary>
/// <remarks>
/// <see cref="Input"/> and <see cref="Output"/> are the serialized strings the history records hold. The engine's
/// payload serializer is pluggable, so they are not necessarily JSON.
/// </remarks>
public sealed record RunGraphNode
{
	/// <summary>
	/// Gets the node's key: the sequence number of the history event that introduced it, or
	/// <see cref="RunGraph.START_NODE_ID"/> or <see cref="RunGraph.END_NODE_ID"/>. It does not change as the history grows.
	/// </summary>
	public required long Id { get; init; }

	/// <summary>Gets what the node stands for.</summary>
	public required RunGraphNodeKind Kind { get; init; }

	/// <summary>Gets the node's state.</summary>
	public required RunGraphNodeState State { get; init; }

	/// <summary>
	/// Gets the workflow, step, sub-workflow, entity operation or event name, or the group an approval asked;
	/// <see langword="null"/> for a timer or a lock.
	/// </summary>
	public string? Name { get; init; }

	/// <summary>Gets the version of the workflow, step or sub-workflow, when one was recorded.</summary>
	public string? Version { get; init; }

	/// <summary>
	/// Gets the id the work was scheduled under: the event id of the record that introduced the node, which is unique
	/// within an execution. <see langword="null"/> for a node no such record introduced.
	/// </summary>
	public int? TaskId { get; init; }

	/// <summary>
	/// Gets which attempt of a retried call a step is, counting from one, or <see langword="null"/> when history records
	/// none: a step no retry policy applied to, or one recorded without the number.
	/// </summary>
	public int? Attempt { get; init; }

	/// <summary>Gets the name of the limit a step was scheduled under.</summary>
	/// <value>The name, or <see langword="null"/> for a step without a limit and for any other node.</value>
	public string? LimitName { get; init; }

	/// <summary>Gets the key of the limit a step was scheduled under.</summary>
	/// <value>The key, or <see langword="null"/> when the limit has none.</value>
	public string? LimitKey { get; init; }

	/// <summary>Gets the fairness key a step was scheduled with.</summary>
	/// <value>The key, or <see langword="null"/> when none is recorded.</value>
	public string? FairnessKey { get; init; }

	/// <summary>
	/// Gets the <see cref="Id"/> of the failed step this one is the next attempt of, when history lets one be told.
	/// </summary>
	public long? PreviousAttemptId { get; init; }

	/// <summary>Gets the instance id of the sub-workflow or of the called entity.</summary>
	public string? TargetInstanceId { get; init; }

	/// <summary>
	/// Gets the id of the execution that took over from this one. Only a
	/// <see cref="RunGraphNodeKind.ContinuedAsNew"/> node carries it, and only when the caller of
	/// <see cref="RunGraphBuilder.Build"/> supplied it, because history does not record it.
	/// </summary>
	public string? NextExecutionId { get; init; }

	/// <summary>Gets the entities of an entity lock; empty for every other kind.</summary>
	public IReadOnlyList<string> LockSet { get; init; } = [];

	/// <summary>
	/// Gets the id of an approval, which a decision names. An approval that is asked again, as a rewind or a re-run
	/// does, has a new one.
	/// </summary>
	public string? ApprovalId { get; init; }

	/// <summary>Gets what an approval asked its group to decide. It is plain text, never markup.</summary>
	public string? Description { get; init; }

	/// <summary>Gets why an approval was decided as it was, when a reason was given.</summary>
	public string? DecisionReason { get; init; }

	/// <summary>Gets who decided an approval, when somebody was named.</summary>
	public string? DecidedBy { get; init; }

	/// <summary>Gets the serialized input.</summary>
	public string? Input { get; init; }

	/// <summary>Gets the serialized result, event payload or workflow output.</summary>
	public string? Output { get; init; }

	/// <summary>Gets what history records about a failure.</summary>
	public RunGraphFailure? Failure { get; init; }

	/// <summary>Gets the sequence number of the history event that introduced the node and holds its input.</summary>
	public long? SequenceNumber { get; init; }

	/// <summary>Gets the sequence number of the history event that holds the node's outcome.</summary>
	public long? OutcomeSequenceNumber { get; init; }

	/// <summary>Gets when the work was scheduled or the approval asked for; <see langword="null"/> when history does not record it.</summary>
	public DateTimeOffset? StartedAt { get; init; }

	/// <summary>Gets when the node finished; for a lock, when it was released.</summary>
	public DateTimeOffset? EndedAt { get; init; }

	/// <summary>Gets when a timer, or the timeout of an event wait, is due, or when an approval expires.</summary>
	public DateTimeOffset? DueAt { get; init; }

	/// <summary>Gets the execution deadline; only the start node carries one.</summary>
	public RunGraphDeadline? Deadline { get; init; }
}
