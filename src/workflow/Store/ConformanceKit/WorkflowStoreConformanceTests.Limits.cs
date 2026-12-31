// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;

using GoldBull.Workflow.Limits;
using GoldBull.Workflow.Schedules;

namespace GoldBull.Workflow.Store.Conformance;

/// <summary>
/// Exercises <see cref="IWorkflowLimitStore"/>: concurrency limits, running caps, rates and priority, and the fairness key
/// that a store keeps with an instance. Skipped for a store without the facet.
/// </summary>
/// <remarks>
/// The expectations are what the XML documentation of the facet, the records and the message fields states. Weighted order
/// is not covered here.
/// </remarks>
public abstract partial class WorkflowStoreConformanceTests
{
	private static readonly string[] _levels = ["high", "normal", "low"];

	/// <summary>A limit admits no more steps of each key than it has room for, however many writers queue at once.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Limits_AConcurrencyLimit_HoldsForEachKeyAcrossParallelWriters()
	{
		IWorkflowLimitStore limits = RequireLimitStore();
		await SetConcurrencyAsync(limits, "api", 2).ConfigureAwait(false);
		List<Writer> writers = await OpenWritersAsync(12).ConfigureAwait(false);

		await Task.WhenAll(writers.Select((writer, index) => ScheduleAsync(
			writer, LimitStep($"step-{index}", new WorkflowStepLimit("api", index % 2 == 0 ? "even" : "odd"))))).ConfigureAwait(false);

		IReadOnlyList<StepClaim> claims = await ClaimAllStepsAsync().ConfigureAwait(false);
		Assert.Equal(4, claims.Count);
		IReadOnlyList<WorkflowLimitUsage> usage = await limits.GetLimitUsageAsync("api", TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.Equal(2, usage.Count);
		Assert.All(usage, entry =>
		{
			Assert.True(entry.IsDefined);
			Assert.Equal(2, entry.Running);
			Assert.Equal(4, entry.Waiting);
			Assert.NotNull(entry.OldestWaitingAt);
		});
	}

	/// <summary>A key's running cap, its own or the default of the hub, holds however many writers queue at once.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Limits_ARunningCap_HoldsForEachFairnessKeyAcrossParallelWriters()
	{
		IWorkflowLimitStore limits = RequireLimitStore();
		await SetDefaultCapAsync(limits, 3).ConfigureAwait(false);
		await SetCapAsync(limits, "capped", 2).ConfigureAwait(false);
		List<Writer> writers = await OpenWritersAsync(12).ConfigureAwait(false);

		await Task.WhenAll(writers.Select((writer, index) => ScheduleAsync(
			writer, LimitStep($"{(index % 2 == 0 ? "capped" : "other")}-{index}", fairnessKey: index % 2 == 0 ? "capped" : "other")))).ConfigureAwait(false);

		IReadOnlyList<StepClaim> claims = await ClaimAllStepsAsync().ConfigureAwait(false);
		Assert.Equal(2, claims.Count(claim => claim.Payload.Contains("capped-", StringComparison.Ordinal)));
		Assert.Equal(3, claims.Count(claim => claim.Payload.Contains("other-", StringComparison.Ordinal)));
	}

	/// <summary>A step needs room in its limit and under its key's cap, and holds neither while it waits for the other.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Limits_ALimitAndACap_AreCheckedTogether()
	{
		IWorkflowLimitStore limits = RequireLimitStore();
		await SetConcurrencyAsync(limits, "api", 2).ConfigureAwait(false);
		await SetDefaultCapAsync(limits, 1).ConfigureAwait(false);
		WorkflowStepLimit limit = new("api");

		await ScheduleStepAsync(LimitStep("a-1", limit, fairnessKey: "a")).ConfigureAwait(false);
		await ScheduleStepAsync(LimitStep("a-2", limit, fairnessKey: "a")).ConfigureAwait(false);
		await ScheduleStepAsync(LimitStep("b-1", limit, fairnessKey: "b")).ConfigureAwait(false);

		// a-2 is held by the cap of its key, so it leaves the second place of the limit to b-1.
		IReadOnlyList<StepClaim> claims = await ClaimAllStepsAsync().ConfigureAwait(false);
		AssertSteps(claims, "a-1", "b-1");

		await CompleteAsync(FindStep(claims, "a-1")).ConfigureAwait(false);
		AssertSteps(await ClaimAllStepsAsync().ConfigureAwait(false), "a-2");
	}

	/// <summary>A completed step gives its place to the oldest step that waits for it.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Limits_CompletingAStep_AdmitsTheNextWaitingOne()
	{
		IWorkflowLimitStore limits = RequireLimitStore();
		await SetConcurrencyAsync(limits, "api", 1).ConfigureAwait(false);
		for (int index = 1; index <= 3; index++)
		{
			await ScheduleStepAsync(LimitStep($"step-{index}", new WorkflowStepLimit("api"))).ConfigureAwait(false);
		}

		for (int index = 1; index <= 3; index++)
		{
			StepClaim claim = Assert.Single(await ClaimAllStepsAsync().ConfigureAwait(false));
			Assert.Equal(StepPayload($"step-{index}"), claim.Payload);
			await CompleteAsync(claim).ConfigureAwait(false);
		}

		Assert.Empty(await ClaimAllStepsAsync().ConfigureAwait(false));
	}

	/// <summary>A step given up for a later attempt keeps its place, so no waiting step takes it meanwhile.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Limits_AStepAbandonedWithADelay_KeepsItsPlace()
	{
		IWorkflowLimitStore limits = RequireLimitStore();
		await SetConcurrencyAsync(limits, "api", 1).ConfigureAwait(false);
		await ScheduleStepAsync(LimitStep("first", new WorkflowStepLimit("api"))).ConfigureAwait(false);
		await ScheduleStepAsync(LimitStep("second", new WorkflowStepLimit("api"))).ConfigureAwait(false);
		StepClaim claim = Assert.Single(await ClaimAllStepsAsync().ConfigureAwait(false));

		await Store.AbandonStepAsync(claim.MessageId, claim.LockToken, TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken).ConfigureAwait(false);

		Assert.Empty(await ClaimAllStepsAsync().ConfigureAwait(false));
		await Task.Delay(TimeSpan.FromMilliseconds(1500), TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.Equal(claim.MessageId, Assert.Single(await ClaimAllStepsAsync().ConfigureAwait(false)).MessageId);
	}

	/// <summary>A step whose lease expired keeps its place until another claim finishes it.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Limits_AStepWhoseLeaseExpired_KeepsItsPlace()
	{
		IWorkflowLimitStore limits = RequireLimitStore();
		await SetConcurrencyAsync(limits, "api", 1).ConfigureAwait(false);
		await ScheduleStepAsync(LimitStep("first", new WorkflowStepLimit("api"))).ConfigureAwait(false);
		await ScheduleStepAsync(LimitStep("second", new WorkflowStepLimit("api"))).ConfigureAwait(false);
		StepClaim claim = Assert.Single(await ClaimAllStepsAsync().ConfigureAwait(false));

		await Task.Delay(LeaseDuration + TimeSpan.FromMilliseconds(500), TestContext.Current.CancellationToken).ConfigureAwait(false);
		_ = await limits.AdmitWaitingStepsAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);

		Assert.Equal(claim.MessageId, Assert.Single(await ClaimAllStepsAsync().ConfigureAwait(false)).MessageId);
	}

	/// <summary>Replacing an instance discards its steps, and their places go to the steps that wait.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Limits_ReplacingAnInstance_FreesItsPlace()
	{
		IWorkflowLimitStore limits = RequireLimitStore();
		await SetConcurrencyAsync(limits, "api", 1).ConfigureAwait(false);
		Writer replaced = await ScheduleStepAsync(LimitStep("replaced", new WorkflowStepLimit("api"))).ConfigureAwait(false);
		await ScheduleStepAsync(LimitStep("waiting", new WorkflowStepLimit("api"))).ConfigureAwait(false);

		// Only a finished instance can be replaced, and a terminated one keeps its queued steps.
		await TerminateAsync(replaced).ConfigureAwait(false);
		await Store.CreateWorkflowAsync(
			BuildCreateRequest(replaced.InstanceId) with { DedupeStatuses = [WorkflowStatus.Terminated] },
			TestContext.Current.CancellationToken).ConfigureAwait(false);

		AssertSteps(await ClaimAllStepsAsync().ConfigureAwait(false), "waiting");
	}

	/// <summary>Purging an instance removes its steps, and their places go to the steps that wait.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Limits_PurgingAnInstance_FreesItsPlace()
	{
		IWorkflowLimitStore limits = RequireLimitStore();
		await SetConcurrencyAsync(limits, "api", 1).ConfigureAwait(false);
		Writer purged = await ScheduleStepAsync(LimitStep("purged", new WorkflowStepLimit("api"))).ConfigureAwait(false);
		await ScheduleStepAsync(LimitStep("waiting", new WorkflowStepLimit("api"))).ConfigureAwait(false);

		// A terminated instance keeps its queued steps, which hold their places until they run or the instance is purged.
		await TerminateAsync(purged).ConfigureAwait(false);
		WorkflowPurgeResult result = await Store.PurgeInstancesAsync(
			new WorkflowPurgeFilter { CreatedTimeFrom = DateTime.UnixEpoch, RuntimeStatus = [WorkflowStatus.Terminated], InstanceIds = [purged.InstanceId] },
			TestContext.Current.CancellationToken).ConfigureAwait(false);

		Assert.Equal(1, result.DeletedInstanceCount);
		AssertSteps(await ClaimAllStepsAsync().ConfigureAwait(false), "waiting");
	}

	/// <summary>Deleting a hub removes its limits and settings, and leaves no place taken behind.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Limits_DeletingTheHub_RemovesItsLimitsAndFreesEveryPlace()
	{
		IWorkflowLimitStore limits = RequireLimitStore();
		await SetConcurrencyAsync(limits, "api", 1).ConfigureAwait(false);
		await SetDefaultCapAsync(limits, 1).ConfigureAwait(false);
		await SetCapAsync(limits, "a", 1).ConfigureAwait(false);
		await ScheduleStepAsync(LimitStep("before", new WorkflowStepLimit("api"), fairnessKey: "a")).ConfigureAwait(false);

		await Store.DeleteAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);
		await Store.CreateIfNotExistsAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);

		Assert.Empty(await limits.ListLimitsAsync(TestContext.Current.CancellationToken).ConfigureAwait(false));
		Assert.Empty(await limits.GetLimitUsageAsync(cancellationToken: TestContext.Current.CancellationToken).ConfigureAwait(false));
		Assert.Equal(new WorkflowFairnessSettings(), await limits.GetFairnessSettingsAsync(TestContext.Current.CancellationToken).ConfigureAwait(false));
		Assert.Null(await limits.GetFairnessKeyAsync("a", TestContext.Current.CancellationToken).ConfigureAwait(false));

		await SetConcurrencyAsync(limits, "api", 1).ConfigureAwait(false);
		await ScheduleStepAsync(LimitStep("after", new WorkflowStepLimit("api"), fairnessKey: "a")).ConfigureAwait(false);
		AssertSteps(await ClaimAllStepsAsync().ConfigureAwait(false), "after");
	}

	/// <summary>A step that names an undefined limit waits, is reported, and runs once the limit is defined.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Limits_AnUndefinedLimit_KeepsItsStepsWaitingAndReportsTheName()
	{
		IWorkflowLimitStore limits = RequireLimitStore();
		IWorkflowStepQueueStore stepQueue = RequireStepQueueStore();
		Writer writer = await ScheduleStepAsync(LimitStep("first", new WorkflowStepLimit("missing"))).ConfigureAwait(false);

		Assert.Equal(0, await limits.AdmitWaitingStepsAsync(TestContext.Current.CancellationToken).ConfigureAwait(false));
		Assert.Empty(await ClaimAllStepsAsync().ConfigureAwait(false));
		WorkflowStepQueueEntry entry = Assert.Single(await ReadStepQueueAsync(stepQueue, writer.InstanceId).ConfigureAwait(false));
		Assert.True(entry.IsWaiting);
		Assert.False(entry.IsRunning);
		Assert.Equal("missing", entry.LimitName);
		WorkflowLimitUsage usage = Assert.Single(await limits.GetLimitUsageAsync(cancellationToken: TestContext.Current.CancellationToken).ConfigureAwait(false));
		Assert.Equal("missing", usage.Name);
		Assert.Null(usage.Key);
		Assert.False(usage.IsDefined);
		Assert.Equal(0, usage.Running);
		Assert.Equal(1, usage.Waiting);

		await SetConcurrencyAsync(limits, "missing", 1).ConfigureAwait(false);
		AssertSteps(await ClaimAllStepsAsync().ConfigureAwait(false), "first");
	}

	/// <summary>A raised, lowered or deleted limit applies to every step that no worker holds.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Limits_AChangedLimit_AppliesToTheStepsNoWorkerHolds()
	{
		IWorkflowLimitStore limits = RequireLimitStore();
		await SetConcurrencyAsync(limits, "api", 3).ConfigureAwait(false);
		for (int index = 1; index <= 5; index++)
		{
			await ScheduleStepAsync(LimitStep($"step-{index}", new WorkflowStepLimit("api"))).ConfigureAwait(false);
		}

		// Three are admitted and none is claimed, so lowering the limit judges them again.
		await SetConcurrencyAsync(limits, "api", 1).ConfigureAwait(false);
		StepClaim held = Assert.Single(await ClaimAllStepsAsync().ConfigureAwait(false));

		await SetConcurrencyAsync(limits, "api", 3).ConfigureAwait(false);
		Assert.Equal(2, (await ClaimAllStepsAsync().ConfigureAwait(false)).Count);

		// The held steps are left to finish, and nothing further is admitted while the limit is gone.
		Assert.True(await limits.DeleteLimitAsync("api", TestContext.Current.CancellationToken).ConfigureAwait(false));
		await CompleteAsync(held).ConfigureAwait(false);
		Assert.Empty(await ClaimAllStepsAsync().ConfigureAwait(false));
	}

	/// <summary>A changed running cap applies to every step that no worker holds.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Limits_AChangedCap_AppliesToTheStepsNoWorkerHolds()
	{
		IWorkflowLimitStore limits = RequireLimitStore();
		await SetDefaultCapAsync(limits, 3).ConfigureAwait(false);
		for (int index = 1; index <= 4; index++)
		{
			await ScheduleStepAsync(LimitStep($"step-{index}", fairnessKey: "a")).ConfigureAwait(false);
		}

		await SetCapAsync(limits, "a", 1).ConfigureAwait(false);
		_ = Assert.Single(await ClaimAllStepsAsync().ConfigureAwait(false));

		await SetCapAsync(limits, "a", 2).ConfigureAwait(false);
		_ = Assert.Single(await ClaimAllStepsAsync().ConfigureAwait(false));

		// Without a configuration of its own the key takes the default again, which leaves room for one more.
		Assert.True(await limits.DeleteFairnessKeyAsync("a", TestContext.Current.CancellationToken).ConfigureAwait(false));
		_ = Assert.Single(await ClaimAllStepsAsync().ConfigureAwait(false));
	}

	/// <summary>The default cap leaves the work without a key alone, which a cap stated for the empty key does not.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Limits_TheDefaultCap_DoesNotApplyToTheEmptyKey()
	{
		IWorkflowLimitStore limits = RequireLimitStore();
		await SetDefaultCapAsync(limits, 1).ConfigureAwait(false);
		for (int index = 1; index <= 3; index++)
		{
			await ScheduleStepAsync(LimitStep($"uncapped-{index}")).ConfigureAwait(false);
		}

		IReadOnlyList<StepClaim> claims = await ClaimAllStepsAsync().ConfigureAwait(false);
		Assert.Equal(3, claims.Count);
		foreach (StepClaim claim in claims)
		{
			await CompleteAsync(claim).ConfigureAwait(false);
		}

		await SetCapAsync(limits, string.Empty, 1).ConfigureAwait(false);
		await ScheduleStepAsync(LimitStep("capped-1")).ConfigureAwait(false);
		await ScheduleStepAsync(LimitStep("capped-2")).ConfigureAwait(false);
		AssertSteps(await ClaimAllStepsAsync().ConfigureAwait(false), "capped-1");
	}

	/// <summary>A rate makes no more steps claimable than its burst and interval allow, and every step in the end.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Limits_ARate_SpacesTheStartsAndRefillsBeyondItsHorizon()
	{
		const int STEPS = 14;
		const int BURST = 2;
		TimeSpan interval = TimeSpan.FromMilliseconds(500);
		IWorkflowLimitStore limits = RequireLimitStore();
		await SetRateAsync(limits, "api", interval, BURST).ConfigureAwait(false);
		List<Writer> writers = await OpenWritersAsync(1).ConfigureAwait(false);

		// Started before the steps are queued, so the bound below is never tighter than the store's own.
		Stopwatch elapsed = Stopwatch.StartNew();
		await ScheduleAsync(writers[0], [.. Enumerable.Range(1, STEPS).Select(index => LimitStep($"step-{index}", new WorkflowStepLimit("api")))]).ConfigureAwait(false);

		// The later starts lie further ahead than a store reserves, so claiming has to reserve them.
		int claimed = 0;
		while (claimed < STEPS && elapsed.Elapsed < TimeSpan.FromSeconds(30))
		{
			StepClaim? claim = await TryClaimAsync().ConfigureAwait(false);
			if (claim is null)
			{
				continue;
			}

			claimed++;
			double allowed = BURST + ((elapsed.Elapsed + TimeSpan.FromMilliseconds(100)) / interval);
			Assert.True(claimed <= allowed, $"{claimed} steps started after {elapsed.Elapsed}, where the rate allows {allowed:F1}.");
			await CompleteAsync(claim).ConfigureAwait(false);
		}

		Assert.Equal(STEPS, claimed);
	}

	/// <summary>A backlog that waits for a rate starts oldest first, although new steps keep arriving.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Limits_ABacklogUnderARate_StartsOldestFirstWhileStepsKeepArriving()
	{
		const int BACKLOG = 16;
		IWorkflowLimitStore limits = RequireLimitStore();
		await SetRateAsync(limits, "api", TimeSpan.FromMilliseconds(400), burst: 1).ConfigureAwait(false);
		List<string> queued = [];
		for (int index = 1; index <= BACKLOG; index++)
		{
			queued.Add(StepPayload($"backlog-{index}"));
			await ScheduleStepAsync(LimitStep($"backlog-{index}", new WorkflowStepLimit("api"))).ConfigureAwait(false);
		}

		List<string> started = [];
		Stopwatch elapsed = Stopwatch.StartNew();
		while (started.Count < BACKLOG && elapsed.Elapsed < TimeSpan.FromSeconds(30))
		{
			await ScheduleStepAsync(LimitStep($"late-{started.Count}-{elapsed.ElapsedTicks}", new WorkflowStepLimit("api"))).ConfigureAwait(false);
			if (await TryClaimAsync().ConfigureAwait(false) is StepClaim claim)
			{
				started.Add(claim.Payload);
				await CompleteAsync(claim).ConfigureAwait(false);
			}
		}

		Assert.Equal(queued, started);
	}

	/// <summary>With every level backlogged, any ten claims of one claimer take eight High, one Normal and one Low.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Priority_WithEveryLevelBacklogged_AnyTenClaimsServeEachOfThem()
	{
		_ = RequireLimitStore();
		List<Writer> writers = await OpenWritersAsync(1).ConfigureAwait(false);
		await ScheduleAsync(writers[0],
		[
			.. Enumerable.Range(1, 6).Select(index => LimitStep($"low-{index}", priority: WorkflowStepPriority.Low)),
			.. Enumerable.Range(1, 6).Select(index => LimitStep($"normal-{index}")),
			.. Enumerable.Range(1, 24).Select(index => LimitStep($"high-{index}", priority: WorkflowStepPriority.High)),
		]).ConfigureAwait(false);

		List<string> levels = [];
		for (int index = 0; index < 20; index++)
		{
			StepClaim? claim = await TryClaimAsync().ConfigureAwait(false);
			Assert.NotNull(claim);
			levels.Add(_levels.Single(level => claim.Payload.Contains($"\"{level}-", StringComparison.Ordinal)));
			await CompleteAsync(claim).ConfigureAwait(false);
		}

		for (int start = 0; start + 10 <= levels.Count; start++)
		{
			List<string> window = levels.GetRange(start, 10);
			Assert.Equal(8, window.Count(level => level == "high"));
			Assert.Equal(1, window.Count(level => level == "normal"));
			Assert.Equal(1, window.Count(level => level == "low"));
		}
	}

	/// <summary>A freed place goes to the higher level first, whichever of the waiting steps is older.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Priority_AFreedPlace_GoesToTheHigherLevelFirst()
	{
		IWorkflowLimitStore limits = RequireLimitStore();
		await SetConcurrencyAsync(limits, "api", 1).ConfigureAwait(false);
		WorkflowStepLimit limit = new("api");
		await ScheduleStepAsync(LimitStep("running", limit)).ConfigureAwait(false);
		await ScheduleStepAsync(LimitStep("low", limit, WorkflowStepPriority.Low)).ConfigureAwait(false);
		await ScheduleStepAsync(LimitStep("normal", limit)).ConfigureAwait(false);
		await ScheduleStepAsync(LimitStep("high", limit, WorkflowStepPriority.High)).ConfigureAwait(false);

		foreach (string expected in (string[])["running", "high", "normal", "low"])
		{
			StepClaim claim = Assert.Single(await ClaimAllStepsAsync().ConfigureAwait(false));
			Assert.Equal(StepPayload(expected), claim.Payload);
			await CompleteAsync(claim).ConfigureAwait(false);
		}
	}

	/// <summary>A step sent without the limit fields, as an older worker sends it, is unlimited, Normal and keyless.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Limits_AMessageWithoutTheLimitFields_RunsUnlimitedAndWithoutAKey()
	{
		IWorkflowLimitStore limits = RequireLimitStore();
		IWorkflowStepQueueStore stepQueue = RequireStepQueueStore();
		await SetConcurrencyAsync(limits, "api", 0).ConfigureAwait(false);
		await SetDefaultCapAsync(limits, 1).ConfigureAwait(false);
		List<Writer> writers = await OpenWritersAsync(1).ConfigureAwait(false);

		await ScheduleAsync(writers[0], Plain("first"), Plain("second")).ConfigureAwait(false);

		Assert.All(await ReadStepQueueAsync(stepQueue, writers[0].InstanceId).ConfigureAwait(false), entry =>
		{
			Assert.False(entry.IsWaiting);
			Assert.Null(entry.LimitName);
			Assert.Null(entry.FairnessKey);
		});
		Assert.Equal(2, (await ClaimAllStepsAsync().ConfigureAwait(false)).Count);

		WorkflowOutboundMessage Plain(string name) => new() { TargetInstanceId = writers[0].InstanceId, Payload = StepPayload(name) };
	}

	/// <summary>The limits, caps and places of one hub do not touch another hub's, under the same names and keys.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Limits_OfTwoHubs_AreApart()
	{
		IWorkflowLimitStore limits = RequireLimitStore();
		CancellationToken ct = TestContext.Current.CancellationToken;
		await SetConcurrencyAsync(limits, "api", 1).ConfigureAwait(false);
		await SetCapAsync(limits, "a", 1).ConfigureAwait(false);
		await ScheduleStepAsync(LimitStep("first", new WorkflowStepLimit("api"), fairnessKey: "a")).ConfigureAwait(false);

		IWorkflowStore otherStore = await factory.CreateStoreAsync($"conformance-{Guid.NewGuid():N}", ct).ConfigureAwait(false);
		try
		{
			await otherStore.CreateIfNotExistsAsync(ct).ConfigureAwait(false);
			await otherStore.StartAsync(ct).ConfigureAwait(false);
			IWorkflowLimitStore others = (IWorkflowLimitStore)otherStore;

			Assert.Empty(await others.ListLimitsAsync(ct).ConfigureAwait(false));
			Assert.Empty(await others.GetLimitUsageAsync(cancellationToken: ct).ConfigureAwait(false));
			Assert.Null(await others.GetFairnessKeyAsync("a", ct).ConfigureAwait(false));
			Assert.Null(await otherStore.TryClaimStepAsync(TimeSpan.FromMilliseconds(200), ct).ConfigureAwait(false));

			await SetConcurrencyAsync(others, "api", 0).ConfigureAwait(false);
			AssertSteps(await ClaimAllStepsAsync().ConfigureAwait(false), "first");
		}
		finally
		{
			await otherStore.StopAsync(isForced: true, CancellationToken.None).ConfigureAwait(false);
			await otherStore.DeleteAsync(CancellationToken.None).ConfigureAwait(false);
			if (otherStore is IAsyncDisposable disposable)
			{
				await disposable.DisposeAsync().ConfigureAwait(false);
			}
		}
	}

	/// <summary>The fairness key of a create request stays on the instance, through a checkpoint whose state states none.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Limits_AFairnessKeyOfACreateRequest_IsReturnedOnTheSnapshot()
	{
		_ = RequireLimitStore();
		string instanceId = NewInstanceId();
		CreateWorkflowRequest request = BuildCreateRequest(instanceId) with { FairnessKey = "tenant-a" };
		await Store.CreateWorkflowAsync(request, TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.Equal("tenant-a", await ReadFairnessKeyAsync(instanceId).ConfigureAwait(false));

		WorkflowClaim claim = (await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false))!;
		Writer writer = new(instanceId, request.ExecutionId, request.ExecutionCreatedAt, claim);
		await ScheduleAsync(writer).ConfigureAwait(false);
		Assert.Equal("tenant-a", await ReadFairnessKeyAsync(instanceId).ConfigureAwait(false));

		// A replacement takes the key of its own request. Only a finished instance can be replaced.
		await TerminateAsync(writer).ConfigureAwait(false);
		await Store.CreateWorkflowAsync(
			BuildCreateRequest(instanceId) with { DedupeStatuses = [WorkflowStatus.Terminated] },
			TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.Null(await ReadFairnessKeyAsync(instanceId).ConfigureAwait(false));
	}

	/// <summary>The fairness key of a bootstrap stays on the instance it creates.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Limits_AFairnessKeyOfABootstrap_IsReturnedOnTheSnapshot()
	{
		_ = RequireLimitStore();
		string instanceId = NewInstanceId();

		await Store.SendMessagesAsync(
			[
				new WorkflowOutboundMessage
				{
					TargetInstanceId = instanceId,
					Payload = """{"eventType":"ExecutionStarted"}""",
					TargetInstanceBootstrap = new WorkflowInstanceBootstrap
					{
						ExecutionId = Guid.NewGuid().ToString("N"),
						ExecutionCreatedAt = DateTime.UtcNow,
						Name = "ConformanceTestWorkflow",
						Version = "1.0",
						FairnessKey = "tenant-b",
					},
				},
			],
			TestContext.Current.CancellationToken).ConfigureAwait(false);

		Assert.Equal("tenant-b", await ReadFairnessKeyAsync(instanceId).ConfigureAwait(false));
	}

	/// <summary>A schedule keeps its fairness key, and an update replaces or removes it.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Limits_AScheduleKeepsItsFairnessKey()
	{
		_ = RequireLimitStore();
		IWorkflowScheduleStore schedules = RequireScheduleStore();
		WorkflowScheduleDefinition definition = BuildSchedule("tenant-nightly") with { FairnessKey = "tenant-a" };

		WorkflowSchedule created = await CreateScheduleAsync(schedules, definition, nextDueAt: null).ConfigureAwait(false);
		Assert.Equal("tenant-a", created.Definition.FairnessKey);
		Assert.Equal("tenant-a", (await ReadScheduleAsync(schedules, definition.Id).ConfigureAwait(false)).Definition.FairnessKey);

		long revision = created.Revision;
		foreach (string? key in (string?[])["tenant-b", null])
		{
			WorkflowSchedule? updated = await schedules.UpdateScheduleAsync(
				definition with { FairnessKey = key }, revision, nextDueAt: null, "conformance", TestContext.Current.CancellationToken).ConfigureAwait(false);
			Assert.NotNull(updated);
			revision = updated.Revision;
			Assert.Equal(key, (await ReadScheduleAsync(schedules, definition.Id).ConfigureAwait(false)).Definition.FairnessKey);
		}
	}
}
