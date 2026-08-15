// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// Everything one dispatched batch changed, to be applied as a single atomic act.
/// </summary>
/// <remarks>
/// This is the engine's most important contract with a store. Appending history, consuming the messages that
/// produced it, enqueuing what the turn decided to send, and updating the visible state must all commit together
/// or not at all — any partial application either replays work already done or loses work already acknowledged.
/// <para>
/// Outbound messages are split three ways rather than pooled because stores route them to different queues with
/// different visibility rules: workflow messages are immediately claimable, timer messages carry a future
/// <see cref="WorkflowOutboundMessage.AvailableAt"/>, and step messages feed a separately-leased queue.
/// </para>
/// <para>
/// <see cref="State"/> is a live <see cref="WorkflowSnapshot"/> while the history and messages around it are
/// opaque envelopes. That asymmetry is deliberate, and it is the boundary rule for this whole SPI: a store reads
/// <em>inside</em> the snapshot — indexing its status, filtering on its timestamps, paginating by its instance
/// id — so it must be a model type the store can interpret, whereas history and message payloads are only ever
/// written and read back verbatim.
/// </para>
/// </remarks>
public sealed record WorkflowStoreCheckpoint
{
	/// <summary>Gets the instance being checkpointed.</summary>
	public required string InstanceId { get; init; }

	/// <summary>Gets the execution the new history belongs to — the final generation when a batch chained continue-as-new.</summary>
	public required string ExecutionId { get; init; }

	/// <summary>Gets that execution's creation timestamp, identifying the execution row this checkpoint writes to.</summary>
	/// <remarks>
	/// Identity, not a fence. The lease token is what rejects a stale checkpoint; this value selects (and, for a
	/// new execution, creates) the row. Passing one that does not match an existing execution therefore writes a
	/// <em>different</em> execution rather than failing, which is why it is echoed from the claim rather than
	/// recomputed.
	/// </remarks>
	public required DateTime ExecutionCreatedAt { get; init; }

	/// <summary>Gets the lease token proving ownership of the claim this checkpoint completes.</summary>
	public required string LockToken { get; init; }

	/// <summary>Gets the history events to append, in order.</summary>
	/// <remarks>
	/// Sequence numbers are caller-assigned and contiguous from the execution's existing high-water mark, so a
	/// provider can insert on the primary key <c>(instance, execution, sequence)</c> and ignore a conflict.
	/// <strong>Applying the same checkpoint twice must append no new rows</strong> — a redelivered work item is
	/// normal, not exceptional, and a provider without this property duplicates history on every retry.
	/// </remarks>
	public required IReadOnlyList<WorkflowHistoryEnvelope> NewHistoryEvents { get; init; }

	/// <summary>Gets the identifiers of the claimed messages this batch consumed.</summary>
	public required IReadOnlyList<string> ConsumedMessageIds { get; init; }

	/// <summary>Gets the messages to enqueue for immediate workflow delivery.</summary>
	public required IReadOnlyList<WorkflowOutboundMessage> WorkflowMessages { get; init; }

	/// <summary>Gets the messages to enqueue with a future visibility time — the durable timers this turn created.</summary>
	public required IReadOnlyList<WorkflowOutboundMessage> TimerMessages { get; init; }

	/// <summary>Gets the step-scheduling messages to enqueue.</summary>
	public required IReadOnlyList<WorkflowOutboundMessage> StepMessages { get; init; }

	/// <summary>Gets the approvals this checkpoint opens and closes, or <see langword="null"/> when it concerns none.</summary>
	/// <remarks>
	/// Applied atomically with everything else here, by the rules of <see cref="IWorkflowApprovalStore"/>. Those include
	/// closing every pending approval of the instance that this checkpoint does not itself open whenever it publishes a
	/// terminal status or supersedes an execution: the engine names the ones it can, but names none when it fails an
	/// instance whose history it cannot read. The engine hands approvals to open only to a store that implements that
	/// facet, and refuses to otherwise, since a store that ignored them would leave the workflow waiting forever.
	/// </remarks>
	public WorkflowStoreApprovalChanges? Approvals { get; init; }

	/// <summary>Gets the instance state to make visible to queries after this batch, or <see langword="null"/> to leave it untouched.</summary>
	/// <remarks>
	/// <see langword="null"/> means "consume and enqueue, but publish nothing": apply the message and history
	/// effects and leave the instance's visible state exactly as it was.
	/// <para>
	/// It is not a rare case. The engine discards a batch whose history is corrupt, and one addressed to an
	/// instance that has been purged — and both must still consume their messages, or the same batch is
	/// redelivered forever. Neither has an execution to describe, so there is no state to publish. A provider
	/// must therefore <strong>skip its state write entirely</strong> rather than writing defaults: an upsert on
	/// the purged-instance path would resurrect a row that was deliberately deleted.
	/// </para>
	/// <para>
	/// The engine publishes none either for a finished execution it leaves in place, having refused to run it again or
	/// discarded what reached it. Such a checkpoint can still carry history, and what the execution published, its custom
	/// status included, stays.
	/// </para>
	/// <para>
	/// Nor does it publish one for an entity batch it parks, because it cannot run the entity. An entity's custom status
	/// is what says that it exists and who holds its lock, and it stays. A parked batch that releases that lock is the
	/// exception: it supersedes the execution, carrying the state over and publishing a status without the lock.
	/// </para>
	/// </remarks>
	public WorkflowSnapshot? State { get; init; }

	/// <summary>Gets the execution this checkpoint supersedes, or <see langword="null"/> when it stays within one execution.</summary>
	/// <remarks>
	/// Non-null for both of the transitions that mint a new execution — continue-as-new and rewind — which a
	/// store applies identically: close the prior execution, open <see cref="ExecutionId"/>, seed it with
	/// <see cref="NewHistoryEvents"/>. The closed execution waits for nothing from then on: a store reads its
	/// <see cref="WorkflowSnapshot.PendingEvents"/> back as empty.
	/// <para>
	/// <em>Which</em> of the two it was is deliberately not carried here, because no store behaviour depends on
	/// it. One consequence is worth knowing rather than discovering: a provider that marks the superseded
	/// execution's status will mark a rewound-from execution as continued-as-new, since that is the only
	/// transition it can see.
	/// </para>
	/// </remarks>
	public PriorWorkflowExecution? ContinuedFrom { get; init; }
}
