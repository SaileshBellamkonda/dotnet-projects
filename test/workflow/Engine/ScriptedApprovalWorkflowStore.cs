// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// A <see cref="ScriptedWorkflowStore"/> that keeps approvals, in an <see cref="InMemoryWorkflowApprovalStore"/>.
/// </summary>
internal sealed class ScriptedApprovalWorkflowStore : ScriptedWorkflowStore, IWorkflowApprovalStore
{
	/// <summary>Initializes a new instance of the <see cref="ScriptedApprovalWorkflowStore"/> class.</summary>
	/// <param name="timeProvider">The clock the approval half measures expiries and leases with, or <see langword="null"/> for the system's.</param>
	public ScriptedApprovalWorkflowStore(TimeProvider? timeProvider = null)
		=> Approvals = new InMemoryWorkflowApprovalStore { TimeProvider = timeProvider ?? TimeProvider.System };

	/// <summary>Gets the approval half, which every checkpoint is applied to.</summary>
	public InMemoryWorkflowApprovalStore Approvals { get; }

	/// <inheritdoc/>
	public override Task CheckpointWorkflowAsync(WorkflowStoreCheckpoint checkpoint, CancellationToken cancellationToken = default)
	{
		Approvals.ApplyCheckpoint(checkpoint);
		return base.CheckpointWorkflowAsync(checkpoint, cancellationToken);
	}

	/// <inheritdoc/>
	public Task<WorkflowApproval?> GetApprovalAsync(string approvalId, CancellationToken cancellationToken = default)
		=> Approvals.GetApprovalAsync(approvalId, cancellationToken);

	/// <inheritdoc/>
	public Task<WorkflowApprovalQueryResult> QueryApprovalsAsync(WorkflowApprovalQuery query, CancellationToken cancellationToken = default)
		=> Approvals.QueryApprovalsAsync(query, cancellationToken);

	/// <inheritdoc/>
	public Task<WorkflowApprovalResolveResult> ResolveApprovalAsync(WorkflowStoreApprovalResolution resolution, CancellationToken cancellationToken = default)
		=> Approvals.ResolveApprovalAsync(resolution, cancellationToken);

	/// <inheritdoc/>
	public Task<WorkflowApprovalNoticeClaim?> TryClaimApprovalNoticeAsync(TimeSpan receiveTimeout, CancellationToken cancellationToken = default)
		=> Approvals.TryClaimApprovalNoticeAsync(receiveTimeout, cancellationToken);

	/// <inheritdoc/>
	public Task AcknowledgeApprovalNoticeAsync(string noticeId, string lockToken, CancellationToken cancellationToken = default)
		=> Approvals.AcknowledgeApprovalNoticeAsync(noticeId, lockToken, cancellationToken);

	/// <inheritdoc/>
	public Task AbandonApprovalNoticeAsync(string noticeId, string lockToken, TimeSpan retryDelay, CancellationToken cancellationToken = default)
		=> Approvals.AbandonApprovalNoticeAsync(noticeId, lockToken, retryDelay, cancellationToken);
}
