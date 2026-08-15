// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow;

/// <summary>
/// One claimed, in-flight unit of workflow dispatch work: an instance's accumulated replay state, plus the
/// new messages that triggered this dispatch turn.
/// </summary>
/// <remarks>
/// Sealed: the lock token, execution-created-at and consumed-message-ids are first-class properties here. The SPI
/// hands providers a plain instance, so there is nothing for a subclass to add.
/// <para>
/// There is no opt-out for restoring the original runtime state during completion: every provider this repo ships
/// restores it. The trace context lives on the history <em>records</em> as W3C strings
/// (<see cref="History.ExecutionStartedRecord.TraceParent"/> and its siblings), reachable from here
/// through <see cref="ReplayState"/>, so a work item needs no trace member of its own. It also has no
/// extended-session <c>Session</c>/<c>Cursor</c> members: <c>WorkflowReplayExecutor</c> is single-shot and has no
/// incremental-resume path, so there is no consumer that could use them — see that type's remarks for the
/// session/scope-lifetime design that would have to land first.
/// </para>
/// </remarks>
public sealed class WorkflowWorkItem
{
	/// <summary>Gets the instance id this work item's replay state and new messages belong to.</summary>
	public required string InstanceId { get; set; }

	/// <summary>Gets or sets the execution this batch of messages applies to.</summary>
	/// <remarks>
	/// The claim is the authority on which generation the batch belongs to, so this is carried through to the
	/// checkpoint rather than re-read — asking the store for the instance's "current" execution would race a
	/// continue-as-new committed between claiming and checkpointing.
	/// </remarks>
	public string ExecutionId { get; set; } = string.Empty;

	/// <summary>Gets or sets that execution's creation timestamp, echoed back on checkpoint to address the same execution row.</summary>
	public DateTime ExecutionCreatedAt { get; set; }

	/// <summary>Gets or sets the lease token proving ownership of this claim.</summary>
	/// <remarks>Presented on every operation that acts on this claim, so a store can reject a worker whose lease has already been reassigned.</remarks>
	public string LockToken { get; set; } = string.Empty;

	/// <summary>Gets or sets the identifiers of every message this claim delivered.</summary>
	/// <remarks>
	/// <strong>Every</strong> claimed message, including those reconciliation drops. A checkpoint that consumed
	/// only the messages it acted on would leave the rest queued to be redelivered forever.
	/// </remarks>
	public IReadOnlyList<string> ConsumedMessageIds { get; set; } = [];

	/// <summary>Gets or sets the UTC instant this work item's lease expires.</summary>
	public DateTime LockedUntilUtc { get; set; }

	/// <summary>Gets or sets how many consecutive times this instance has been claimed without a successful checkpoint releasing it.</summary>
	/// <remarks>See <see cref="Store.WorkflowClaim.DequeueCount"/>, which this is copied from at claim time.</remarks>
	public int DequeueCount { get; set; }

	/// <summary>Gets or sets the instance's replay state, accumulated from its persisted history.</summary>
	public required WorkflowReplayState ReplayState { get; set; }

	/// <summary>Gets the new, not-yet-replayed messages that make up this dispatch turn.</summary>
	public required IList<WorkflowMessage> NewMessages { get; init; }
}
