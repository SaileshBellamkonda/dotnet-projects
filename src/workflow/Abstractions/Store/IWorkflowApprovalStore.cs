// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// Optional facet of a workflow store that keeps approvals: opening and closing them with checkpoints, reading and
/// deciding them, and handing their notices to a gate.
/// </summary>
/// <remarks>
/// Implemented by the same object as <see cref="IWorkflowStore"/>, because opening an approval is part of a
/// checkpoint. The engine opens approvals only on a store that implements it, and fails a workflow that asks for one
/// on a store that does not.
/// <para>
/// <strong>What a checkpoint does</strong>, in the same transaction as everything else
/// <see cref="IWorkflowStore.CheckpointWorkflowAsync"/> applies, and only after its lease check:
/// </para>
/// <list type="bullet">
/// <item><description>Each approval in <see cref="WorkflowStoreApprovalChanges.Opened"/> is recorded as
/// <see cref="WorkflowApprovalStatus.Pending"/>, with a <see cref="WorkflowApprovalNoticeKind.Opened"/> notice and its
/// <see cref="WorkflowStoreApprovalOpening.TimeoutMessage"/>. An id the store already holds opens
/// nothing.</description></item>
/// <item><description>Each pending approval named in <see cref="WorkflowStoreApprovalChanges.Closed"/> becomes
/// <see cref="WorkflowApprovalStatus.Closed"/>. Any other id is ignored.</description></item>
/// <item><description>A checkpoint that publishes a terminal status, or that sets
/// <see cref="WorkflowStoreCheckpoint.ContinuedFrom"/>, closes every pending approval of the instance that it does not
/// itself open, whether or not <see cref="WorkflowStoreCheckpoint.Approvals"/> is set. A suspended instance keeps its
/// approvals.</description></item>
/// <item><description>A checkpoint that consumes the timeout message of a pending approval records it as
/// <see cref="WorkflowApprovalStatus.TimedOut"/>.</description></item>
/// </list>
/// <para>
/// An approval that leaves <see cref="WorkflowApprovalStatus.Pending"/> by any route, a decision included, has its
/// queued timeout message removed and gets a <see cref="WorkflowApprovalNoticeKind.Closed"/> notice. That includes the
/// route the engine's own timeout takes, so the gate is told when an approval expired
/// (<see cref="WorkflowApprovalStatus.TimedOut"/>). Purging an instance, replacing a finished one with
/// <see cref="IWorkflowStore.CreateWorkflowAsync"/>, or deleting a hub, removes its approvals and their notices.
/// </para>
/// <para>
/// Providers report their failures as <see cref="Exceptions.WorkflowStoreException"/> and its subclasses, as for the
/// rest of the store contract.
/// </para>
/// </remarks>
public interface IWorkflowApprovalStore
{
	/// <summary>Gets one approval.</summary>
	/// <param name="approvalId">The approval to read.</param>
	/// <param name="cancellationToken">A token to observe while reading.</param>
	/// <returns>A task completing with the approval, or <see langword="null"/> if there is none with this id.</returns>
	/// <remarks>An approval stays pending between its expiry and the checkpoint that consumes its timeout.</remarks>
	Task<WorkflowApproval?> GetApprovalAsync(string approvalId, CancellationToken cancellationToken = default);

	/// <summary>Queries approvals, oldest request first.</summary>
	/// <param name="query">The filters and paging to apply.</param>
	/// <param name="cancellationToken">A token to observe while querying.</param>
	/// <returns>A task completing with one page of results, ordered by when each was asked for and then by approval id.</returns>
	Task<WorkflowApprovalQueryResult> QueryApprovalsAsync(WorkflowApprovalQuery query, CancellationToken cancellationToken = default);

	/// <summary>Records a decision and queues it to the workflow, if the approval still accepts one.</summary>
	/// <param name="resolution">The decision, and the message that carries it to the workflow.</param>
	/// <param name="cancellationToken">A token to observe while resolving.</param>
	/// <returns>A task completing with what became of the decision.</returns>
	/// <remarks>
	/// One atomic compare-and-set, serialized against checkpoints of the instance: of any number of decisions offered
	/// for one approval, at most one is <see cref="WorkflowApprovalResolveResult.Accepted"/>. Checked in this order:
	/// <list type="number">
	/// <item><description><see cref="WorkflowApprovalResolveResult.NotFound"/>: no approval has this id.</description></item>
	/// <item><description><see cref="WorkflowApprovalResolveResult.NotAllowed"/>: the decision is <see cref="ApprovalDecision.TimeOut"/>, which only the engine's own timeout message records, or the message is addressed to an instance other than the one that asked.</description></item>
	/// <item><description><see cref="WorkflowApprovalResolveResult.Expired"/>: the approval is pending or timed out, and its expiry has passed by the store's clock.</description></item>
	/// <item><description><see cref="WorkflowApprovalResolveResult.AlreadyResolved"/>: the approval is not pending, or the execution that asked is no longer the instance's current one, or has finished.</description></item>
	/// <item><description>Otherwise <see cref="WorkflowApprovalResolveResult.Accepted"/>.</description></item>
	/// </list>
	/// Only an accepted decision changes the approval or enqueues anything. A suspended instance accepts one, and applies
	/// it once resumed. A decision that arrives after the expiry is refused whether or not the engine's timeout has
	/// been recorded yet.
	/// </remarks>
	Task<WorkflowApprovalResolveResult> ResolveApprovalAsync(WorkflowStoreApprovalResolution resolution, CancellationToken cancellationToken = default);

	/// <summary>Leases one waiting notice, so that exactly one dispatcher delivers it at a time.</summary>
	/// <param name="receiveTimeout">How long to wait for a notice before returning empty-handed.</param>
	/// <param name="cancellationToken">A token to observe while claiming.</param>
	/// <returns>A task completing with the leased notice, or <see langword="null"/> if none was available.</returns>
	/// <remarks>
	/// A leased notice is not handed out again until its lease expires or it is abandoned. The
	/// <see cref="WorkflowApprovalNoticeKind.Closed"/> notice of an approval is not handed out while its
	/// <see cref="WorkflowApprovalNoticeKind.Opened"/> notice is still unacknowledged. A notice is never dropped,
	/// however often it is abandoned: only an acknowledgement or a purge removes it. The claim carries the approval as
	/// it stands when it is claimed, so that of a <see cref="WorkflowApprovalNoticeKind.Closed"/> notice carries the
	/// status and reason it was closed with.
	/// </remarks>
	Task<WorkflowApprovalNoticeClaim?> TryClaimApprovalNoticeAsync(TimeSpan receiveTimeout, CancellationToken cancellationToken = default);

	/// <summary>Removes a delivered notice.</summary>
	/// <param name="noticeId">The notice that was delivered.</param>
	/// <param name="lockToken">The lease token from its claim.</param>
	/// <param name="cancellationToken">A token to observe while acknowledging.</param>
	/// <returns>A task that completes once the notice is gone.</returns>
	/// <exception cref="Exceptions.LeaseLostException">The notice was claimed again since, or no longer exists, so nothing was removed.</exception>
	Task AcknowledgeApprovalNoticeAsync(string noticeId, string lockToken, CancellationToken cancellationToken = default);

	/// <summary>Gives up a notice that was not delivered, holding it back for a delay.</summary>
	/// <param name="noticeId">The notice to give up.</param>
	/// <param name="lockToken">The lease token from its claim.</param>
	/// <param name="retryDelay">How long before the notice can be claimed again; zero for at once.</param>
	/// <param name="cancellationToken">A token to observe while abandoning.</param>
	/// <returns>A task that completes once the lease is given up.</returns>
	/// <remarks>Never throws <see cref="Exceptions.LeaseLostException"/>: giving up a lease no longer held is already the intended outcome.</remarks>
	Task AbandonApprovalNoticeAsync(string noticeId, string lockToken, TimeSpan retryDelay, CancellationToken cancellationToken = default);
}
