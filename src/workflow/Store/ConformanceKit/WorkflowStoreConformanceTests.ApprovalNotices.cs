// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store.Conformance;

public abstract partial class WorkflowStoreConformanceTests
{
	/// <summary>A store with no approval opened has no notice.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TryClaimApprovalNoticeAsync_WithNothingWaiting_ReturnsNull()
	{
		IWorkflowApprovalStore approvals = RequireApprovalStore();

		Assert.Null(await approvals.TryClaimApprovalNoticeAsync(_noWorkWait, TestContext.Current.CancellationToken).ConfigureAwait(false));
	}

	/// <summary>An opening is announced once, to one claimant at a time, until it is acknowledged.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TryClaimApprovalNoticeAsync_LeasesTheOpenedNoticeToOneClaimant()
	{
		IWorkflowApprovalStore approvals = RequireApprovalStore();
		OpenedApproval opened = await OpenApprovalAsync().ConfigureAwait(false);

		WorkflowApprovalNoticeClaim?[] claims = await Task.WhenAll(
			Task.Run(() => approvals.TryClaimApprovalNoticeAsync(_noWorkWait, TestContext.Current.CancellationToken), TestContext.Current.CancellationToken),
			Task.Run(() => approvals.TryClaimApprovalNoticeAsync(_noWorkWait, TestContext.Current.CancellationToken), TestContext.Current.CancellationToken)).ConfigureAwait(false);

		WorkflowApprovalNoticeClaim notice = Assert.Single(claims.OfType<WorkflowApprovalNoticeClaim>());
		Assert.Equal(WorkflowApprovalNoticeKind.Opened, notice.Kind);
		Assert.Equal(opened.Request, notice.Approval.Request);
		Assert.Equal(1, notice.DequeueCount);
		Assert.True(notice.LockedUntil > DateTime.UtcNow);

		await approvals.AcknowledgeApprovalNoticeAsync(notice.NoticeId, notice.LockToken, TestContext.Current.CancellationToken).ConfigureAwait(false);

		Assert.Null(await approvals.TryClaimApprovalNoticeAsync(_noWorkWait, TestContext.Current.CancellationToken).ConfigureAwait(false));
	}

	/// <summary>An abandoned notice comes back, counted, under a new lease.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AbandonApprovalNoticeAsync_MakesTheNoticeClaimableAgain()
	{
		IWorkflowApprovalStore approvals = RequireApprovalStore();
		await OpenApprovalAsync().ConfigureAwait(false);
		WorkflowApprovalNoticeClaim first = await ClaimNoticeAsync(approvals).ConfigureAwait(false);

		await approvals.AbandonApprovalNoticeAsync(first.NoticeId, first.LockToken, TimeSpan.Zero, TestContext.Current.CancellationToken).ConfigureAwait(false);

		WorkflowApprovalNoticeClaim second = await ClaimNoticeAsync(approvals).ConfigureAwait(false);
		Assert.Equal(first.NoticeId, second.NoticeId);
		Assert.NotEqual(first.LockToken, second.LockToken);
		Assert.Equal(2, second.DequeueCount);
	}

	/// <summary>A delayed abandon holds the notice back.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AbandonApprovalNoticeAsync_WithADelay_HoldsTheNoticeBack()
	{
		IWorkflowApprovalStore approvals = RequireApprovalStore();
		await OpenApprovalAsync().ConfigureAwait(false);
		WorkflowApprovalNoticeClaim first = await ClaimNoticeAsync(approvals).ConfigureAwait(false);

		await approvals.AbandonApprovalNoticeAsync(first.NoticeId, first.LockToken, _shortApprovalLifetime, TestContext.Current.CancellationToken).ConfigureAwait(false);

		Assert.Null(await approvals.TryClaimApprovalNoticeAsync(_noWorkWait, TestContext.Current.CancellationToken).ConfigureAwait(false));
		await Task.Delay(_pastShortApprovalLifetime, TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.Equal(first.NoticeId, (await ClaimNoticeAsync(approvals).ConfigureAwait(false)).NoticeId);
	}

	/// <summary>A stale lease cannot remove a notice, and giving it up again is harmless.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AcknowledgeApprovalNoticeAsync_WithAStaleLockToken_ThrowsLeaseLost()
	{
		IWorkflowApprovalStore approvals = RequireApprovalStore();
		await OpenApprovalAsync().ConfigureAwait(false);
		WorkflowApprovalNoticeClaim first = await ClaimNoticeAsync(approvals).ConfigureAwait(false);
		await approvals.AbandonApprovalNoticeAsync(first.NoticeId, first.LockToken, TimeSpan.Zero, TestContext.Current.CancellationToken).ConfigureAwait(false);
		WorkflowApprovalNoticeClaim second = await ClaimNoticeAsync(approvals).ConfigureAwait(false);

		await Assert.ThrowsAsync<LeaseLostException>(
			() => approvals.AcknowledgeApprovalNoticeAsync(first.NoticeId, first.LockToken, TestContext.Current.CancellationToken)).ConfigureAwait(false);
		await approvals.AbandonApprovalNoticeAsync(first.NoticeId, first.LockToken, TimeSpan.Zero, TestContext.Current.CancellationToken).ConfigureAwait(false);

		// The stale abandon did not release the second claimant's lease.
		Assert.Null(await approvals.TryClaimApprovalNoticeAsync(_noWorkWait, TestContext.Current.CancellationToken).ConfigureAwait(false));
		await approvals.AcknowledgeApprovalNoticeAsync(second.NoticeId, second.LockToken, TestContext.Current.CancellationToken).ConfigureAwait(false);
	}

	/// <summary>A gate is never told to close an approval before it has been told to open it.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TryClaimApprovalNoticeAsync_HoldsTheClosedNoticeUntilTheOpenedOneIsAcknowledged()
	{
		IWorkflowApprovalStore approvals = RequireApprovalStore();
		OpenedApproval opened = await OpenApprovalAsync().ConfigureAwait(false);
		await ResolveAcceptedAsync(approvals, opened.Request, ApprovalDecision.Approve).ConfigureAwait(false);
		WorkflowApprovalNoticeClaim first = await ClaimNoticeAsync(approvals).ConfigureAwait(false);
		Assert.Equal(WorkflowApprovalNoticeKind.Opened, first.Kind);

		Assert.Null(await approvals.TryClaimApprovalNoticeAsync(_noWorkWait, TestContext.Current.CancellationToken).ConfigureAwait(false));
		await approvals.AcknowledgeApprovalNoticeAsync(first.NoticeId, first.LockToken, TestContext.Current.CancellationToken).ConfigureAwait(false);

		WorkflowApprovalNoticeClaim second = await ClaimNoticeAsync(approvals).ConfigureAwait(false);
		Assert.Equal(WorkflowApprovalNoticeKind.Closed, second.Kind);
		Assert.Equal(opened.Request, second.Approval.Request);
		Assert.Equal(WorkflowApprovalStatus.Approved, second.Approval.Status);
		Assert.Equal(APPROVAL_DECIDER, second.Approval.DecidedBy);
	}

	/// <summary>A checkpoint that closes an approval announces that too.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CheckpointWorkflowAsync_ClosingAnApproval_QueuesAClosedNotice()
	{
		IWorkflowApprovalStore approvals = RequireApprovalStore();
		OpenedApproval opened = await OpenApprovalAsync().ConfigureAwait(false);
		WorkflowApprovalNoticeClaim first = await ClaimNoticeAsync(approvals).ConfigureAwait(false);
		await approvals.AcknowledgeApprovalNoticeAsync(first.NoticeId, first.LockToken, TestContext.Current.CancellationToken).ConfigureAwait(false);
		await PokeAsync(opened.InstanceId).ConfigureAwait(false);

		await CheckpointNextTurnAsync(opened.InstanceId, opened.ExecutionId, opened.ExecutionCreatedAt, new WorkflowStoreApprovalChanges { Opened = [], Closed = [opened.Request.ApprovalId] }).ConfigureAwait(false);

		WorkflowApprovalNoticeClaim second = await ClaimNoticeAsync(approvals).ConfigureAwait(false);
		Assert.Equal(WorkflowApprovalNoticeKind.Closed, second.Kind);
		Assert.Equal(opened.Request.ApprovalId, second.Approval.Request.ApprovalId);
		Assert.Equal(WorkflowApprovalStatus.Closed, second.Approval.Status);
	}

	/// <summary>
	/// The engine's timeout of an approval is announced as a closing that says it timed out, once, so that an approval
	/// service which keeps its own pending request can cancel it.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CheckpointWorkflowAsync_ConsumingTheTimeout_QueuesAClosedNoticeThatSaysTimedOut()
	{
		IWorkflowApprovalStore approvals = RequireApprovalStore();
		OpenedApproval opened = await OpenApprovalAsync(lifetime: _shortApprovalLifetime).ConfigureAwait(false);
		WorkflowApprovalNoticeClaim first = await ClaimNoticeAsync(approvals).ConfigureAwait(false);
		await approvals.AcknowledgeApprovalNoticeAsync(first.NoticeId, first.LockToken, TestContext.Current.CancellationToken).ConfigureAwait(false);
		await Task.Delay(_pastShortApprovalLifetime, TestContext.Current.CancellationToken).ConfigureAwait(false);

		await CheckpointNextTurnAsync(opened.InstanceId, opened.ExecutionId, opened.ExecutionCreatedAt).ConfigureAwait(false);

		WorkflowApprovalNoticeClaim second = await ClaimNoticeAsync(approvals).ConfigureAwait(false);
		Assert.Equal(WorkflowApprovalNoticeKind.Closed, second.Kind);
		Assert.Equal(opened.Request, second.Approval.Request);
		Assert.Equal(WorkflowApprovalStatus.TimedOut, second.Approval.Status);
		Assert.Null(second.Approval.DecidedBy);
		await approvals.AcknowledgeApprovalNoticeAsync(second.NoticeId, second.LockToken, TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.Null(await approvals.TryClaimApprovalNoticeAsync(_noWorkWait, TestContext.Current.CancellationToken).ConfigureAwait(false));
	}

	private static async Task<WorkflowApprovalNoticeClaim> ClaimNoticeAsync(IWorkflowApprovalStore approvals)
	{
		WorkflowApprovalNoticeClaim? claim = await approvals.TryClaimApprovalNoticeAsync(_workWait, TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.NotNull(claim);
		return claim;
	}
}
