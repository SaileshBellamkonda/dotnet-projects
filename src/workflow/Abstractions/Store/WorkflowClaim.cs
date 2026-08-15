// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// A leased batch of messages for one workflow instance, and the lease that makes working on them exclusive.
/// </summary>
/// <remarks>
/// <see cref="LockToken"/> is presented back on every operation that acts on this claim — renew, abandon,
/// release, checkpoint — so a store can reject a worker whose lease has already been reassigned. A claim is not
/// a promise the work will succeed, only that no other worker holds it until <see cref="LockedUntil"/>.
/// </remarks>
public sealed record WorkflowClaim
{
	/// <summary>Gets the claimed instance.</summary>
	public required string InstanceId { get; init; }

	/// <summary>Gets the execution the claimed messages apply to.</summary>
	public required string ExecutionId { get; init; }

	/// <summary>Gets that execution's creation timestamp, echoed back on checkpoint to identify the execution worked on.</summary>
	public required DateTime ExecutionCreatedAt { get; init; }

	/// <summary>Gets the lease token proving ownership of this claim.</summary>
	public required string LockToken { get; init; }

	/// <summary>Gets the instant the lease expires unless renewed.</summary>
	public required DateTime LockedUntil { get; init; }

	/// <summary>Gets how many consecutive times this instance has been claimed without a successful checkpoint releasing it.</summary>
	/// <remarks>
	/// Reset to zero by a successful <see cref="IWorkflowStore.CheckpointWorkflowAsync"/>, so it counts a failure
	/// streak rather than a lifetime total — a long-lived, healthy instance never approaches a poison-detection
	/// threshold just from ordinary operation. Zero on a provider that does not track it; a caller must not infer
	/// "never claimed before" from zero alone.
	/// </remarks>
	public int DequeueCount { get; init; }

	/// <summary>Gets the messages this batch delivers, still serialized.</summary>
	public required IReadOnlyList<WorkflowMessageEnvelope> Messages { get; init; }
}
