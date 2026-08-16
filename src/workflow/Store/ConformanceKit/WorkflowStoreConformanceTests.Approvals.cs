// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store.Conformance;

public abstract partial class WorkflowStoreConformanceTests
{
	private const string APPROVAL_GROUP = "operations";
	private const string APPROVAL_DECIDER = "alex";

	private static readonly TimeSpan _approvalLifetime = TimeSpan.FromHours(1);
	private static readonly TimeSpan _shortApprovalLifetime = TimeSpan.FromSeconds(2);
	private static readonly TimeSpan _pastShortApprovalLifetime = _shortApprovalLifetime + TimeSpan.FromMilliseconds(500);
	private static readonly TimeSpan _workWait = TimeSpan.FromSeconds(5);
	private static readonly TimeSpan _noWorkWait = TimeSpan.FromMilliseconds(200);

	/// <summary>An approval a checkpoint opens is readable, pending, with everything the workflow asked for.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CheckpointWorkflowAsync_OpeningAnApproval_RecordsItPending()
	{
		IWorkflowApprovalStore approvals = RequireApprovalStore();

		OpenedApproval opened = await OpenApprovalAsync().ConfigureAwait(false);

		WorkflowApproval? stored = await approvals.GetApprovalAsync(opened.Request.ApprovalId, TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.NotNull(stored);
		Assert.Equal(WorkflowApprovalStatus.Pending, stored.Status);
		Assert.Equal(opened.Request, stored.Request);
		Assert.Null(stored.Reason);
		Assert.Null(stored.DecidedBy);
		Assert.Null(stored.CompletedAt);

		// The timeout is queued, and invisible until it is due.
		Assert.Null(await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, _noWorkWait, TestContext.Current.CancellationToken).ConfigureAwait(false));
	}

	/// <summary>An unknown id reads as nothing.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetApprovalAsync_WithAnUnknownId_ReturnsNull()
	{
		IWorkflowApprovalStore approvals = RequireApprovalStore();

		Assert.Null(await approvals.GetApprovalAsync(Guid.NewGuid().ToString("N"), TestContext.Current.CancellationToken).ConfigureAwait(false));
	}

	/// <summary>Opening is keyed on the approval id, so a repeated opening changes nothing.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CheckpointWorkflowAsync_OpeningAnApprovalItAlreadyHolds_OpensNothingMore()
	{
		IWorkflowApprovalStore approvals = RequireApprovalStore();
		OpenedApproval opened = await OpenApprovalAsync().ConfigureAwait(false);

		await PokeAsync(opened.InstanceId).ConfigureAwait(false);
		await CheckpointNextTurnAsync(opened.InstanceId, opened.ExecutionId, opened.ExecutionCreatedAt, new WorkflowStoreApprovalChanges { Opened = [BuildOpening(opened.Request)], Closed = [] }).ConfigureAwait(false);

		WorkflowApprovalQueryResult page = await approvals.QueryApprovalsAsync(new WorkflowApprovalQuery { InstanceId = opened.InstanceId }, TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.Equal(opened.Request.ApprovalId, Assert.Single(page.Approvals).Request.ApprovalId);
		WorkflowApprovalNoticeClaim notice = await ClaimNoticeAsync(approvals).ConfigureAwait(false);
		await approvals.AcknowledgeApprovalNoticeAsync(notice.NoticeId, notice.LockToken, TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.Null(await approvals.TryClaimApprovalNoticeAsync(_noWorkWait, TestContext.Current.CancellationToken).ConfigureAwait(false));
	}

	/// <summary>The filters combine, group names ignore case, and an empty group list includes nothing.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task QueryApprovalsAsync_FiltersByGroupInstanceAndStatus()
	{
		IWorkflowApprovalStore approvals = RequireApprovalStore();
		OpenedApproval operations = await OpenApprovalAsync().ConfigureAwait(false);
		OpenedApproval security = await OpenApprovalAsync(groupName: "security").ConfigureAwait(false);
		await ResolveAcceptedAsync(approvals, security.Request, ApprovalDecision.Approve).ConfigureAwait(false);

		Assert.Equal([operations.Request.ApprovalId], await QueryIdsAsync(approvals, new WorkflowApprovalQuery { GroupNames = [APPROVAL_GROUP.ToUpperInvariant()] }).ConfigureAwait(false));
		Assert.Equal([security.Request.ApprovalId], await QueryIdsAsync(approvals, new WorkflowApprovalQuery { InstanceId = security.InstanceId }).ConfigureAwait(false));
		Assert.Equal([operations.Request.ApprovalId], await QueryIdsAsync(approvals, new WorkflowApprovalQuery { Statuses = [WorkflowApprovalStatus.Pending] }).ConfigureAwait(false));
		Assert.Empty(await QueryIdsAsync(approvals, new WorkflowApprovalQuery { InstanceId = security.InstanceId, Statuses = [WorkflowApprovalStatus.Pending] }).ConfigureAwait(false));
		Assert.Empty(await QueryIdsAsync(approvals, new WorkflowApprovalQuery { GroupNames = [] }).ConfigureAwait(false));
		Assert.Equal(2, (await QueryIdsAsync(approvals, new WorkflowApprovalQuery()).ConfigureAwait(false)).Count);
	}

	/// <summary>Paging visits every approval once.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task QueryApprovalsAsync_PagesThroughEveryApprovalOnce()
	{
		IWorkflowApprovalStore approvals = RequireApprovalStore();
		List<string> expected = [];
		for (int i = 0; i < 3; i++)
		{
			expected.Add((await OpenApprovalAsync().ConfigureAwait(false)).Request.ApprovalId);
		}

		List<WorkflowApproval> seen = [];
		string? continuationToken = null;
		int pages = 0;
		do
		{
			WorkflowApprovalQueryResult page = await approvals.QueryApprovalsAsync(new WorkflowApprovalQuery { PageSize = 2, ContinuationToken = continuationToken }, TestContext.Current.CancellationToken).ConfigureAwait(false);
			Assert.True(page.Approvals.Count <= 2);
			seen.AddRange(page.Approvals);
			continuationToken = page.ContinuationToken;
			pages++;
		}
		while (continuationToken is not null && pages < 4);

		Assert.Null(continuationToken);
		Assert.Equal(expected.Order(StringComparer.Ordinal), seen.Select(approval => approval.Request.ApprovalId).Order(StringComparer.Ordinal));
		Assert.Equal(seen.Select(approval => approval.Request.RequestedAt).Order(), seen.Select(approval => approval.Request.RequestedAt));
	}

	/// <summary>An accepted decision is recorded and queued to the instance.</summary>
	[Theory]
	[InlineData(ApprovalDecision.Approve, null)]
	[InlineData(ApprovalDecision.Deny, "not during business hours")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ResolveApprovalAsync_OnAPendingApproval_RecordsTheDecisionAndQueuesIt(ApprovalDecision decision, string? reason)
	{
		IWorkflowApprovalStore approvals = RequireApprovalStore();
		OpenedApproval opened = await OpenApprovalAsync().ConfigureAwait(false);

		WorkflowApprovalResolveResult result = await approvals.ResolveApprovalAsync(BuildResolution(opened.Request, decision, reason), TestContext.Current.CancellationToken).ConfigureAwait(false);

		Assert.Equal(WorkflowApprovalResolveResult.Accepted, result);
		WorkflowApproval stored = (await approvals.GetApprovalAsync(opened.Request.ApprovalId, TestContext.Current.CancellationToken).ConfigureAwait(false))!;
		Assert.Equal(decision == ApprovalDecision.Approve ? WorkflowApprovalStatus.Approved : WorkflowApprovalStatus.Denied, stored.Status);
		Assert.Equal(reason, stored.Reason);
		Assert.Equal(APPROVAL_DECIDER, stored.DecidedBy);
		Assert.NotNull(stored.CompletedAt);
		WorkflowClaim claim = await ClaimInstanceAsync(opened.InstanceId).ConfigureAwait(false);
		Assert.Contains(opened.Request.ApprovalId, Assert.Single(claim.Messages).Payload, StringComparison.Ordinal);
	}

	/// <summary>An unknown id is reported and nothing is queued.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ResolveApprovalAsync_WithAnUnknownId_ReturnsNotFoundAndQueuesNothing()
	{
		IWorkflowApprovalStore approvals = RequireApprovalStore();
		OpenedApproval opened = await OpenApprovalAsync().ConfigureAwait(false);
		WorkflowApprovalRequest unknown = opened.Request with { ApprovalId = Guid.NewGuid().ToString("N") };

		WorkflowApprovalResolveResult result = await approvals.ResolveApprovalAsync(BuildResolution(unknown, ApprovalDecision.Approve), TestContext.Current.CancellationToken).ConfigureAwait(false);

		Assert.Equal(WorkflowApprovalResolveResult.NotFound, result);
		Assert.Null(await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, _noWorkWait, TestContext.Current.CancellationToken).ConfigureAwait(false));
	}

	/// <summary>The first decision wins; a later one changes nothing and queues nothing.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ResolveApprovalAsync_ASecondTime_ReturnsAlreadyResolved()
	{
		IWorkflowApprovalStore approvals = RequireApprovalStore();
		OpenedApproval opened = await OpenApprovalAsync().ConfigureAwait(false);
		await ResolveAcceptedAsync(approvals, opened.Request, ApprovalDecision.Approve).ConfigureAwait(false);

		WorkflowApprovalResolveResult second = await approvals.ResolveApprovalAsync(BuildResolution(opened.Request, ApprovalDecision.Deny, "too late"), TestContext.Current.CancellationToken).ConfigureAwait(false);

		Assert.Equal(WorkflowApprovalResolveResult.AlreadyResolved, second);
		WorkflowApproval stored = (await approvals.GetApprovalAsync(opened.Request.ApprovalId, TestContext.Current.CancellationToken).ConfigureAwait(false))!;
		Assert.Equal(WorkflowApprovalStatus.Approved, stored.Status);
		Assert.Single((await ClaimInstanceAsync(opened.InstanceId).ConfigureAwait(false)).Messages);
	}

	/// <summary>Of two decisions offered at once, exactly one is accepted.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ResolveApprovalAsync_RacingItself_AcceptsExactlyOne()
	{
		IWorkflowApprovalStore approvals = RequireApprovalStore();
		OpenedApproval opened = await OpenApprovalAsync().ConfigureAwait(false);

		WorkflowApprovalResolveResult[] results = await Task.WhenAll(
			Task.Run(() => approvals.ResolveApprovalAsync(BuildResolution(opened.Request, ApprovalDecision.Approve), TestContext.Current.CancellationToken), TestContext.Current.CancellationToken),
			Task.Run(() => approvals.ResolveApprovalAsync(BuildResolution(opened.Request, ApprovalDecision.Deny, "no"), TestContext.Current.CancellationToken), TestContext.Current.CancellationToken)).ConfigureAwait(false);

		Assert.Single(results, result => result == WorkflowApprovalResolveResult.Accepted);
		Assert.Single(results, result => result == WorkflowApprovalResolveResult.AlreadyResolved);
		Assert.Single((await ClaimInstanceAsync(opened.InstanceId).ConfigureAwait(false)).Messages);
	}

	/// <summary>A decision made after an approval expired is refused.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ResolveApprovalAsync_PastTheExpiry_ReturnsExpired()
	{
		IWorkflowApprovalStore approvals = RequireApprovalStore();
		OpenedApproval opened = await OpenApprovalAsync(lifetime: -_approvalLifetime).ConfigureAwait(false);

		WorkflowApprovalResolveResult result = await approvals.ResolveApprovalAsync(BuildResolution(opened.Request, ApprovalDecision.Approve), TestContext.Current.CancellationToken).ConfigureAwait(false);

		Assert.Equal(WorkflowApprovalResolveResult.Expired, result);
		WorkflowApproval stored = (await approvals.GetApprovalAsync(opened.Request.ApprovalId, TestContext.Current.CancellationToken).ConfigureAwait(false))!;
		Assert.Equal(WorkflowApprovalStatus.Pending, stored.Status);

		// Only the timeout is there to claim: the refused decision queued nothing.
		Assert.Single((await ClaimInstanceAsync(opened.InstanceId).ConfigureAwait(false)).Messages);
	}

	/// <summary>Only the engine times out an approval, through the message queued with it, and never at an outside request.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ResolveApprovalAsync_TimingOutAnApproval_ReturnsNotAllowed()
	{
		IWorkflowApprovalStore approvals = RequireApprovalStore();
		OpenedApproval opened = await OpenApprovalAsync().ConfigureAwait(false);

		WorkflowApprovalResolveResult result = await approvals.ResolveApprovalAsync(BuildResolution(opened.Request, ApprovalDecision.TimeOut), TestContext.Current.CancellationToken).ConfigureAwait(false);

		Assert.Equal(WorkflowApprovalResolveResult.NotAllowed, result);
		WorkflowApproval stored = (await approvals.GetApprovalAsync(opened.Request.ApprovalId, TestContext.Current.CancellationToken).ConfigureAwait(false))!;
		Assert.Equal(WorkflowApprovalStatus.Pending, stored.Status);
		Assert.Null(await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, _noWorkWait, TestContext.Current.CancellationToken).ConfigureAwait(false));
	}

	/// <summary>A decision goes to the instance that asked, so one addressed anywhere else is refused.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ResolveApprovalAsync_AddressedToAnotherInstance_ReturnsNotAllowed()
	{
		IWorkflowApprovalStore approvals = RequireApprovalStore();
		(string otherInstanceId, string otherExecutionId, DateTime otherCreatedAt) = await CreateInstanceAsync().ConfigureAwait(false);
		await CheckpointNextTurnAsync(otherInstanceId, otherExecutionId, otherCreatedAt).ConfigureAwait(false);
		OpenedApproval opened = await OpenApprovalAsync().ConfigureAwait(false);
		WorkflowStoreApprovalResolution resolution = BuildResolution(opened.Request, ApprovalDecision.Approve);

		WorkflowApprovalResolveResult result = await approvals.ResolveApprovalAsync(
			resolution with { Message = new WorkflowOutboundMessage { TargetInstanceId = otherInstanceId, Payload = resolution.Message.Payload } },
			TestContext.Current.CancellationToken).ConfigureAwait(false);

		Assert.Equal(WorkflowApprovalResolveResult.NotAllowed, result);
		WorkflowApproval stored = (await approvals.GetApprovalAsync(opened.Request.ApprovalId, TestContext.Current.CancellationToken).ConfigureAwait(false))!;
		Assert.Equal(WorkflowApprovalStatus.Pending, stored.Status);
		Assert.Null(await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, _noWorkWait, TestContext.Current.CancellationToken).ConfigureAwait(false));
	}

	/// <summary>A finished instance has nothing pending, and a decision for it queues nothing.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CheckpointWorkflowAsync_PublishingATerminalStatus_ClosesTheApprovals()
	{
		IWorkflowApprovalStore approvals = RequireApprovalStore();
		OpenedApproval opened = await OpenApprovalAsync().ConfigureAwait(false);

		await PokeAsync(opened.InstanceId).ConfigureAwait(false);

		// No approval changes named, as when the engine fails an instance whose history it cannot read.
		await CheckpointNextTurnAsync(opened.InstanceId, opened.ExecutionId, opened.ExecutionCreatedAt, status: WorkflowStatus.Failed).ConfigureAwait(false);

		WorkflowApproval stored = (await approvals.GetApprovalAsync(opened.Request.ApprovalId, TestContext.Current.CancellationToken).ConfigureAwait(false))!;
		Assert.Equal(WorkflowApprovalStatus.Closed, stored.Status);
		Assert.Equal(WorkflowApprovalResolveResult.AlreadyResolved, await approvals.ResolveApprovalAsync(BuildResolution(opened.Request, ApprovalDecision.Approve), TestContext.Current.CancellationToken).ConfigureAwait(false));
		Assert.Null(await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, _noWorkWait, TestContext.Current.CancellationToken).ConfigureAwait(false));
	}

	/// <summary>A suspended instance keeps its approval and accepts a decision for it.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CheckpointWorkflowAsync_PublishingSuspended_KeepsTheApprovalPending()
	{
		IWorkflowApprovalStore approvals = RequireApprovalStore();
		OpenedApproval opened = await OpenApprovalAsync().ConfigureAwait(false);
		await PokeAsync(opened.InstanceId).ConfigureAwait(false);

		await CheckpointNextTurnAsync(opened.InstanceId, opened.ExecutionId, opened.ExecutionCreatedAt, status: WorkflowStatus.Suspended).ConfigureAwait(false);

		await ResolveAcceptedAsync(approvals, opened.Request, ApprovalDecision.Approve).ConfigureAwait(false);
	}

	/// <summary>Closing an approval removes its timeout, so it never reaches the workflow.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CheckpointWorkflowAsync_ClosingAnApproval_RemovesItsTimeout()
	{
		IWorkflowApprovalStore approvals = RequireApprovalStore();
		OpenedApproval opened = await OpenApprovalAsync(lifetime: _shortApprovalLifetime).ConfigureAwait(false);
		await PokeAsync(opened.InstanceId).ConfigureAwait(false);

		// The second id is unknown: closing is idempotent, so it is ignored.
		await CheckpointNextTurnAsync(opened.InstanceId, opened.ExecutionId, opened.ExecutionCreatedAt, new WorkflowStoreApprovalChanges { Opened = [], Closed = [opened.Request.ApprovalId, Guid.NewGuid().ToString("N")] }).ConfigureAwait(false);

		WorkflowApproval stored = (await approvals.GetApprovalAsync(opened.Request.ApprovalId, TestContext.Current.CancellationToken).ConfigureAwait(false))!;
		Assert.Equal(WorkflowApprovalStatus.Closed, stored.Status);
		await Task.Delay(_pastShortApprovalLifetime, TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.Null(await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, _noWorkWait, TestContext.Current.CancellationToken).ConfigureAwait(false));
	}

	/// <summary>An accepted decision removes the timeout, so the workflow is answered once.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ResolveApprovalAsync_Accepted_RemovesTheTimeout()
	{
		IWorkflowApprovalStore approvals = RequireApprovalStore();
		OpenedApproval opened = await OpenApprovalAsync(lifetime: _shortApprovalLifetime).ConfigureAwait(false);
		await ResolveAcceptedAsync(approvals, opened.Request, ApprovalDecision.Approve).ConfigureAwait(false);
		await CheckpointNextTurnAsync(opened.InstanceId, opened.ExecutionId, opened.ExecutionCreatedAt).ConfigureAwait(false);

		await Task.Delay(_pastShortApprovalLifetime, TestContext.Current.CancellationToken).ConfigureAwait(false);

		Assert.Null(await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, _noWorkWait, TestContext.Current.CancellationToken).ConfigureAwait(false));
	}

	/// <summary>The checkpoint that consumes a timeout records the approval as timed out.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CheckpointWorkflowAsync_ConsumingTheTimeout_RecordsTheApprovalTimedOut()
	{
		IWorkflowApprovalStore approvals = RequireApprovalStore();
		OpenedApproval opened = await OpenApprovalAsync(lifetime: _shortApprovalLifetime).ConfigureAwait(false);
		await Task.Delay(_pastShortApprovalLifetime, TestContext.Current.CancellationToken).ConfigureAwait(false);

		await CheckpointNextTurnAsync(opened.InstanceId, opened.ExecutionId, opened.ExecutionCreatedAt).ConfigureAwait(false);

		WorkflowApproval stored = (await approvals.GetApprovalAsync(opened.Request.ApprovalId, TestContext.Current.CancellationToken).ConfigureAwait(false))!;
		Assert.Equal(WorkflowApprovalStatus.TimedOut, stored.Status);
		Assert.NotNull(stored.CompletedAt);
		Assert.Equal(WorkflowApprovalResolveResult.Expired, await approvals.ResolveApprovalAsync(BuildResolution(opened.Request, ApprovalDecision.Approve), TestContext.Current.CancellationToken).ConfigureAwait(false));
	}

	/// <summary>A checkpoint that replaces the execution closes what the old one left open and opens what the new one asks for.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CheckpointWorkflowAsync_SupersedingTheExecution_ClosesItsApprovalsButNotTheOnesItOpens()
	{
		IWorkflowApprovalStore approvals = RequireApprovalStore();
		OpenedApproval opened = await OpenApprovalAsync().ConfigureAwait(false);
		await PokeAsync(opened.InstanceId).ConfigureAwait(false);
		WorkflowClaim claim = await ClaimInstanceAsync(opened.InstanceId).ConfigureAwait(false);
		string nextExecutionId = Guid.NewGuid().ToString("N");
		WorkflowApprovalRequest reissued = BuildApproval(opened.InstanceId, nextExecutionId);

		await Store.CheckpointWorkflowAsync(
			BuildCheckpoint(
				opened.InstanceId, nextExecutionId, DateTime.UtcNow, claim.LockToken,
				consumedMessageIds: [.. claim.Messages.Select(message => message.MessageId)],
				continuedFrom: new PriorWorkflowExecution { ExecutionId = opened.ExecutionId, ExecutionCreatedAt = opened.ExecutionCreatedAt }) with
			{
				Approvals = new WorkflowStoreApprovalChanges { Opened = [BuildOpening(reissued)], Closed = [] },
			},
			TestContext.Current.CancellationToken).ConfigureAwait(false);

		WorkflowApproval old = (await approvals.GetApprovalAsync(opened.Request.ApprovalId, TestContext.Current.CancellationToken).ConfigureAwait(false))!;
		Assert.Equal(WorkflowApprovalStatus.Closed, old.Status);
		Assert.Equal(WorkflowApprovalResolveResult.AlreadyResolved, await approvals.ResolveApprovalAsync(BuildResolution(opened.Request, ApprovalDecision.Approve), TestContext.Current.CancellationToken).ConfigureAwait(false));
		await ResolveAcceptedAsync(approvals, reissued, ApprovalDecision.Approve).ConfigureAwait(false);
	}

	/// <summary>Purging an instance leaves no approval and no notice behind.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task PurgeInstancesAsync_RemovesTheInstancesApprovalsAndNotices()
	{
		IWorkflowApprovalStore approvals = RequireApprovalStore();
		OpenedApproval opened = await OpenApprovalAsync().ConfigureAwait(false);
		await PokeAsync(opened.InstanceId).ConfigureAwait(false);
		await CheckpointNextTurnAsync(opened.InstanceId, opened.ExecutionId, opened.ExecutionCreatedAt, status: WorkflowStatus.Completed).ConfigureAwait(false);

		await Store.PurgeInstancesAsync(
			new WorkflowPurgeFilter { CreatedTimeFrom = opened.ExecutionCreatedAt.AddDays(-1), InstanceIds = [opened.InstanceId], RuntimeStatus = [WorkflowStatus.Completed] },
			TestContext.Current.CancellationToken).ConfigureAwait(false);

		Assert.Null(await approvals.GetApprovalAsync(opened.Request.ApprovalId, TestContext.Current.CancellationToken).ConfigureAwait(false));
		Assert.Null(await approvals.TryClaimApprovalNoticeAsync(_noWorkWait, TestContext.Current.CancellationToken).ConfigureAwait(false));
	}

	/// <summary>Replacing a finished instance leaves none of the old one's approvals or notices behind.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateWorkflowAsync_ReplacingAFinishedInstance_RemovesItsApprovalsAndNotices()
	{
		IWorkflowApprovalStore approvals = RequireApprovalStore();
		OpenedApproval opened = await OpenApprovalAsync().ConfigureAwait(false);
		await PokeAsync(opened.InstanceId).ConfigureAwait(false);
		await CheckpointNextTurnAsync(opened.InstanceId, opened.ExecutionId, opened.ExecutionCreatedAt, status: WorkflowStatus.Completed).ConfigureAwait(false);

		await Store.CreateWorkflowAsync(
			new CreateWorkflowRequest
			{
				InstanceId = opened.InstanceId,
				ExecutionId = Guid.NewGuid().ToString("N"),
				ExecutionCreatedAt = DateTime.UtcNow,
				Name = "ConformanceTestWorkflow",
				Version = "1.0",
				StartMessagePayload = """{"eventType":"ExecutionStarted"}""",
				DedupeStatuses = [WorkflowStatus.Completed],
			},
			TestContext.Current.CancellationToken).ConfigureAwait(false);

		Assert.Null(await approvals.GetApprovalAsync(opened.Request.ApprovalId, TestContext.Current.CancellationToken).ConfigureAwait(false));
		Assert.Null(await approvals.TryClaimApprovalNoticeAsync(_noWorkWait, TestContext.Current.CancellationToken).ConfigureAwait(false));
	}

	/// <summary>Gets the store's approval facet, or skips the test for a store without one.</summary>
	private IWorkflowApprovalStore RequireApprovalStore()
	{
		Assert.SkipWhen(Store is not IWorkflowApprovalStore, "The store does not implement IWorkflowApprovalStore.");
		return (IWorkflowApprovalStore)Store;
	}

	private static WorkflowApprovalRequest BuildApproval(
		string instanceId,
		string executionId,
		TimeSpan? lifetime = null,
		string groupName = APPROVAL_GROUP)
	{
		// Whole milliseconds, which every provider's timestamp type keeps, so a request reads back equal.
		DateTime now = DateTime.UtcNow;
		DateTime requestedAt = now.AddTicks(-(now.Ticks % TimeSpan.TicksPerMillisecond));
		return new WorkflowApprovalRequest
		{
			ApprovalId = Guid.NewGuid().ToString("N"),
			InstanceId = instanceId,
			ExecutionId = executionId,
			TaskScheduledId = 0,
			GroupName = groupName,
			Description = "Conformance approval",
			RequestedAt = requestedAt,
			ExpiresAt = requestedAt + (lifetime ?? _approvalLifetime),
		};
	}

	private static WorkflowStoreApprovalOpening BuildOpening(WorkflowApprovalRequest approval) => new()
	{
		Approval = approval,
		TimeoutMessage = new WorkflowOutboundMessage
		{
			TargetInstanceId = approval.InstanceId,
			Payload = $$"""{"eventType":"ApprovalResolved","decision":"TimeOut","approvalId":"{{approval.ApprovalId}}"}""",
			AvailableAt = approval.ExpiresAt,
		},
	};

	private static WorkflowStoreApprovalResolution BuildResolution(WorkflowApprovalRequest approval, ApprovalDecision decision, string? reason = null) => new()
	{
		ApprovalId = approval.ApprovalId,
		Result = new ApprovalResult(decision, reason),
		DecidedBy = APPROVAL_DECIDER,
		Message = new WorkflowOutboundMessage
		{
			TargetInstanceId = approval.InstanceId,
			Payload = $$"""{"eventType":"ApprovalResolved","approvalId":"{{approval.ApprovalId}}"}""",
		},
	};

	private static async Task ResolveAcceptedAsync(IWorkflowApprovalStore approvals, WorkflowApprovalRequest approval, ApprovalDecision decision)
		=> Assert.Equal(
			WorkflowApprovalResolveResult.Accepted,
			await approvals.ResolveApprovalAsync(BuildResolution(approval, decision), TestContext.Current.CancellationToken).ConfigureAwait(false));

	private static async Task<IReadOnlyList<string>> QueryIdsAsync(IWorkflowApprovalStore approvals, WorkflowApprovalQuery query)
	{
		WorkflowApprovalQueryResult page = await approvals.QueryApprovalsAsync(query, TestContext.Current.CancellationToken).ConfigureAwait(false);
		return [.. page.Approvals.Select(approval => approval.Request.ApprovalId)];
	}

	/// <summary>Creates an instance and opens one approval in the checkpoint of its first turn.</summary>
	private async Task<OpenedApproval> OpenApprovalAsync(
		TimeSpan? lifetime = null,
		string groupName = APPROVAL_GROUP)
	{
		(string instanceId, string executionId, DateTime executionCreatedAt) = await CreateInstanceAsync().ConfigureAwait(false);
		WorkflowApprovalRequest approval = BuildApproval(instanceId, executionId, lifetime, groupName);
		await CheckpointNextTurnAsync(instanceId, executionId, executionCreatedAt, new WorkflowStoreApprovalChanges { Opened = [BuildOpening(approval)], Closed = [] }).ConfigureAwait(false);
		return new OpenedApproval(instanceId, executionId, executionCreatedAt, approval);
	}

	private Task PokeAsync(string instanceId)
		=> Store.SendMessagesAsync([new WorkflowOutboundMessage { TargetInstanceId = instanceId, Payload = """{"eventType":"EventRaised"}""" }], TestContext.Current.CancellationToken);

	private async Task<WorkflowClaim> ClaimInstanceAsync(string instanceId)
	{
		WorkflowClaim? claim = await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, _workWait, TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.NotNull(claim);
		Assert.Equal(instanceId, claim.InstanceId);
		return claim;
	}

	/// <summary>Claims what is waiting for the instance and checkpoints it away.</summary>
	private async Task CheckpointNextTurnAsync(
		string instanceId,
		string executionId,
		DateTime executionCreatedAt,
		WorkflowStoreApprovalChanges? approvals = null,
		WorkflowStatus status = WorkflowStatus.Running)
	{
		WorkflowClaim claim = await ClaimInstanceAsync(instanceId).ConfigureAwait(false);

		await Store.CheckpointWorkflowAsync(
			BuildCheckpoint(
				instanceId, executionId, executionCreatedAt, claim.LockToken,
				consumedMessageIds: [.. claim.Messages.Select(message => message.MessageId)],
				status: status) with
			{
				Approvals = approvals,
			},
			TestContext.Current.CancellationToken).ConfigureAwait(false);
	}

	private sealed record OpenedApproval(string InstanceId, string ExecutionId, DateTime ExecutionCreatedAt, WorkflowApprovalRequest Request);
}
