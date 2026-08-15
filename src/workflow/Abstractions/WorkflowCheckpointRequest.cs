// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow;

/// <summary>
/// Everything a storage provider must persist atomically to checkpoint one dispatched batch of a workflow
/// instance's work.
/// </summary>
/// <remarks>
/// The workflow dispatcher issues exactly one of these per dispatched batch — never one per chained
/// continue-as-new generation within a batch, even when <c>WorkflowRunContext.ContinueAsNew</c>
/// is called more than once before the batch returns to the pump. This is load-bearing, not incidental: the
/// whole chain commits as one unit and
/// "redo everything from scratch on redelivery" is the crash-recovery story, so <see cref="NewExecution"/>,
/// when present, always represents the transition from the execution the dispatcher originally fetched straight
/// to the final generation in the chain — intermediate generations are never independently durable. Dispatchers hand it to a checkpoint
/// delegate rather than calling a storage interface directly, mirroring <c>WorkItemPump&lt;T&gt;</c>'s own
/// delegate-shaped extensibility hooks; <c>WorkflowStoreBinding</c> is what turns that delegate into a call on
/// <c>IWorkflowStore</c>.
/// </remarks>
public sealed record WorkflowCheckpointRequest
{
	/// <summary>Gets the work item this checkpoint completes.</summary>
	/// <remarks>The same instance the dispatcher fetched — a storage provider's own <see cref="WorkflowWorkItem"/> subclass carries whatever lock token/session state it needs to complete the underlying claim.</remarks>
	public required WorkflowWorkItem WorkItem { get; init; }

	/// <summary>Gets the finalized replay state of the execution this checkpoint completes.</summary>
	/// <remarks><see cref="WorkflowReplayState.NewEvents"/> is what a storage provider appends to this execution's persisted history.</remarks>
	public required WorkflowReplayState ReplayState { get; init; }

	/// <summary>Gets the messages to deliver to step work items, produced by this batch.</summary>
	public required IReadOnlyList<WorkflowMessage> StepMessages { get; init; }

	/// <summary>Gets the messages to deliver once their durable timer fires, produced by this batch.</summary>
	public required IReadOnlyList<WorkflowMessage> TimerMessages { get; init; }

	/// <summary>Gets the messages to deliver to other workflow instances (sub-workflow creation, external events), produced by this batch.</summary>
	public required IReadOnlyList<WorkflowMessage> WorkflowMessages { get; init; }

	/// <summary>Gets the approvals to open atomically with this checkpoint: those this batch asked for, or a rewind asks for again.</summary>
	public IReadOnlyList<WorkflowApprovalRequest> OpenedApprovals { get; init; } = [];

	/// <summary>Gets the ids of the approvals to close without a decision: withdrawn, or left behind by an execution that ended or was replaced.</summary>
	public IReadOnlyList<string> ClosedApprovalIds { get; init; } = [];

	/// <summary>Gets the new execution to start atomically with this checkpoint, or <see langword="null"/> if this batch did not continue-as-new or get rewound.</summary>
	public WorkflowNewExecution? NewExecution { get; init; }

	/// <summary>Gets the caller-facing status the workflow reported for itself, or <see langword="null"/> if it reported none.</summary>
	/// <remarks>
	/// Read from the workflow after its body runs, so a long-running workflow can describe its own progress to
	/// whoever is watching — the one piece of instance state the workflow itself authors rather than the engine
	/// deriving it from history. Carried here rather than on the replay state because it is produced fresh each
	/// turn and never replayed: it describes where the workflow is now, not what it did.
	/// </remarks>
	public string? CustomStatus { get; init; }

	/// <summary>Gets the names of the events the workflow is waiting to receive after this batch, or <see langword="null"/> when no turn of it says.</summary>
	/// <remarks>
	/// Read from the replay context once the turn's body has run, and carried here for the reason given on
	/// <see cref="CustomStatus"/>: it describes where the workflow is now and is never replayed. It is
	/// <see langword="null"/> for a batch that ran no turn of the published execution, such as a rewind. See
	/// <see cref="WorkflowSnapshot.PendingEvents"/>.
	/// </remarks>
	public IReadOnlyList<string>? PendingEvents { get; init; }
}
