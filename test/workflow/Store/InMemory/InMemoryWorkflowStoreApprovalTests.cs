// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Store.Internal;

namespace GoldBull.Workflow.Store;

/// <summary>
/// Tests of the approval facet for what the kit leaves open: that a decision wakes a waiting worker, that a refused
/// write leaves no approval behind, name restrictions over several pages, and the lease of a notice.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class InMemoryWorkflowStoreApprovalTests : IAsyncDisposable
{
	private static readonly InMemoryWorkflowStoreOptions _options = new() { HubName = "approvals" };
	private static readonly TimeSpan _long = TimeSpan.FromMinutes(5);

	// Only fails a test that would otherwise hang.
	private static readonly TimeSpan _patience = TimeSpan.FromSeconds(10);

	private readonly InMemoryWorkflowDatabase _database = new();
	private readonly ManualTimeProvider _clock = new();
	private readonly InMemoryWorkflowStore _store;

	// Fires no timer, so a claim of this store that waits can only be woken by a signal.
	private readonly InMemoryWorkflowStore _worker;

	public InMemoryWorkflowStoreApprovalTests()
	{
		_store = new InMemoryWorkflowStore(_options, _database, _clock);
		_worker = new InMemoryWorkflowStore(_options, _database, new StalledTimeProvider());
	}

	private IWorkflowApprovalStore Approvals => Assert.IsAssignableFrom<IWorkflowApprovalStore>((object)_store);

	public async ValueTask DisposeAsync()
	{
		await _store.DisposeAsync().ConfigureAwait(false);
		await _worker.DisposeAsync().ConfigureAwait(false);
	}

	[Fact]
	public async Task ResolveApprovalAsync_Accepted_WakesAWaitingWorker()
	{
		// The worker's clock is the real one, so the approval has to be open by that clock too.
		_clock.Advance(DateTime.UtcNow - _clock.Now);
		WorkflowApprovalRequest approval = Approval("one", "gate");
		await OpenAsync("one", approval);
		Task<WorkflowClaim?> claim = _worker.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, _long, TestContext.Current.CancellationToken);
		Assert.False(claim.IsCompleted);

		Assert.Equal(WorkflowApprovalResolveResult.Accepted, await ResolveAsync(approval));

		Assert.Equal("one", (await claim.WaitAsync(_patience, TestContext.Current.CancellationToken))?.InstanceId);
	}

	// A refused decision changes nothing, so no watch is told of one.
	[Fact]
	public async Task ResolveApprovalAsync_Refused_SignalsNothing()
	{
		WorkflowApprovalRequest approval = Approval("one", "gate");
		await OpenAsync("one", approval);
		await using IAsyncEnumerator<WorkflowChange> watch = _store
			.WatchAsync(new WorkflowChangeFilter(), TestContext.Current.CancellationToken)
			.GetAsyncEnumerator(TestContext.Current.CancellationToken);
		Assert.Equal(WorkflowChange.Resync, await NextAsync(watch));

		Assert.Equal(WorkflowApprovalResolveResult.NotAllowed, await ResolveAsync(approval, ApprovalDecision.TimeOut));
		await CreateAsync("two");

		Assert.Equal(WorkflowChangeKind.Created, (await NextAsync(watch)).Kind);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	public async Task ResolveApprovalAsync_WithoutATarget_ReturnsNotAllowed(string? target)
	{
		WorkflowApprovalRequest approval = Approval("one", "gate");
		await OpenAsync("one", approval);

		WorkflowStoreApprovalResolution resolution = Resolution(approval, ApprovalDecision.Approve) with
		{
			Message = new WorkflowOutboundMessage { TargetInstanceId = target!, Payload = "{}" },
		};

		Assert.Equal(WorkflowApprovalResolveResult.NotAllowed, await Approvals.ResolveApprovalAsync(resolution, TestContext.Current.CancellationToken));
		Assert.Equal(WorkflowApprovalStatus.Pending, (await ReadAsync("gate"))?.Status);
	}

	// The expiry is the store's clock's to judge, to the instant.
	[Fact]
	public async Task ResolveApprovalAsync_AtTheExpiry_ReturnsExpired()
	{
		WorkflowApprovalRequest approval = Approval("one", "gate");
		await OpenAsync("one", approval);
		_clock.Advance(approval.ExpiresAt - _clock.Now);

		Assert.Equal(WorkflowApprovalResolveResult.Expired, await ResolveAsync(approval));
	}

	[Theory]
	[InlineData("lease")]
	[InlineData("message")]
	[InlineData("approval")]
	public async Task GetApprovalAsync_AfterARefusedCheckpoint_ReturnsNull(string fault)
	{
		WorkflowClaim claim = await ClaimNewAsync("one");
		WorkflowStoreCheckpoint checkpoint = Checkpoint(claim, Approval("one", "gate"));
		WorkflowStoreCheckpoint refused = fault switch
		{
			"lease" => checkpoint with { LockToken = Guid.NewGuid().ToString() },
			"message" => checkpoint with { WorkflowMessages = [new WorkflowOutboundMessage { TargetInstanceId = null!, Payload = "{}" }] },

			// The bad opening comes last, so that a store that checks as it applies has applied something by then.
			_ => checkpoint with
			{
				Approvals = new() { Opened = [.. checkpoint.Approvals!.Opened, Opening(Approval("one", null!))], Closed = [] },
			},
		};

		await Assert.ThrowsAnyAsync<WorkflowStoreException>(() => _store.CheckpointWorkflowAsync(refused, TestContext.Current.CancellationToken));

		Assert.Null(await ReadAsync("gate"));
		Assert.Null(await ClaimNoticeAsync());
	}

	[Fact]
	public async Task GetApprovalAsync_AfterDeletingTheHub_ReturnsNull()
	{
		await OpenAsync("one", Approval("one", "gate"));

		await _store.DeleteAsync(TestContext.Current.CancellationToken);

		Assert.Null(await ReadAsync("gate"));
		Assert.Null(await ClaimNoticeAsync());
	}

	// The name is that of the execution that asked. An approval whose execution does not exist has none.
	[Theory]
	[InlineData("Orders/*", "a b c")]
	[InlineData("Orders/*,Billing/*", "a b c d")]
	[InlineData("**", "a b c d e")]
	[InlineData("*", "a b c d e gone")]
	[InlineData(null, "a b c d e gone")]
	[InlineData("", "")]
	public async Task QueryApprovalsAsync_UnderANameRestriction_PagesThroughTheAllowedOnes(string? patterns, string expected)
	{
		string[] names = ["Orders/Create", "Orders/Cancel", "Orders/Refund", "Billing/Charge", "Audit/Export"];
		for (int i = 0; i < names.Length; i++)
		{
			string id = ((char)('a' + i)).ToString();
			await OpenAsync(id, Approval(id, id), name: names[i]);
		}

		await OpenAsync("f", Approval("f", "gone") with { ExecutionId = "never" });
		string[]? allowed = patterns?.Split(',', StringSplitOptions.RemoveEmptyEntries);

		List<string> listed = await ListAsync(new WorkflowApprovalQuery { AllowedNamePatterns = allowed, PageSize = 2 });

		Assert.Equal(expected, string.Join(' ', listed));
	}

	[Fact]
	public async Task QueryApprovalsAsync_AskedForAtOneInstant_AreOrderedByTheirIds()
	{
		foreach (string id in (string[])["c", "a", "b"])
		{
			await OpenAsync(id, Approval(id, id));
		}

		Assert.Equal(["a", "b", "c"], await ListAsync(new WorkflowApprovalQuery { PageSize = 1 }));
	}

	[Fact]
	public async Task QueryApprovalsAsync_WithAPageSizeAboveTheLimit_ReturnsAThousandAndContinues()
	{
		WorkflowClaim claim = await ClaimNewAsync("one");
		WorkflowStoreCheckpoint checkpoint = Checkpoint(claim, Approval("one", "gate"));
		await _store.CheckpointWorkflowAsync(
			checkpoint with
			{
				Approvals = new() { Opened = [.. Enumerable.Range(0, 1001).Select(i => Opening(Approval("one", $"gate-{i:D4}")))], Closed = [] },
			},
			TestContext.Current.CancellationToken);

		WorkflowApprovalQueryResult page = await Approvals.QueryApprovalsAsync(
			new WorkflowApprovalQuery { PageSize = 5000 }, TestContext.Current.CancellationToken);

		Assert.Equal(1000, page.Approvals.Count);
		Assert.NotNull(page.ContinuationToken);
	}

	[Fact]
	public async Task QueryApprovalsAsync_WithATokenItDidNotIssue_IsRefused()
		=> await Assert.ThrowsAsync<WorkflowStoreException>(() => Approvals.QueryApprovalsAsync(
			new WorkflowApprovalQuery { ContinuationToken = "not a token" }, TestContext.Current.CancellationToken));

	[Fact]
	public async Task TryClaimApprovalNoticeAsync_AfterTheLeaseExpired_HandsItOutAgain()
	{
		await OpenAsync("one", Approval("one", "gate"));
		WorkflowApprovalNoticeClaim first = Assert.IsType<WorkflowApprovalNoticeClaim>(await ClaimNoticeAsync());
		Assert.Equal(_clock.Now + _options.LeaseDuration, first.LockedUntil);
		Assert.Null(await ClaimNoticeAsync());

		_clock.Advance(_options.LeaseDuration);
		WorkflowApprovalNoticeClaim second = Assert.IsType<WorkflowApprovalNoticeClaim>(await ClaimNoticeAsync());

		Assert.Equal(first.NoticeId, second.NoticeId);
		Assert.Equal(2, second.DequeueCount);
	}

	[Fact]
	public async Task TryClaimApprovalNoticeAsync_WhileWaiting_ReturnsTheNoticeThatArrives()
	{
		Task<WorkflowApprovalNoticeClaim?> claim = Approvals.TryClaimApprovalNoticeAsync(_long, TestContext.Current.CancellationToken);
		Assert.False(claim.IsCompleted);

		await OpenAsync("one", Approval("one", "gate"));

		Assert.Equal("gate", (await claim.WaitAsync(_patience, TestContext.Current.CancellationToken))?.Approval.Request.ApprovalId);
	}

	[Fact]
	public async Task AcknowledgeApprovalNoticeAsync_ASecondTime_ThrowsLeaseLost()
	{
		await OpenAsync("one", Approval("one", "gate"));
		WorkflowApprovalNoticeClaim notice = Assert.IsType<WorkflowApprovalNoticeClaim>(await ClaimNoticeAsync());
		await Approvals.AcknowledgeApprovalNoticeAsync(notice.NoticeId, notice.LockToken, TestContext.Current.CancellationToken);

		await Assert.ThrowsAsync<LeaseLostException>(
			() => Approvals.AcknowledgeApprovalNoticeAsync(notice.NoticeId, notice.LockToken, TestContext.Current.CancellationToken));
		await Approvals.AbandonApprovalNoticeAsync(notice.NoticeId, "not-a-token", TimeSpan.Zero, TestContext.Current.CancellationToken);
	}

	// A delay past the last instant there is gets refused, and a refused call leaves the lease where it was.
	[Fact]
	public async Task AbandonApprovalNoticeAsync_WithADelayPastTheEndOfTime_KeepsTheLease()
	{
		await OpenAsync("one", Approval("one", "gate"));
		WorkflowApprovalNoticeClaim notice = Assert.IsType<WorkflowApprovalNoticeClaim>(await ClaimNoticeAsync());

		await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
			() => Approvals.AbandonApprovalNoticeAsync(notice.NoticeId, notice.LockToken, TimeSpan.MaxValue, TestContext.Current.CancellationToken));

		await Approvals.AcknowledgeApprovalNoticeAsync(notice.NoticeId, notice.LockToken, TestContext.Current.CancellationToken);
	}

	private static async Task<WorkflowChange> NextAsync(IAsyncEnumerator<WorkflowChange> watch)
	{
		Assert.True(await watch.MoveNextAsync().AsTask().WaitAsync(_patience, TestContext.Current.CancellationToken).ConfigureAwait(false));
		return watch.Current;
	}

	private WorkflowApprovalRequest Approval(string instanceId, string approvalId) => new()
	{
		ApprovalId = approvalId,
		InstanceId = instanceId,
		ExecutionId = "first",
		TaskScheduledId = 0,
		GroupName = "operations",
		Description = "Approval",
		RequestedAt = _clock.Now,
		ExpiresAt = _clock.Now.AddHours(1),
	};

	private static WorkflowStoreApprovalOpening Opening(WorkflowApprovalRequest approval) => new()
	{
		Approval = approval,
		TimeoutMessage = new WorkflowOutboundMessage { TargetInstanceId = approval.InstanceId, Payload = "{}", AvailableAt = approval.ExpiresAt },
	};

	private static WorkflowStoreApprovalResolution Resolution(WorkflowApprovalRequest approval, ApprovalDecision decision) => new()
	{
		ApprovalId = approval.ApprovalId,
		Result = new ApprovalResult(decision),
		Message = new WorkflowOutboundMessage { TargetInstanceId = approval.InstanceId, Payload = "{}" },
	};

	// The first checkpoint of a new instance, which consumes its start message and opens the approval.
	private static WorkflowStoreCheckpoint Checkpoint(WorkflowClaim claim, WorkflowApprovalRequest approval) => new()
	{
		InstanceId = claim.InstanceId,
		ExecutionId = claim.ExecutionId,
		ExecutionCreatedAt = claim.ExecutionCreatedAt,
		LockToken = claim.LockToken,
		NewHistoryEvents = [],
		ConsumedMessageIds = [.. claim.Messages.Select(message => message.MessageId)],
		WorkflowMessages = [],
		TimerMessages = [],
		StepMessages = [],
		State = null,
		Approvals = new() { Opened = [Opening(approval)], Closed = [] },
	};

	private Task CreateAsync(string instanceId, string name = "Order")
		=> _store.CreateWorkflowAsync(new CreateWorkflowRequest
		{
			InstanceId = instanceId,
			ExecutionId = "first",
			ExecutionCreatedAt = _clock.Now,
			Name = name,
			Version = "1.0",
			StartMessagePayload = "{}",
			DedupeStatuses = [],
		}, TestContext.Current.CancellationToken);

	private async Task<WorkflowClaim> ClaimNewAsync(string instanceId, string name = "Order")
	{
		await CreateAsync(instanceId, name).ConfigureAwait(false);
		WorkflowClaim? claim = await _store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.Zero, TestContext.Current.CancellationToken).ConfigureAwait(false);
		return Assert.IsType<WorkflowClaim>(claim);
	}

	private async Task OpenAsync(string instanceId, WorkflowApprovalRequest approval, string name = "Order")
	{
		WorkflowClaim claim = await ClaimNewAsync(instanceId, name).ConfigureAwait(false);
		await _store.CheckpointWorkflowAsync(Checkpoint(claim, approval), TestContext.Current.CancellationToken).ConfigureAwait(false);
	}

	private Task<WorkflowApprovalResolveResult> ResolveAsync(WorkflowApprovalRequest approval, ApprovalDecision decision = ApprovalDecision.Approve)
		=> Approvals.ResolveApprovalAsync(Resolution(approval, decision), TestContext.Current.CancellationToken);

	private Task<WorkflowApproval?> ReadAsync(string approvalId)
		=> Approvals.GetApprovalAsync(approvalId, TestContext.Current.CancellationToken);

	private Task<WorkflowApprovalNoticeClaim?> ClaimNoticeAsync()
		=> Approvals.TryClaimApprovalNoticeAsync(TimeSpan.Zero, TestContext.Current.CancellationToken);

	// Every page, so that paging that skips or repeats an approval shows up.
	private async Task<List<string>> ListAsync(WorkflowApprovalQuery query)
	{
		List<string> ids = [];
		string? continuationToken = null;
		do
		{
			WorkflowApprovalQueryResult page = await Approvals.QueryApprovalsAsync(
				query with { ContinuationToken = continuationToken }, TestContext.Current.CancellationToken).ConfigureAwait(false);
			Assert.True(page.Approvals.Count <= query.PageSize);
			ids.AddRange(page.Approvals.Select(approval => approval.Request.ApprovalId));
			continuationToken = page.ContinuationToken;
		}
		while (continuationToken is not null);

		return ids;
	}
}
