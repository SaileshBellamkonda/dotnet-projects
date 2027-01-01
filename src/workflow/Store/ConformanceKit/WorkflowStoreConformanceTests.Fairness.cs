// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Limits;

namespace GoldBull.Workflow.Store.Conformance;

/// <summary>
/// The cases of weighted order between fairness keys. One claimer takes and completes one step at a time, so the order
/// of the claims is the order of the store.
/// </summary>
/// <remarks>
/// The expectations are what <see cref="IWorkflowLimitStore"/> and the fairness records state: keys with a backlog get
/// step starts in proportion to their weights, a key that had no backlog starts level with the others, priority comes
/// before weighted order, and without weighted order steps start in arrival order. A share is allowed to be one step off,
/// because keys may stand level and a store may break that tie either way. The first letter of a step name is its key.
/// </remarks>
public abstract partial class WorkflowStoreConformanceTests
{
	/// <summary>Gets a value indicating whether the store takes queued steps in weighted order between fairness keys.</summary>
	/// <value>
	/// Defaults to <see langword="true"/>. A store that only admits under limits and caps returns <see langword="false"/>,
	/// which skips the cases that switch weighted order on.
	/// </value>
	protected virtual bool SupportsWeightedFairness => true;

	/// <summary>Keys of equal weight with a backlog take turns, although one of them queued all of its steps first.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Fairness_EqualWeights_ShareTheStartsEvenly()
	{
		IWorkflowLimitStore limits = RequireWeightedStore();
		await SwitchFairnessAsync(limits, enabled: true).ConfigureAwait(false);
		await ScheduleBacklogAsync("a", 24).ConfigureAwait(false);
		await ScheduleBacklogAsync("b", 24).ConfigureAwait(false);

		string served = await ServeAsync(24).ConfigureAwait(false);

		AssertShare(served, window: 8, key: 'a', expected: 4);
	}

	/// <summary>A key of weight three starts three steps for each step of a key of weight one.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Fairness_AWeightOfThree_TakesThreeStartsOfFour()
	{
		IWorkflowLimitStore limits = RequireWeightedStore();
		await SwitchFairnessAsync(limits, enabled: true).ConfigureAwait(false);
		await SetWeightAsync(limits, "a", 3).ConfigureAwait(false);
		await ScheduleBacklogAsync("a", 24).ConfigureAwait(false);
		await ScheduleBacklogAsync("b", 12).ConfigureAwait(false);

		string served = await ServeAsync(24).ConfigureAwait(false);

		AssertShare(served, window: 8, key: 'a', expected: 6);
	}

	/// <summary>A key that queues for the first time is served within one round, and gets its share and no more.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Fairness_ANewKey_StartsLevelWithTheBacklog()
	{
		IWorkflowLimitStore limits = RequireWeightedStore();
		await SwitchFairnessAsync(limits, enabled: true).ConfigureAwait(false);
		await ScheduleBacklogAsync("a", 24).ConfigureAwait(false);
		Assert.Equal(new string('a', 10), await ServeAsync(10).ConfigureAwait(false));

		await ScheduleBacklogAsync("b", 10).ConfigureAwait(false);
		string served = await ServeAsync(10).ConfigureAwait(false);

		// The new key may stand one step behind the oldest waiting one, so it comes third at the latest.
		Assert.Contains('b', served[..3]);
		AssertShare(served, window: 10, key: 'a', expected: 5);
	}

	/// <summary>A key that was idle saved no credit, and the key that ran alone meanwhile owes nothing.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Fairness_AReturningKey_SavedNoCredit()
	{
		IWorkflowLimitStore limits = RequireWeightedStore();
		await SwitchFairnessAsync(limits, enabled: true).ConfigureAwait(false);
		await ScheduleBacklogAsync("a", 30).ConfigureAwait(false);
		await ScheduleBacklogAsync("b", 2).ConfigureAwait(false);
		string alone = await ServeAsync(16).ConfigureAwait(false);
		Assert.Equal(2, alone.Count(key => key == 'b'));

		await ScheduleBacklogAsync("b", 10).ConfigureAwait(false);
		string served = await ServeAsync(10).ConfigureAwait(false);

		AssertShare(served, window: 10, key: 'a', expected: 5);
	}

	/// <summary>A freed place goes to the higher level, although weighted order alone would give it to another key.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Fairness_Priority_ComesBeforeWeightedOrder()
	{
		IWorkflowLimitStore limits = RequireWeightedStore();
		await SetConcurrencyAsync(limits, "api", 1).ConfigureAwait(false);
		await SwitchFairnessAsync(limits, enabled: true).ConfigureAwait(false);
		await SetWeightAsync(limits, "a", 10).ConfigureAwait(false);
		WorkflowStepLimit limit = new("api");
		await ScheduleBacklogAsync("a", 4, limit).ConfigureAwait(false);
		await ScheduleBacklogAsync("b", 2, limit, WorkflowStepPriority.High).ConfigureAwait(false);

		Assert.Equal("abbaaa", await ServeAsync(6).ConfigureAwait(false));
	}

	/// <summary>A limit that several keys wait for admits their steps in weighted order.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Fairness_ASharedLimit_AdmitsInWeightedOrder()
	{
		IWorkflowLimitStore limits = RequireWeightedStore();
		await SetConcurrencyAsync(limits, "api", 1).ConfigureAwait(false);
		await SwitchFairnessAsync(limits, enabled: true).ConfigureAwait(false);
		await SetWeightAsync(limits, "a", 2).ConfigureAwait(false);
		WorkflowStepLimit limit = new("api");
		await ScheduleBacklogAsync("a", 16, limit).ConfigureAwait(false);
		await ScheduleBacklogAsync("b", 8, limit).ConfigureAwait(false);

		string served = await ServeAsync(15).ConfigureAwait(false);

		AssertShare(served, window: 9, key: 'a', expected: 6);
	}

	/// <summary>A changed weight applies to the steps that are already queued.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Fairness_AChangedWeight_AppliesToTheQueuedSteps()
	{
		IWorkflowLimitStore limits = RequireWeightedStore();
		await SwitchFairnessAsync(limits, enabled: true).ConfigureAwait(false);
		await ScheduleBacklogAsync("a", 24).ConfigureAwait(false);
		await ScheduleBacklogAsync("b", 24).ConfigureAwait(false);
		_ = await ServeAsync(6).ConfigureAwait(false);

		await SetWeightAsync(limits, "b", 3).ConfigureAwait(false);
		string served = await ServeAsync(16).ConfigureAwait(false);

		AssertShare(served, window: 16, key: 'b', expected: 12);
	}

	/// <summary>
	/// Switching weighted order on covers the steps already queued, and switching it off returns what is left to arrival
	/// order.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Fairness_SwitchedOnAndOff_AppliesToTheQueuedSteps()
	{
		IWorkflowLimitStore limits = RequireWeightedStore();
		await ScheduleBacklogAsync("a", 12).ConfigureAwait(false);
		await ScheduleBacklogAsync("b", 12).ConfigureAwait(false);

		await SwitchFairnessAsync(limits, enabled: true).ConfigureAwait(false);
		_ = await limits.AdmitWaitingStepsAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);
		string weighted = await ServeAsync(12).ConfigureAwait(false);
		AssertShare(weighted, window: 8, key: 'a', expected: 4);

		await SwitchFairnessAsync(limits, enabled: false).ConfigureAwait(false);
		string rest = await ServeAsync(12).ConfigureAwait(false);

		// Every step of a was queued before any step of b.
		Assert.Equal(string.Concat(rest.Order()), rest);
		Assert.Empty(await ClaimAllStepsAsync().ConfigureAwait(false));
	}

	/// <summary>A purged backlog leaves its key neither a debt nor a credit.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Fairness_PurgingABacklog_LeavesNoDebt()
	{
		IWorkflowLimitStore limits = RequireWeightedStore();
		await SwitchFairnessAsync(limits, enabled: true).ConfigureAwait(false);
		Writer purged = await ScheduleBacklogAsync("a", 30).ConfigureAwait(false);
		await ScheduleBacklogAsync("b", 10).ConfigureAwait(false);

		await TerminateAsync(purged).ConfigureAwait(false);
		WorkflowPurgeResult result = await Store.PurgeInstancesAsync(
			new WorkflowPurgeFilter { CreatedTimeFrom = DateTime.UnixEpoch, RuntimeStatus = [WorkflowStatus.Terminated], InstanceIds = [purged.InstanceId] },
			TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.Equal(1, result.DeletedInstanceCount);
		await ScheduleBacklogAsync("a", 10).ConfigureAwait(false);

		string served = await ServeAsync(20).ConfigureAwait(false);

		AssertShare(served[..10], window: 10, key: 'a', expected: 5);
		Assert.Empty(await ClaimAllStepsAsync().ConfigureAwait(false));
	}

	/// <summary>While weighted order is off, weights change nothing and steps start in the order they arrived.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Fairness_SwitchedOff_KeepsArrivalOrder()
	{
		IWorkflowLimitStore limits = RequireLimitStore();
		await SetWeightAsync(limits, "b", 10).ConfigureAwait(false);
		const string ARRIVALS = "aaabababbb";
		foreach (char key in ARRIVALS)
		{
			await ScheduleBacklogAsync($"{key}", 1).ConfigureAwait(false);
		}

		Assert.Equal(ARRIVALS, await ServeAsync(ARRIVALS.Length).ConfigureAwait(false));
	}

	/// <summary>
	/// A key that its running cap held back takes turns with the others once the cap has room again, whatever the size of
	/// the cap. The starts it missed are gone, not owed.
	/// </summary>
	[Theory]
	[InlineData(1)]
	[InlineData(3)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Fairness_AFreedKey_DoesNotStarveTheOthers(int cap)
	{
		IWorkflowLimitStore limits = RequireWeightedStore();
		await SwitchFairnessAsync(limits, enabled: true).ConfigureAwait(false);
		await SetCapAsync(limits, "a", cap).ConfigureAwait(false);
		await ScheduleBacklogAsync("a", 24).ConfigureAwait(false);
		List<StepClaim> held = await HoldAsync(cap).ConfigureAwait(false);
		await ScheduleBacklogAsync("b", 48).ConfigureAwait(false);
		Assert.Equal(new string('b', 24), await ServeAsync(24).ConfigureAwait(false));

		foreach (StepClaim claim in held)
		{
			await CompleteAsync(claim).ConfigureAwait(false);
		}

		string served = await ServeAsync(16).ConfigureAwait(false);

		AssertShare(served, window: 8, key: 'a', expected: 4);
	}

	/// <summary>A key whose cap is lifted releases its whole backlog at once, and still takes turns with the others.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Fairness_ALiftedCap_DoesNotStarveTheOthers()
	{
		IWorkflowLimitStore limits = RequireWeightedStore();
		await SwitchFairnessAsync(limits, enabled: true).ConfigureAwait(false);
		await SetCapAsync(limits, "a", 1).ConfigureAwait(false);
		await ScheduleBacklogAsync("a", 24).ConfigureAwait(false);
		_ = await HoldAsync(1).ConfigureAwait(false);
		await ScheduleBacklogAsync("b", 48).ConfigureAwait(false);
		Assert.Equal(new string('b', 24), await ServeAsync(24).ConfigureAwait(false));

		// The same weight and no cap.
		await SetWeightAsync(limits, "a", 1).ConfigureAwait(false);
		string served = await ServeAsync(16).ConfigureAwait(false);

		AssertShare(served, window: 8, key: 'a', expected: 4);
	}

	/// <summary>
	/// A key that its running cap held back takes its share of a shared limit once the cap has room again, although each
	/// admission of a heavier key moves the limit on by less than one turn of the lighter one.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Fairness_AFreedKey_BehindASharedLimit_TakesItsShare()
	{
		IWorkflowLimitStore limits = RequireWeightedStore();
		WorkflowStepLimit limit = new("api");
		await SetConcurrencyAsync(limits, "api", 1).ConfigureAwait(false);
		await SwitchFairnessAsync(limits, enabled: true).ConfigureAwait(false);
		await SetCapAsync(limits, "a", 1).ConfigureAwait(false);
		await SetWeightAsync(limits, "b", 3).ConfigureAwait(false);
		// A step of a without a limit holds the cap of a, so that only b uses the limit.
		await ScheduleBacklogAsync("a", 1).ConfigureAwait(false);
		List<StepClaim> held = await HoldAsync(1).ConfigureAwait(false);
		await ScheduleBacklogAsync("a", 12, limit).ConfigureAwait(false);
		await ScheduleBacklogAsync("b", 60, limit).ConfigureAwait(false);
		Assert.Equal(new string('b', 20), await ServeAsync(20).ConfigureAwait(false));

		await CompleteAsync(held[0]).ConfigureAwait(false);
		string served = await ServeAsync(24).ConfigureAwait(false);

		// Weights 1 and 3: a takes one start of four.
		AssertShare(served, window: 8, key: 'a', expected: 2);
	}

	/// <summary>A freed key takes its turn also when one call admits several steps of a shared limit.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Fairness_AFreedKey_WhenSeveralSlotsOpenAtOnce_TakesOneOfThem()
	{
		IWorkflowLimitStore limits = RequireWeightedStore();
		WorkflowStepLimit limit = new("api");
		await SetConcurrencyAsync(limits, "api", 4).ConfigureAwait(false);
		await SwitchFairnessAsync(limits, enabled: true).ConfigureAwait(false);
		await SetCapAsync(limits, "a", 1).ConfigureAwait(false);
		await SetWeightAsync(limits, "b", 3).ConfigureAwait(false);
		await ScheduleBacklogAsync("a", 1).ConfigureAwait(false);
		List<StepClaim> held = await HoldAsync(1).ConfigureAwait(false);
		await ScheduleBacklogAsync("a", 8, limit).ConfigureAwait(false);
		Writer first = await ScheduleBacklogAsync("b", 24, limit).ConfigureAwait(false);
		await ScheduleBacklogAsync("b", 24, limit).ConfigureAwait(false);
		Assert.Equal(new string('b', 20), await ServeAsync(20).ConfigureAwait(false));
		// The four slots go to the last steps of the first backlog of b.
		_ = await HoldAsync(4).ConfigureAwait(false);
		await CompleteAsync(held[0]).ConfigureAwait(false);

		// Purging their instance removes the four running steps, which opens all four slots in one call.
		await TerminateAsync(first).ConfigureAwait(false);
		WorkflowPurgeResult result = await Store.PurgeInstancesAsync(
			new WorkflowPurgeFilter { CreatedTimeFrom = DateTime.UnixEpoch, RuntimeStatus = [WorkflowStatus.Terminated], InstanceIds = [first.InstanceId] },
			TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.Equal(1, result.DeletedInstanceCount);
		string served = await ServeAsync(4).ConfigureAwait(false);

		Assert.Contains('a', served);
	}

	/// <summary>
	/// A backlog that a cap holds back does not place a key that arrives ahead of a key that has been running beside it.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Fairness_ANewKey_BesideACappedBacklog_StartsLevel()
	{
		IWorkflowLimitStore limits = RequireWeightedStore();
		await SwitchFairnessAsync(limits, enabled: true).ConfigureAwait(false);
		await SetCapAsync(limits, "a", 1).ConfigureAwait(false);
		await ScheduleBacklogAsync("a", 12).ConfigureAwait(false);
		_ = await HoldAsync(1).ConfigureAwait(false);
		await ScheduleBacklogAsync("b", 21).ConfigureAwait(false);
		Assert.Equal(new string('b', 20), await ServeAsync(20).ConfigureAwait(false));
		// The step b is running, so that nothing is ready when c arrives.
		_ = await HoldAsync(1).ConfigureAwait(false);

		await ScheduleBacklogAsync("c", 10).ConfigureAwait(false);
		await ScheduleBacklogAsync("b", 10).ConfigureAwait(false);
		string served = await ServeAsync(10).ConfigureAwait(false);

		AssertShare(served, window: 10, key: 'c', expected: 5);
	}

	/// <summary>A key that arrives at a shared limit starts level with the key that has been using it.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Fairness_ANewKey_BehindASharedLimit_StartsLevel()
	{
		IWorkflowLimitStore limits = RequireWeightedStore();
		WorkflowStepLimit limit = new("api");
		await SetConcurrencyAsync(limits, "api", 2).ConfigureAwait(false);
		await SwitchFairnessAsync(limits, enabled: true).ConfigureAwait(false);
		await SetCapAsync(limits, "a", 1).ConfigureAwait(false);
		await ScheduleBacklogAsync("a", 12, limit).ConfigureAwait(false);
		_ = await HoldAsync(1).ConfigureAwait(false);
		await ScheduleBacklogAsync("b", 30, limit).ConfigureAwait(false);
		Assert.Equal(new string('b', 20), await ServeAsync(20).ConfigureAwait(false));

		await ScheduleBacklogAsync("c", 10, limit).ConfigureAwait(false);
		string served = await ServeAsync(10).ConfigureAwait(false);

		AssertShare(served, window: 10, key: 'c', expected: 5);
	}

	/// <summary>
	/// A limit that was never used, and admits several steps at once, gives a key that arrives its share and no more when
	/// steps without a limit have been running.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Fairness_ANewKey_BehindAnUnusedLimit_StartsLevelAfterOtherTraffic()
	{
		IWorkflowLimitStore limits = RequireWeightedStore();
		await SwitchFairnessAsync(limits, enabled: true).ConfigureAwait(false);
		await ScheduleBacklogAsync("b", 40).ConfigureAwait(false);
		_ = await ServeAsync(20).ConfigureAwait(false);

		await SetConcurrencyAsync(limits, "api", 3).ConfigureAwait(false);
		await ScheduleBacklogAsync("c", 12, new WorkflowStepLimit("api")).ConfigureAwait(false);
		string served = await ServeAsync(12).ConfigureAwait(false);

		AssertShare(served, window: 8, key: 'c', expected: 4);
	}

	/// <summary>A key that arrives after weighted order was switched on does not wait behind the backlog of the others.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Fairness_ANewKey_AfterSwitchingOn_IsNotBehindTheBacklog()
	{
		IWorkflowLimitStore limits = RequireWeightedStore();
		await ScheduleBacklogAsync("a", 24).ConfigureAwait(false);
		await ScheduleBacklogAsync("b", 24).ConfigureAwait(false);
		await SwitchFairnessAsync(limits, enabled: true).ConfigureAwait(false);
		_ = await ServeAsync(6).ConfigureAwait(false);

		await ScheduleBacklogAsync("c", 10).ConfigureAwait(false);
		string served = await ServeAsync(9).ConfigureAwait(false);

		// c may stand one step behind the oldest waiting ones of both keys.
		Assert.Contains('c', served[..4]);
		AssertShare(served, window: 9, key: 'c', expected: 3);
	}

	/// <summary>
	/// A changed limit judges an admitted step again. It keeps its place in the limit, although it had moved up to where
	/// the steps without a limit stand.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Fairness_AChangedLimit_KeepsAnAdmittedStepInItsPlace()
	{
		IWorkflowLimitStore limits = RequireWeightedStore();
		WorkflowStepLimit limit = new("api");
		await SetConcurrencyAsync(limits, "api", 1).ConfigureAwait(false);
		await SwitchFairnessAsync(limits, enabled: true).ConfigureAwait(false);
		await ScheduleBacklogAsync("b", 20).ConfigureAwait(false);
		_ = await ServeAsync(20).ConfigureAwait(false);
		await ScheduleBacklogAsync("a", 1, limit).ConfigureAwait(false);
		await ScheduleBacklogAsync("b", 10, limit).ConfigureAwait(false);

		await SetConcurrencyAsync(limits, "api", 1).ConfigureAwait(false);
		string served = await ServeAsync(11).ConfigureAwait(false);

		Assert.Contains('a', served[..2]);
	}

	/// <summary>Steps that were running when weighted order was switched on do not count against their key.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Fairness_SwitchedOnBesideRunningSteps_DoesNotCountThemAgainstTheirKey()
	{
		IWorkflowLimitStore limits = RequireWeightedStore();
		await ScheduleBacklogAsync("a", 24).ConfigureAwait(false);
		_ = await HoldAsync(12).ConfigureAwait(false);
		await ScheduleBacklogAsync("b", 24).ConfigureAwait(false);

		await SwitchFairnessAsync(limits, enabled: true).ConfigureAwait(false);
		string served = await ServeAsync(8).ConfigureAwait(false);

		AssertShare(served, window: 8, key: 'a', expected: 4);
	}

	/// <summary>
	/// A place that a cap frees goes to the step of the key that waited, and not to every step of a limit the key has
	/// hardly used, whose tags lie far behind those of the steps without a limit.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Fairness_AFreedCap_TakesTheStepThatWaited_BeforeThoseOfAYoungLimit()
	{
		IWorkflowLimitStore limits = RequireWeightedStore();
		await SwitchFairnessAsync(limits, enabled: true).ConfigureAwait(false);
		await ScheduleBacklogAsync("b", 20).ConfigureAwait(false);
		_ = await ServeAsync(20).ConfigureAwait(false);
		await SetConcurrencyAsync(limits, "api", 10).ConfigureAwait(false);
		await SetCapAsync(limits, "a", 1).ConfigureAwait(false);
		await ScheduleBacklogAsync("a", 1).ConfigureAwait(false);
		List<StepClaim> held = await HoldAsync(1).ConfigureAwait(false);
		Writer waited = await ScheduleBacklogAsync("a", 1).ConfigureAwait(false);
		await ScheduleBacklogAsync("a", 3, new WorkflowStepLimit("api")).ConfigureAwait(false);

		await CompleteAsync(held[0]).ConfigureAwait(false);
		List<StepClaim> next = await HoldAsync(1).ConfigureAwait(false);

		Assert.Equal(waited.InstanceId, next[0].InstanceId);
	}

	/// <summary>Steps that are not due yet do not push the later steps of their key back.</summary>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Fairness_DelayedSteps_DoNotPushTheirKeyBack(bool underLimit)
	{
		IWorkflowLimitStore limits = RequireWeightedStore();
		await SwitchFairnessAsync(limits, enabled: true).ConfigureAwait(false);
		WorkflowStepLimit? limit = underLimit ? new("api") : null;
		List<StepClaim> held = [];
		if (underLimit)
		{
			// A running step holds the limit, so that the delayed ones are still waiting when the others arrive.
			await SetConcurrencyAsync(limits, "api", 1).ConfigureAwait(false);
			await ScheduleBacklogAsync("b", 1, limit).ConfigureAwait(false);
			held = await HoldAsync(1).ConfigureAwait(false);
		}

		await ScheduleBacklogAsync("a", 20, limit, delay: TimeSpan.FromHours(1)).ConfigureAwait(false);
		await ScheduleBacklogAsync("a", 8, limit).ConfigureAwait(false);
		await ScheduleBacklogAsync("b", 8, limit).ConfigureAwait(false);
		foreach (StepClaim claim in held)
		{
			await CompleteAsync(claim).ConfigureAwait(false);
		}

		string served = await ServeAsync(10).ConfigureAwait(false);

		AssertShare(served, window: 8, key: 'a', expected: 4);
	}

	/// <summary>
	/// Delayed steps take their place when they come due, as steps that arrive then do: their key takes turns with the
	/// others, neither waiting behind their whole backlog nor starting ahead of it.
	/// </summary>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Fairness_DelayedStepsThatCameDue_TakeTurns(bool underLimit)
	{
		TimeSpan delay = TimeSpan.FromSeconds(3);
		IWorkflowLimitStore limits = RequireWeightedStore();
		await SwitchFairnessAsync(limits, enabled: true).ConfigureAwait(false);
		WorkflowStepLimit? limit = underLimit ? new("api") : null;
		if (underLimit)
		{
			await SetConcurrencyAsync(limits, "api", 1).ConfigureAwait(false);
		}

		await ScheduleBacklogAsync("b", 24, limit).ConfigureAwait(false);
		await ScheduleBacklogAsync("a", 4, limit, delay: delay).ConfigureAwait(false);
		Assert.Equal("bbbb", await ServeAsync(4).ConfigureAwait(false));

		await Task.Delay(delay + TimeSpan.FromMilliseconds(500), TestContext.Current.CancellationToken).ConfigureAwait(false);
		string served = await ServeAsync(8).ConfigureAwait(false);

		AssertShare(served, window: 8, key: 'a', expected: 4);
	}

	private IWorkflowLimitStore RequireWeightedStore()
	{
		Assert.SkipUnless(SupportsWeightedFairness, "The store does not take steps in weighted order.");
		return RequireLimitStore();
	}

	private static async Task SwitchFairnessAsync(IWorkflowLimitStore limits, bool enabled)
		=> Assert.True(await limits.SetFairnessSettingsAsync(
			new WorkflowFairnessSettings { Enabled = enabled },
			cancellationToken: TestContext.Current.CancellationToken).ConfigureAwait(false));

	private static async Task SetWeightAsync(IWorkflowLimitStore limits, string key, int weight)
		=> Assert.True(await limits.SetFairnessKeyAsync(
			new WorkflowFairnessKey { Key = key, Weight = weight },
			cancellationToken: TestContext.Current.CancellationToken).ConfigureAwait(false));

	// One checkpoint of a new instance, so the steps of a backlog arrive together.
	private async Task<Writer> ScheduleBacklogAsync(
		string key,
		int count,
		WorkflowStepLimit? limit = null,
		WorkflowStepPriority priority = WorkflowStepPriority.Normal,
		TimeSpan delay = default)
	{
		Writer writer = (await OpenWritersAsync(1).ConfigureAwait(false))[0];
		DateTime? availableAt = delay == default ? null : DateTime.UtcNow + delay;
		await ScheduleAsync(writer, [.. Enumerable.Range(1, count).Select(index => LimitStep($"{key}-{index}", limit, priority, key) with { AvailableAt = availableAt })]).ConfigureAwait(false);
		return writer;
	}

	/// <summary>Claims steps and leaves them running.</summary>
	private async Task<List<StepClaim>> HoldAsync(int count)
	{
		List<StepClaim> claims = [];
		while (claims.Count < count)
		{
			StepClaim? claim = await TryClaimAsync().ConfigureAwait(false);
			Assert.NotNull(claim);
			claims.Add(claim);
		}

		return claims;
	}

	/// <summary>Claims and completes steps one at a time, and returns the key of each in the order they started.</summary>
	private async Task<string> ServeAsync(int count)
	{
		const string NAME = "\"name\":\"";
		char[] served = new char[count];
		for (int index = 0; index < count; index++)
		{
			StepClaim? claim = await TryClaimAsync().ConfigureAwait(false);
			Assert.NotNull(claim);
			served[index] = claim.Payload[claim.Payload.IndexOf(NAME, StringComparison.Ordinal) + NAME.Length];
			await CompleteAsync(claim).ConfigureAwait(false);
		}

		return new string(served);
	}

	// Every run of consecutive claims of the window's length, so a key cannot be served in bursts that even out later.
	private static void AssertShare(string served, int window, char key, int expected)
	{
		for (int start = 0; start + window <= served.Length; start++)
		{
			int actual = served.Substring(start, window).Count(entry => entry == key);
			Assert.True(
				Math.Abs(actual - expected) <= 1,
				$"Key {key} had {actual} of the {window} claims from claim {start + 1} on, where {expected} are due: {served}");
		}
	}
}
