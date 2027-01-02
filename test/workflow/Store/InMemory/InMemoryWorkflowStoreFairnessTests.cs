// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Limits;

namespace GoldBull.Workflow.Store;

/// <summary>
/// Tests limits and weighted order where they depend on the clock, which the conformance kit cannot move, and what the
/// store says of its limit settings.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class InMemoryWorkflowStoreFairnessTests : IAsyncDisposable
{
	private readonly ManualTimeProvider _clock = new();
	private readonly InMemoryWorkflowStore _store;

	public InMemoryWorkflowStoreFairnessTests()
		// A lease that outlasts the hours a test moves the clock by, or a held step is claimed again.
		=> _store = new InMemoryWorkflowStore(new() { HubName = "fairness", LeaseDuration = TimeSpan.FromDays(7) }, timeProvider: _clock);

	public ValueTask DisposeAsync() => _store.DisposeAsync();

	// Steps that were not due yet rejoin at the clock of the ready steps when they come due, one stride apart. Had they
	// kept the tags they got when they were scheduled, both would start ahead of the backlog; had both taken the same tag,
	// their key would have two turns in a row.
	[Fact]
	public async Task TryClaimStepAsync_ADelayedStepComingDue_SavedNoCredit()
	{
		await _store.SetFairnessSettingsAsync(new WorkflowFairnessSettings { Enabled = true }, cancellationToken: TestContext.Current.CancellationToken);
		await ScheduleAsync("a", 2, TimeSpan.FromSeconds(1));
		await ScheduleAsync("b", 10);
		List<string> served = [];
		for (int index = 0; index < 5; index++)
		{
			served.Add(await ServeAsync());
		}

		_clock.Advance(TimeSpan.FromSeconds(1));
		served.Add(await ServeAsync());
		await ScheduleAsync("c", 1);
		for (int index = 0; index < 4; index++)
		{
			served.Add(await ServeAsync());
		}

		// a takes turns with b, and c starts after the step of b that stands at the same tag and was scheduled before it.
		Assert.Equal(["b", "b", "b", "b", "b", "a", "b", "a", "b", "c"], served);
	}

	// a is held by its cap while b moves the clocks of the rated limit past the two waiting steps of a. The delayed one is
	// not due, so the tag that the lane of a stores has to go to the other, or b is admitted ahead of it for ever.
	[Fact]
	public async Task TryClaimStepAsync_ADelayedStepThatFellBehind_LeavesItsKeyTheTurnOfItsDueStep()
	{
		await _store.SetFairnessSettingsAsync(new WorkflowFairnessSettings { Enabled = true }, cancellationToken: TestContext.Current.CancellationToken);
		await _store.SetFairnessKeyAsync(new WorkflowFairnessKey { Key = "a", Weight = 1, MaxRunning = 1 }, cancellationToken: TestContext.Current.CancellationToken);
		await _store.SetFairnessKeyAsync(new WorkflowFairnessKey { Key = "b", Weight = 2 }, cancellationToken: TestContext.Current.CancellationToken);
		await _store.SetLimitAsync(
			new WorkflowLimitDefinition { Name = "rated", RatePermits = 1, RatePeriod = TimeSpan.FromHours(1), Burst = 1 },
			cancellationToken: TestContext.Current.CancellationToken);
		await ScheduleAsync("a", 1);
		StepClaim held = Assert.IsType<StepClaim>(await _store.TryClaimStepAsync(TimeSpan.Zero, TestContext.Current.CancellationToken));
		await ScheduleAsync("a", 1, TimeSpan.FromDays(1), "rated", WorkflowStepPriority.High, "a-later");
		await ScheduleAsync("a", 1, limit: "rated", instanceId: "a-due");
		await ScheduleAsync("b", 4, limit: "rated", priority: WorkflowStepPriority.High, instanceId: "b-high");
		await ScheduleAsync("b", 12, limit: "rated");
		// The first step of b is admitted already, and each hour gives the rate one more token.
		await ServeAsync();
		for (int index = 0; index < 9; index++)
		{
			_clock.Advance(TimeSpan.FromHours(1));
			await ServeAsync();
		}

		await CompleteAsync(held);
		List<string> served = [];
		for (int index = 0; index < 3; index++)
		{
			_clock.Advance(TimeSpan.FromHours(1));
			served.Add(await ServeAsync());
		}

		Assert.Contains("a", served);
	}

	[Fact]
	public async Task SettingWrites_SayWhetherTheyChangedAnything()
	{
		CancellationToken cancellation = TestContext.Current.CancellationToken;
		WorkflowLimitDefinition limit = new() { Name = "capped", MaxConcurrent = 1 };
		WorkflowFairnessSettings settings = new() { Enabled = true };
		WorkflowFairnessKey key = new() { Key = "a", Weight = 2 };

		Assert.True(await _store.SetLimitAsync(limit, onlyIfAbsent: true, cancellation));
		Assert.False(await _store.SetLimitAsync(limit, onlyIfAbsent: true, cancellation));
		Assert.True(await _store.DeleteLimitAsync(limit.Name, cancellation));
		Assert.False(await _store.DeleteLimitAsync(limit.Name, cancellation));
		Assert.True(await _store.SetFairnessSettingsAsync(settings, onlyIfAbsent: true, cancellation));
		Assert.False(await _store.SetFairnessSettingsAsync(settings, onlyIfAbsent: true, cancellation));
		Assert.True(await _store.SetFairnessKeyAsync(key, onlyIfAbsent: true, cancellation));
		Assert.False(await _store.SetFairnessKeyAsync(key, onlyIfAbsent: true, cancellation));
		Assert.True(await _store.DeleteFairnessKeyAsync(key.Key, cancellation));
		Assert.False(await _store.DeleteFairnessKeyAsync(key.Key, cancellation));
	}

	[Fact]
	public async Task GetFairnessUsageAsync_CountsTheRunningAndTheWaiting_TheLongestQueueFirst()
	{
		await _store.SetFairnessKeyAsync(new WorkflowFairnessKey { Key = "b", Weight = 3, MaxRunning = 1 }, cancellationToken: TestContext.Current.CancellationToken);
		await ScheduleAsync("a", 1);
		await ScheduleAsync("b", 2);

		IReadOnlyList<WorkflowFairnessUsage> usage = await _store.GetFairnessUsageAsync(TestContext.Current.CancellationToken);

		Assert.Equal(["b", "a"], usage.Select(item => item.Key));
		Assert.Equal((3, 1, 1, 1), (usage[0].Weight, usage[0].MaxRunning, usage[0].Running, usage[0].Waiting));
		Assert.Equal(_clock.Now, usage[0].OldestWaitingAt);
		Assert.Equal((1, 0), (usage[1].Running, usage[1].Waiting));
		Assert.Null(usage[1].MaxRunning);
		Assert.Null(usage[1].OldestWaitingAt);
	}

	// The second step holds a start time two seconds ahead; a faster rate takes it back instead of keeping the step waiting
	[Fact]
	public async Task SetLimitAsync_AFasterRate_TakesBackTheStartTimesStillAhead()
	{
		await _store.SetLimitAsync(
			new WorkflowLimitDefinition { Name = "rated", RatePermits = 1, RatePeriod = TimeSpan.FromSeconds(2) },
			cancellationToken: TestContext.Current.CancellationToken);
		await ScheduleAsync("a", 2, limit: "rated");
		await ServeAsync();
		Assert.Null(await _store.TryClaimStepAsync(TimeSpan.Zero, TestContext.Current.CancellationToken));

		await _store.SetLimitAsync(
			new WorkflowLimitDefinition { Name = "rated", RatePermits = 100, RatePeriod = TimeSpan.FromSeconds(1) },
			cancellationToken: TestContext.Current.CancellationToken);
		_clock.Advance(TimeSpan.FromMilliseconds(100));

		Assert.Equal("a", await ServeAsync());
		// The rate holds nothing back any more, and the limit still admits what comes
		_clock.Advance(TimeSpan.FromSeconds(1));
		await _store.AdmitWaitingStepsAsync(TestContext.Current.CancellationToken);
		await ScheduleAsync("b", 1, limit: "rated");
		Assert.Equal("b", await ServeAsync());
	}

	// One instance and one checkpoint; every payload is the key, and the response goes to an inbox nobody reads.
	private async Task ScheduleAsync(
		string key,
		int count,
		TimeSpan delay = default,
		string? limit = null,
		WorkflowStepPriority priority = WorkflowStepPriority.Normal,
		string? instanceId = null)
	{
		instanceId ??= key;
		await _store.CreateWorkflowAsync(new CreateWorkflowRequest
		{
			InstanceId = instanceId,
			ExecutionId = "first",
			ExecutionCreatedAt = _clock.Now,
			Name = "Fairness",
			Version = "1.0",
			StartMessagePayload = "{}",
			DedupeStatuses = [],
		}, TestContext.Current.CancellationToken).ConfigureAwait(false);
		WorkflowClaim claim = Assert.IsType<WorkflowClaim>(
			await _store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.Zero, TestContext.Current.CancellationToken).ConfigureAwait(false));
		Assert.Equal(instanceId, claim.InstanceId);
		await _store.CheckpointWorkflowAsync(new WorkflowStoreCheckpoint
		{
			InstanceId = instanceId,
			ExecutionId = "first",
			ExecutionCreatedAt = claim.ExecutionCreatedAt,
			LockToken = claim.LockToken,
			NewHistoryEvents = [],
			ConsumedMessageIds = [.. claim.Messages.Select(message => message.MessageId)],
			WorkflowMessages = [],
			TimerMessages = [],
			StepMessages = [.. Enumerable.Range(0, count).Select(_ => new WorkflowOutboundMessage
			{
				TargetInstanceId = instanceId,
				Payload = key,
				FairnessKey = key,
				Limit = limit is null ? null : new WorkflowStepLimit(limit),
				Priority = priority,
				AvailableAt = delay == default ? null : _clock.Now + delay,
			})],
			State = null,
		}, TestContext.Current.CancellationToken).ConfigureAwait(false);
	}

	private async Task<string> ServeAsync()
	{
		StepClaim claim = Assert.IsType<StepClaim>(await _store.TryClaimStepAsync(TimeSpan.Zero, TestContext.Current.CancellationToken).ConfigureAwait(false));
		await CompleteAsync(claim).ConfigureAwait(false);
		return claim.Payload;
	}

	private Task CompleteAsync(StepClaim claim)
		=> _store.CompleteStepAsync(new StepCompletion
		{
			MessageId = claim.MessageId,
			LockToken = claim.LockToken,
			Response = new WorkflowOutboundMessage { TargetInstanceId = "nobody", Payload = "{}" },
		}, TestContext.Current.CancellationToken);
}
