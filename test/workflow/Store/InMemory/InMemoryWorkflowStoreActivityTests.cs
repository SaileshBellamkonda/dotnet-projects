// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Schedules;
using GoldBull.Workflow.Store.Internal;

namespace GoldBull.Workflow.Store;

/// <summary>
/// Tests the reading of what a store has to do. It decides whether a test clock may skip ahead and how far, so work a claim
/// would take reads as busy, work nothing can claim does not, and only work that waits for a time names one.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class InMemoryWorkflowStoreActivityTests : IAsyncDisposable
{
	private static readonly TimeSpan _hour = TimeSpan.FromHours(1);

	private readonly ManualTimeProvider _time = new();
	private readonly InMemoryWorkflowStore _store;

	public InMemoryWorkflowStoreActivityTests()
		=> _store = new InMemoryWorkflowStore(new InMemoryWorkflowStoreOptions { HubName = "activity" }, timeProvider: _time);

	public ValueTask DisposeAsync() => _store.DisposeAsync();

	[Fact]
	public void ReadActivity_EmptyStore_IsIdleWithNothingDue()
		=> Assert.Equal(new InMemoryStoreActivity(IsBusy: false, NextDueAt: null, NextScheduleAt: null), Read(schedules: true, notices: true));

	[Fact]
	public async Task ReadActivity_NewInstance_IsBusy()
	{
		await CreateAsync("one");

		AssertBusy(Read());
	}

	[Fact]
	public async Task ReadActivity_ClaimedInstance_IsBusy()
	{
		await CreateAsync("one");
		_ = await ClaimAsync();

		AssertBusy(Read());
	}

	[Fact]
	public async Task ReadActivity_Timers_AreDueAtTheEarliestAndBusyOnceItIsReached()
	{
		await CreateAsync("one");
		await CheckpointAsync(await ClaimAsync(), timers: [_time.Now + (3 * _hour), _time.Now + (2 * _hour)]);
		DateTime first = _time.Now + (2 * _hour);

		AssertDueAt(first, Read());
		_time.Advance(2 * _hour);

		AssertBusy(Read());
		Assert.NotNull(await TryClaimAsync());
	}

	// A step a retry policy delays is queued with the time it may run at and no lease.
	[Fact]
	public async Task ReadActivity_DelayedStep_IsDueWhenItMayRun()
	{
		await CreateAsync("one");
		await CheckpointAsync(await ClaimAsync(), steps: [_time.Now + _hour]);
		DateTime due = _time.Now + _hour;

		AssertDueAt(due, Read());
		_time.Advance(_hour);

		AssertBusy(Read());
		Assert.NotNull(await TryClaimStepAsync());
	}

	[Fact]
	public async Task ReadActivity_ClaimedStep_IsBusy()
	{
		await CreateAsync("one");
		await CheckpointAsync(await ClaimAsync(), steps: [null]);
		AssertBusy(Read());

		Assert.NotNull(await TryClaimStepAsync());

		AssertBusy(Read());
	}

	[Fact]
	public async Task ReadActivity_ScheduledStart_IsDueAtTheStart()
	{
		await CreateAsync("one", _time.Now + _hour);

		AssertDueAt(_time.Now + _hour, Read());
		Assert.Null(await TryClaimAsync());
	}

	[Fact]
	public async Task ReadActivity_OpenApprovalWithATimeout_IsDueAtTheExpiry()
	{
		await OpenApprovalAsync();

		AssertDueAt(_time.Now + _hour, Read());
	}

	// A notice is delivered only by a gate, so it counts only for a caller that has one.
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task ReadActivity_ApprovalNotice_CountsOnlyWhenNoticesDo(bool included)
	{
		await OpenApprovalAsync();

		Assert.Equal(included, Read(notices: included).IsBusy);
	}

	[Fact]
	public async Task ReadActivity_AcknowledgedApprovalNotice_IsIdle()
	{
		await OpenApprovalAsync();
		WorkflowApprovalNoticeClaim notice = await ClaimNoticeAsync();
		Assert.True(Read(notices: true).IsBusy);

		await _store.AcknowledgeApprovalNoticeAsync(notice.NoticeId, notice.LockToken, TestContext.Current.CancellationToken);

		Assert.False(Read(notices: true).IsBusy);
	}

	// The store marks an abandoned notice with a later time and no lease. Skipping to it would use up its deliveries.
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task ReadActivity_AbandonedApprovalNotice_IsBusyAndNotDue(bool included)
	{
		await OpenApprovalAsync();
		WorkflowApprovalNoticeClaim notice = await ClaimNoticeAsync();

		await _store.AbandonApprovalNoticeAsync(notice.NoticeId, notice.LockToken, TimeSpan.FromMinutes(1), TestContext.Current.CancellationToken);
		InMemoryStoreActivity activity = Read(notices: included);

		Assert.Equal(included, activity.IsBusy);
		Assert.Equal(_time.Now + _hour, activity.NextDueAt);
	}

	[Fact]
	public async Task ReadActivity_AbandonedWorkflow_IsBusyAndNotTheNextDueTime()
	{
		await CreateAsync("waiting", _time.Now + _hour);
		await CreateAsync("one");
		WorkflowClaim claim = await ClaimAsync();

		await _store.AbandonWorkflowAsync("one", claim.LockToken, TimeSpan.FromMinutes(1), TestContext.Current.CancellationToken);
		InMemoryStoreActivity held = Read();
		_time.Advance(TimeSpan.FromMinutes(1));

		Assert.True(held.IsBusy);
		Assert.Equal(new DateTime(2026, 1, 1, 13, 0, 0, DateTimeKind.Utc), held.NextDueAt);
		Assert.True(Read().IsBusy);
		Assert.NotNull(await TryClaimAsync());
	}

	[Fact]
	public async Task ReadActivity_AbandonedStep_IsBusyAndNotTheNextDueTime()
	{
		await CreateAsync("one");
		await CheckpointAsync(await ClaimAsync(), steps: [null]);
		StepClaim? claim = await TryClaimStepAsync();
		Assert.NotNull(claim);

		await _store.AbandonStepAsync(claim.MessageId, claim.LockToken, TimeSpan.FromMinutes(1), TestContext.Current.CancellationToken);

		AssertBusy(Read());
		Assert.Null(await TryClaimStepAsync());
	}

	// What is sent to a suspended instance waits in the inbox until a turn takes it in; after that nothing is left to do.
	[Fact]
	public async Task ReadActivity_SuspendedInstance_IsBusyWhileAMessageWaitsInItsInbox()
	{
		await CreateAsync("one");
		await CheckpointAsync(await ClaimAsync(), WorkflowStatus.Suspended);
		Assert.Equal(new InMemoryStoreActivity(IsBusy: false, NextDueAt: null, NextScheduleAt: null), Read());

		await SendAsync("one");
		AssertBusy(Read());
		await CheckpointAsync(await ClaimAsync(), WorkflowStatus.Suspended);

		Assert.False(Read().IsBusy);
		Assert.Null(Read().NextDueAt);
	}

	[Fact]
	public async Task ReadActivity_MessageToAFinishedInstance_IsIdle()
	{
		await CreateAsync("one");
		await CheckpointAsync(await ClaimAsync(), WorkflowStatus.Completed);

		await SendAsync("one");

		Assert.Equal(new InMemoryStoreActivity(IsBusy: false, NextDueAt: null, NextScheduleAt: null), Read());
		Assert.Null(await TryClaimAsync());
	}

	// A worker that registers no entity never takes entity work, so it must not hold a caller back.
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task ReadActivity_MessageToAnEntity_CountsOnlyWhenEntitiesDo(bool included)
	{
		await _store.SendMessagesAsync(
			[
				new WorkflowOutboundMessage
				{
					TargetInstanceId = "@counter@one",
					Payload = "{}",
					TargetInstanceBootstrap = new WorkflowInstanceBootstrap { ExecutionId = "first", ExecutionCreatedAt = _time.Now, Name = "counter", Version = string.Empty },
				},
				new WorkflowOutboundMessage { TargetInstanceId = "@counter@one", Payload = "{}", AvailableAt = _time.Now + _hour },
			],
			TestContext.Current.CancellationToken);

		InMemoryStoreActivity activity = Read(entities: included);

		Assert.Equal(new InMemoryStoreActivity(included, NextDueAt: null, NextScheduleAt: null), activity);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task ReadActivity_DueSchedule_CountsOnlyWhenSchedulesDo(bool included)
	{
		await CreateScheduleAsync(_time.Now);

		InMemoryStoreActivity activity = Read(schedules: included);

		Assert.Equal(new InMemoryStoreActivity(included, NextDueAt: null, NextScheduleAt: null), activity);
	}

	[Fact]
	public async Task TryClaimDueScheduleAsync_WhileSchedulesAreHeld_ClaimsNothingUntilTheyAreReleased()
	{
		await CreateScheduleAsync(_time.Now);
		_store.SchedulesHeld = true;

		Assert.Null(await _store.TryClaimDueScheduleAsync(TimeSpan.FromMinutes(1), TestContext.Current.CancellationToken));

		_store.SchedulesHeld = false;
		Assert.NotNull(await _store.TryClaimDueScheduleAsync(TimeSpan.FromMinutes(1), TestContext.Current.CancellationToken));
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task ReadActivity_LaterSchedule_IsReportedApartAndOnlyWhenSchedulesCount(bool included)
	{
		await CreateScheduleAsync(_time.Now + _hour);

		InMemoryStoreActivity activity = Read(schedules: included);

		Assert.Equal(new InMemoryStoreActivity(IsBusy: false, NextDueAt: null, included ? _time.Now + _hour : null), activity);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task ReadActivity_ClaimedSchedule_IsBusyOnlyWhenSchedulesCount(bool included)
	{
		await CreateScheduleAsync(_time.Now);
		Assert.NotNull(await _store.TryClaimDueScheduleAsync(TimeSpan.FromMinutes(1), TestContext.Current.CancellationToken));

		Assert.Equal(included, Read(schedules: included).IsBusy);
	}

	[Fact]
	public async Task ReadActivity_PausedSchedule_IsIdle()
	{
		await CreateScheduleAsync(_time.Now);

		_ = await _store.SetSchedulePausedAsync("nightly", true, null, null, null, TestContext.Current.CancellationToken);

		Assert.Equal(new InMemoryStoreActivity(IsBusy: false, NextDueAt: null, NextScheduleAt: null), Read(schedules: true));
	}

	private static void AssertBusy(InMemoryStoreActivity activity)
	{
		Assert.True(activity.IsBusy);
		Assert.Null(activity.NextDueAt);
	}

	private static void AssertDueAt(DateTime expected, InMemoryStoreActivity activity)
	{
		Assert.False(activity.IsBusy);
		Assert.Equal(expected, activity.NextDueAt);
	}

	private InMemoryStoreActivity Read(bool schedules = false, bool notices = false, bool entities = true) => _store.ReadActivity(schedules, notices, entities);

	private Task CreateAsync(string instanceId, DateTime? scheduledStart = null)
		=> _store.CreateWorkflowAsync(new CreateWorkflowRequest
		{
			InstanceId = instanceId,
			ExecutionId = "first",
			ExecutionCreatedAt = _time.Now,
			Name = "Order",
			Version = "1.0",
			StartMessagePayload = "{}",
			ScheduledStartTime = scheduledStart,
			DedupeStatuses = [],
		}, TestContext.Current.CancellationToken);

	private Task SendAsync(string instanceId)
		=> _store.SendMessagesAsync([new WorkflowOutboundMessage { TargetInstanceId = instanceId, Payload = "{}" }], TestContext.Current.CancellationToken);

	private Task<WorkflowClaim?> TryClaimAsync()
		=> _store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.Zero, TestContext.Current.CancellationToken);

	private async Task<WorkflowClaim> ClaimAsync()
		=> Assert.IsType<WorkflowClaim>(await TryClaimAsync().ConfigureAwait(false));

	private Task<StepClaim?> TryClaimStepAsync()
		=> _store.TryClaimStepAsync(TimeSpan.Zero, TestContext.Current.CancellationToken);

	private async Task<WorkflowApprovalNoticeClaim> ClaimNoticeAsync()
		=> Assert.IsType<WorkflowApprovalNoticeClaim>(
			await _store.TryClaimApprovalNoticeAsync(TimeSpan.Zero, TestContext.Current.CancellationToken).ConfigureAwait(false));

	// A turn that consumes what was claimed and leaves the instance in a status, with the timers and steps it scheduled.
	// A null step time is a step that may run at once.
	private Task CheckpointAsync(
		WorkflowClaim claim,
		WorkflowStatus status = WorkflowStatus.Running,
		DateTime[]? timers = null,
		DateTime?[]? steps = null,
		WorkflowStoreApprovalChanges? approvals = null)
		=> _store.CheckpointWorkflowAsync(new WorkflowStoreCheckpoint
		{
			InstanceId = claim.InstanceId,
			ExecutionId = claim.ExecutionId,
			ExecutionCreatedAt = claim.ExecutionCreatedAt,
			LockToken = claim.LockToken,
			NewHistoryEvents = [],
			ConsumedMessageIds = [.. claim.Messages.Select(message => message.MessageId)],
			WorkflowMessages = [],
			TimerMessages = [.. (timers ?? []).Select(dueAt => new WorkflowOutboundMessage { TargetInstanceId = claim.InstanceId, Payload = "{}", AvailableAt = dueAt })],
			StepMessages = [.. (steps ?? []).Select(dueAt => new WorkflowOutboundMessage { TargetInstanceId = claim.InstanceId, Payload = "{}", AvailableAt = dueAt })],
			State = new WorkflowSnapshot
			{
				Instance = new WorkflowInstanceId { InstanceId = claim.InstanceId, ExecutionId = claim.ExecutionId },
				Name = "Order",
				Status = status,
			},
			Approvals = approvals,
		}, TestContext.Current.CancellationToken);

	// An approval that expires in an hour, with its opened notice still to be delivered.
	private async Task OpenApprovalAsync()
	{
		await CreateAsync("one").ConfigureAwait(false);
		WorkflowClaim claim = await ClaimAsync().ConfigureAwait(false);
		WorkflowApprovalRequest approval = new()
		{
			ApprovalId = "gate",
			InstanceId = claim.InstanceId,
			ExecutionId = claim.ExecutionId,
			TaskScheduledId = 0,
			GroupName = "operations",
			Description = "Approval",
			RequestedAt = _time.Now,
			ExpiresAt = _time.Now + _hour,
		};
		WorkflowStoreApprovalOpening opening = new()
		{
			Approval = approval,
			TimeoutMessage = new WorkflowOutboundMessage { TargetInstanceId = claim.InstanceId, Payload = "{}", AvailableAt = approval.ExpiresAt },
		};

		await CheckpointAsync(claim, approvals: new() { Opened = [opening], Closed = [] }).ConfigureAwait(false);
	}

	private Task<WorkflowSchedule> CreateScheduleAsync(DateTime nextDueAt)
		=> _store.CreateScheduleAsync(
			new WorkflowScheduleDefinition { Id = "nightly", WorkflowName = "Order", Cron = "0 2 * * *" },
			nextDueAt,
			null,
			TestContext.Current.CancellationToken);
}
