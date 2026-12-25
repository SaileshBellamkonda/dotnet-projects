// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Schedules;

namespace GoldBull.Workflow.Store.Conformance;

/// <summary>
/// Exercises how <see cref="IWorkflowScheduleStore"/> runs schedules: the claim and its lease, the round that is applied
/// as a whole, and the starts of instances. Skipped for a store without the facet.
/// </summary>
/// <remarks>
/// The expectations are what the XML documentation of the facet and of its records states. An instance counts as the
/// schedule's own by the name of its workflow and its <see cref="WorkflowScheduleTags.SCHEDULE_ID"/> tag, so the cases
/// give both to the instances they create, as the engine does.
/// </remarks>
public abstract partial class WorkflowStoreConformanceTests
{
	private const string SCHEDULE = "nightly";

	// Long enough that no case outlives it, for the claims that are not about the end of a lease.
	private static readonly TimeSpan _scheduleLease = TimeSpan.FromMinutes(1);

	/// <summary>A schedule that is due later, or never, is not claimed.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TryClaimDueScheduleAsync_WithNothingDue_ClaimsNothing()
	{
		IWorkflowScheduleStore schedules = RequireScheduleStore();
		CancellationToken ct = TestContext.Current.CancellationToken;

		Assert.Null(await schedules.TryClaimDueScheduleAsync(_scheduleLease, ct).ConfigureAwait(false));
		_ = await CreateScheduleAsync(schedules, BuildSchedule("later"), ScheduleTime(TimeSpan.FromHours(1))).ConfigureAwait(false);
		_ = await CreateScheduleAsync(schedules, BuildSchedule("never"), nextDueAt: null).ConfigureAwait(false);

		Assert.Null(await schedules.TryClaimDueScheduleAsync(_scheduleLease, ct).ConfigureAwait(false));
	}

	/// <summary>A claim hands over the schedule as it stands, a token and the store's time.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TryClaimDueScheduleAsync_OfADueSchedule_HandsItOver()
	{
		IWorkflowScheduleStore schedules = RequireScheduleStore();
		DateTime due = ScheduleTime(TimeSpan.FromMinutes(-1));
		_ = await CreateScheduleAsync(schedules, BuildSchedule(SCHEDULE), due).ConfigureAwait(false);

		WorkflowScheduleClaim claim = await ClaimDueAsync(schedules).ConfigureAwait(false);

		Assert.Equal(SCHEDULE, claim.Schedule.Definition.Id);
		Assert.Equal(1, claim.Schedule.Revision);
		Assert.Equal(due, claim.Schedule.NextDueAt);
		Assert.NotEmpty(claim.LockToken);
		Assert.Equal(DateTimeKind.Utc, claim.Now.Kind);
		// The clock of the store, which need not be the clock of the machine that runs the test.
		Assert.Equal(DateTime.UtcNow, claim.Now, TimeSpan.FromMinutes(5));
		Assert.Empty(claim.RunningInstanceIds);
	}

	/// <summary>Schedulers that ask at the same time get different schedules, and no more of them than are due.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TryClaimDueScheduleAsync_AtTheSameTime_GivesEachDueScheduleToOneClaim()
	{
		IWorkflowScheduleStore schedules = RequireScheduleStore();
		CancellationToken ct = TestContext.Current.CancellationToken;
		_ = await CreateScheduleAsync(schedules, BuildSchedule("first"), ScheduleTime(TimeSpan.FromMinutes(-2))).ConfigureAwait(false);
		_ = await CreateScheduleAsync(schedules, BuildSchedule("second"), ScheduleTime(TimeSpan.FromMinutes(-1))).ConfigureAwait(false);

		WorkflowScheduleClaim?[] claims = await Task
			.WhenAll(Enumerable.Range(0, 6).Select(_ => Task.Run(() => schedules.TryClaimDueScheduleAsync(_scheduleLease, ct), ct)))
			.ConfigureAwait(false);

		// A store may answer "nothing" to a claim that meets another one, so the rest is asked for one at a time.
		List<string> claimed = [.. claims.OfType<WorkflowScheduleClaim>().Select(claim => claim.Schedule.Definition.Id)];
		while (await schedules.TryClaimDueScheduleAsync(_scheduleLease, ct).ConfigureAwait(false) is { } claim)
		{
			claimed.Add(claim.Schedule.Definition.Id);
			Assert.True(claimed.Count <= 2, "A schedule was claimed twice.");
		}

		Assert.Equal(["first", "second"], claimed.Order(StringComparer.Ordinal));
	}

	/// <summary>A schedule whose round was not completed is handed on after the lease, and the first token is then dead.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TryClaimDueScheduleAsync_AfterTheLease_HandsTheScheduleOn()
	{
		IWorkflowScheduleStore schedules = RequireScheduleStore();
		CancellationToken ct = TestContext.Current.CancellationToken;
		_ = await CreateScheduleAsync(schedules, BuildSchedule(SCHEDULE), ScheduleTime(TimeSpan.FromMinutes(-1))).ConfigureAwait(false);
		WorkflowScheduleClaim? abandoned = await schedules.TryClaimDueScheduleAsync(TimeSpan.FromSeconds(1), ct).ConfigureAwait(false);
		Assert.NotNull(abandoned);

		await Task.Delay(TimeSpan.FromSeconds(1.5), ct).ConfigureAwait(false);
		WorkflowScheduleClaim claim = await ClaimDueAsync(schedules).ConfigureAwait(false);

		Assert.NotEqual(abandoned.LockToken, claim.LockToken);
		Assert.Null(await schedules.CompleteScheduleRoundAsync(BuildRound(abandoned, null) with { SkippedIncrement = 1 }, ct).ConfigureAwait(false));
		Assert.NotNull(await schedules.CompleteScheduleRoundAsync(BuildRound(claim, null), ct).ConfigureAwait(false));
		Assert.Equal(0, (await ReadScheduleAsync(schedules, SCHEDULE).ConfigureAwait(false)).SkippedCount);
	}

	/// <summary>A round planned before an update or a delete starts nothing, terminates nothing and changes nothing.</summary>
	/// <param name="change">What happens to the schedule after the claim.</param>
	[Theory]
	[InlineData("update")]
	[InlineData("delete")]
	[InlineData("delete and create")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CompleteScheduleRoundAsync_AfterAnUpdateOrADelete_IsRefused(string change)
	{
		IWorkflowScheduleStore schedules = RequireScheduleStore();
		CancellationToken ct = TestContext.Current.CancellationToken;
		(string running, string executionId, DateTime executionCreatedAt) = await CreateInstanceAsync().ConfigureAwait(false);
		await CheckpointNextTurnAsync(running, executionId, executionCreatedAt).ConfigureAwait(false);
		_ = await CreateScheduleAsync(schedules, BuildSchedule(SCHEDULE), ScheduleTime(TimeSpan.FromMinutes(-1))).ConfigureAwait(false);
		WorkflowScheduleClaim claim = await ClaimDueAsync(schedules).ConfigureAwait(false);
		CreateWorkflowRequest start = BuildStart(0);

		if (change == "update")
		{
			_ = await schedules.UpdateScheduleAsync(BuildSchedule(SCHEDULE), 1, ScheduleTime(TimeSpan.FromHours(2)), "alice", ct).ConfigureAwait(false);
		}
		else
		{
			Assert.True(await schedules.DeleteScheduleAsync(SCHEDULE, null, ct).ConfigureAwait(false));
		}

		if (change == "delete and create")
		{
			_ = await CreateScheduleAsync(schedules, BuildSchedule(SCHEDULE), ScheduleTime(TimeSpan.FromMinutes(-1))).ConfigureAwait(false);
		}

		IReadOnlyDictionary<string, WorkflowScheduleStartStatus>? applied = await schedules.CompleteScheduleRoundAsync(
			BuildRound(claim, ScheduleTime(TimeSpan.FromHours(1))) with { Starts = [start], Terminations = [BuildTermination(running)] }, ct).ConfigureAwait(false);

		Assert.Null(applied);
		Assert.Null(await Store.GetWorkflowStateAsync(start.InstanceId, null, ct).ConfigureAwait(false));
		Assert.Null(await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(1), ct).ConfigureAwait(false));
		WorkflowSchedule? after = await schedules.GetScheduleAsync(SCHEDULE, ct).ConfigureAwait(false);
		Assert.Equal(change == "delete", after is null);
		Assert.Null(after?.LastDueAt);
		Assert.Empty(after?.RecentInstanceIds ?? []);
	}

	/// <summary>One completion creates the instances, queues the terminations and advances the schedule.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CompleteScheduleRoundAsync_StartsTerminatesAndAdvances()
	{
		IWorkflowScheduleStore schedules = RequireScheduleStore();
		CancellationToken ct = TestContext.Current.CancellationToken;
		CreateWorkflowRequest earlier = BuildStart(0);
		_ = await CreateScheduleAsync(schedules, BuildSchedule(SCHEDULE), ScheduleTime(TimeSpan.FromMinutes(-1))).ConfigureAwait(false);
		await ApplyRoundAsync(schedules, earlier).ConfigureAwait(false);
		await TakeTurnAsync(earlier, WorkflowStatus.Running).ConfigureAwait(false);
		WorkflowScheduleClaim claim = await ClaimDueAsync(schedules).ConfigureAwait(false);
		CreateWorkflowRequest later = BuildStart(1);
		WorkflowOutboundMessage termination = BuildTermination(earlier.InstanceId);
		DateTime nextDueAt = ScheduleTime(TimeSpan.FromHours(1));

		IReadOnlyDictionary<string, WorkflowScheduleStartStatus>? outcomes = await schedules.CompleteScheduleRoundAsync(
			BuildRound(claim, nextDueAt) with { Starts = [later], Terminations = [termination] }, ct).ConfigureAwait(false);

		Assert.Equal([KeyValuePair.Create(later.InstanceId, WorkflowScheduleStartStatus.Created)], outcomes);

		WorkflowSnapshot created = await ReadInstanceAsync(later.InstanceId).ConfigureAwait(false);
		Assert.Equal(WorkflowStatus.Pending, created.Status);
		Assert.Equal(later.Name, created.Name);
		Assert.Equal(later.ExecutionId, created.Instance.ExecutionId);
		Assert.Equal(SCHEDULE, created.Tags?[WorkflowScheduleTags.SCHEDULE_ID]);

		// Two instances now have something waiting: the new one its start, the earlier one its termination.
		Dictionary<string, string[]> waiting = [];
		for (int i = 0; i < 2; i++)
		{
			WorkflowClaim? work = await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, _workWait, ct).ConfigureAwait(false);
			Assert.NotNull(work);
			waiting.Add(work.InstanceId, [.. work.Messages.Select(message => message.Payload)]);
		}

		Assert.Equal([later.StartMessagePayload], waiting[later.InstanceId]);
		Assert.Equal([termination.Payload], waiting[earlier.InstanceId]);
		WorkflowSchedule after = await ReadScheduleAsync(schedules, SCHEDULE).ConfigureAwait(false);
		Assert.Equal(nextDueAt, after.NextDueAt);
		Assert.Equal([earlier.InstanceId, later.InstanceId], after.RecentInstanceIds);
		Assert.Null(after.LastError);
	}

	/// <summary>A round that creates no instance ends none: its terminations are queued only for a new start.</summary>
	/// <param name="holder">
	/// The schedule tag of the instance that holds the id of the round's start: the schedule's own, another one, or
	/// <see langword="null"/> for a round without a start.
	/// </param>
	[Theory]
	[InlineData(SCHEDULE)]
	[InlineData("another-schedule")]
	[InlineData(null)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CompleteScheduleRoundAsync_WithoutACreatedStart_QueuesNoTermination(string? holder)
	{
		IWorkflowScheduleStore schedules = RequireScheduleStore();
		CancellationToken ct = TestContext.Current.CancellationToken;
		CreateWorkflowRequest earlier = BuildStart(0);
		_ = await CreateScheduleAsync(schedules, BuildSchedule(SCHEDULE), ScheduleTime(TimeSpan.FromMinutes(-1))).ConfigureAwait(false);
		await ApplyRoundAsync(schedules, earlier).ConfigureAwait(false);
		await TakeTurnAsync(earlier, WorkflowStatus.Running).ConfigureAwait(false);
		if (holder is not null)
		{
			CreateWorkflowRequest existing = BuildStart(1) with { Tags = new Dictionary<string, string> { [WorkflowScheduleTags.SCHEDULE_ID] = holder } };
			await Store.CreateWorkflowAsync(existing, ct).ConfigureAwait(false);
			await TakeTurnAsync(existing, WorkflowStatus.Running).ConfigureAwait(false);
		}

		WorkflowScheduleClaim claim = await ClaimDueAsync(schedules).ConfigureAwait(false);
		CreateWorkflowRequest[] starts = holder is null ? [] : [BuildStart(1)];

		IReadOnlyDictionary<string, WorkflowScheduleStartStatus>? outcomes = await schedules.CompleteScheduleRoundAsync(
			BuildRound(claim, ScheduleTime(TimeSpan.FromHours(1))) with { Starts = starts, Terminations = [BuildTermination(earlier.InstanceId)] }, ct).ConfigureAwait(false);

		Assert.NotNull(outcomes);
		Assert.Equal(starts.Length, outcomes.Count);
		Assert.DoesNotContain(WorkflowScheduleStartStatus.Created, outcomes.Values);

		Assert.Null(await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(1), ct).ConfigureAwait(false));
	}

	/// <summary>The times and the error of a round replace what was stored, an empty one included; the counts add up.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CompleteScheduleRoundAsync_ReplacesTheStateAndAddsToTheCounts()
	{
		IWorkflowScheduleStore schedules = RequireScheduleStore();
		CancellationToken ct = TestContext.Current.CancellationToken;
		_ = await CreateScheduleAsync(schedules, BuildSchedule(SCHEDULE), ScheduleTime(TimeSpan.FromMinutes(-1))).ConfigureAwait(false);
		WorkflowScheduleClaim first = await ClaimDueAsync(schedules).ConfigureAwait(false);
		DateTime past = ScheduleTime(TimeSpan.FromMinutes(-1));
		Assert.NotNull(await schedules.CompleteScheduleRoundAsync(
			BuildRound(first, past) with { BufferedDueAt = past, MissedIncrement = 2, SkippedIncrement = 3, LastError = "The zone is missing." },
			ct).ConfigureAwait(false));
		WorkflowSchedule between = await ReadScheduleAsync(schedules, SCHEDULE).ConfigureAwait(false);

		WorkflowScheduleClaim second = await ClaimDueAsync(schedules).ConfigureAwait(false);
		Assert.NotNull(await schedules.CompleteScheduleRoundAsync(
			BuildRound(second, null) with { LastDueAt = null, MissedIncrement = 5, SkippedIncrement = 7 }, ct).ConfigureAwait(false));
		WorkflowSchedule after = await ReadScheduleAsync(schedules, SCHEDULE).ConfigureAwait(false);

		Assert.Equal("The zone is missing.", between.LastError);
		Assert.Equal(past, between.BufferedDueAt);
		Assert.Null(after.NextDueAt);
		Assert.Null(after.LastDueAt);
		Assert.Null(after.BufferedDueAt);
		Assert.Null(after.LastError);
		Assert.Equal(7, after.MissedCount);
		Assert.Equal(10, after.SkippedCount);
		Assert.Equal(1, after.Revision);
	}

	/// <summary>When a schedule is claimed again follows the time of its next action, not the next due time.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CompleteScheduleRoundAsync_SetsWhenTheScheduleCanBeClaimedAgain()
	{
		IWorkflowScheduleStore schedules = RequireScheduleStore();
		CancellationToken ct = TestContext.Current.CancellationToken;
		_ = await CreateScheduleAsync(schedules, BuildSchedule(SCHEDULE), ScheduleTime(TimeSpan.FromMinutes(-1))).ConfigureAwait(false);
		WorkflowScheduleClaim first = await ClaimDueAsync(schedules).ConfigureAwait(false);
		Assert.NotNull(await schedules.CompleteScheduleRoundAsync(
			BuildRound(first, ScheduleTime(TimeSpan.FromHours(1))) with { NextActionAt = ScheduleTime(TimeSpan.FromMinutes(-1)) },
			ct).ConfigureAwait(false));

		WorkflowScheduleClaim second = await ClaimDueAsync(schedules).ConfigureAwait(false);
		Assert.NotNull(await schedules.CompleteScheduleRoundAsync(
			BuildRound(second, ScheduleTime(TimeSpan.FromMinutes(-1))) with { NextActionAt = null }, ct).ConfigureAwait(false));

		Assert.Null(await schedules.TryClaimDueScheduleAsync(_scheduleLease, ct).ConfigureAwait(false));
	}

	/// <summary>A start outside a round creates the instances and leaves the schedule as it was.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task StartScheduledAsync_CreatesTheInstancesAndLeavesTheScheduleAlone()
	{
		IWorkflowScheduleStore schedules = RequireScheduleStore();
		WorkflowSchedule before = await CreateScheduleAsync(schedules, BuildSchedule(SCHEDULE), ScheduleTime(TimeSpan.FromHours(1))).ConfigureAwait(false);
		CreateWorkflowRequest first = BuildStart(0);
		CreateWorkflowRequest second = BuildStart(1);

		IReadOnlyDictionary<string, WorkflowScheduleStartStatus> started = await StartAsync(schedules, first, second).ConfigureAwait(false);

		Assert.Equal(2, started.Count);
		Assert.Equal(WorkflowScheduleStartStatus.Created, started[first.InstanceId]);
		Assert.Equal(WorkflowScheduleStartStatus.Created, started[second.InstanceId]);
		foreach (CreateWorkflowRequest request in (CreateWorkflowRequest[])[first, second])
		{
			Assert.Equal(WorkflowStatus.Pending, (await ReadInstanceAsync(request.InstanceId).ConfigureAwait(false)).Status);
		}

		WorkflowSchedule after = await ReadScheduleAsync(schedules, SCHEDULE).ConfigureAwait(false);
		Assert.Empty(after.RecentInstanceIds);
		Assert.Equal(before.Revision, after.Revision);
		Assert.Equal(before.NextDueAt, after.NextDueAt);
		Assert.Null(after.LastDueAt);
	}

	/// <summary>A manual start and a backfill start while the schedule is paused.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task StartScheduledAsync_OfAPausedSchedule_Starts()
	{
		IWorkflowScheduleStore schedules = RequireScheduleStore();
		CancellationToken ct = TestContext.Current.CancellationToken;
		_ = await CreateScheduleAsync(schedules, BuildSchedule(SCHEDULE), nextDueAt: null).ConfigureAwait(false);
		_ = await schedules.SetSchedulePausedAsync(SCHEDULE, true, null, null, "alice", ct).ConfigureAwait(false);
		CreateWorkflowRequest start = BuildStart(0);

		IReadOnlyDictionary<string, WorkflowScheduleStartStatus>? started = await schedules.StartScheduledAsync(SCHEDULE, 2, [start], ct).ConfigureAwait(false);

		Assert.Equal(WorkflowScheduleStartStatus.Created, started?[start.InstanceId]);
		Assert.Equal(WorkflowStatus.Pending, (await ReadInstanceAsync(start.InstanceId).ConfigureAwait(false)).Status);
	}

	/// <summary>A repeat of a start finds the schedule's own instance, running or finished, and leaves it.</summary>
	/// <param name="status">The status of the instance when the start is repeated.</param>
	[Theory]
	[InlineData(WorkflowStatus.Running)]
	[InlineData(WorkflowStatus.Completed)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ScheduledStart_OfAnInstanceOfTheSchedule_CountsAsStarted(WorkflowStatus status)
	{
		IWorkflowScheduleStore schedules = RequireScheduleStore();
		CreateWorkflowRequest start = BuildStart(0);
		_ = await CreateScheduleAsync(schedules, BuildSchedule(SCHEDULE), ScheduleTime(TimeSpan.FromMinutes(-1))).ConfigureAwait(false);
		_ = await StartAsync(schedules, start).ConfigureAwait(false);
		await TakeTurnAsync(start, status).ConfigureAwait(false);
		CreateWorkflowRequest repeat = BuildStart(0);

		WorkflowScheduleStartStatus again = (await StartAsync(schedules, repeat).ConfigureAwait(false))[repeat.InstanceId];
		await ApplyRoundAsync(schedules, BuildStart(0)).ConfigureAwait(false);

		Assert.Equal(WorkflowScheduleStartStatus.AlreadyStarted, again);
		WorkflowSnapshot instance = await ReadInstanceAsync(start.InstanceId).ConfigureAwait(false);
		Assert.Equal(start.ExecutionId, instance.Instance.ExecutionId);
		Assert.Equal(status, instance.Status);
		WorkflowSchedule after = await ReadScheduleAsync(schedules, SCHEDULE).ConfigureAwait(false);
		Assert.Equal([start.InstanceId], after.RecentInstanceIds);
		Assert.Null(after.LastError);
	}

	/// <summary>Several writers of one due time create one instance, and the others are told that it is started.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task StartScheduledAsync_AtTheSameTime_CreatesOneInstance()
	{
		IWorkflowScheduleStore schedules = RequireScheduleStore();
		CancellationToken ct = TestContext.Current.CancellationToken;
		_ = await CreateScheduleAsync(schedules, BuildSchedule(SCHEDULE), nextDueAt: null).ConfigureAwait(false);
		string instanceId = BuildStart(0).InstanceId;

		IReadOnlyDictionary<string, WorkflowScheduleStartStatus>[] answers = await Task
			.WhenAll(Enumerable.Range(0, 5).Select(_ => Task.Run(() => StartAsync(schedules, BuildStart(0)), ct)))
			.ConfigureAwait(false);

		Assert.Equal(1, answers.Count(answer => answer[instanceId] == WorkflowScheduleStartStatus.Created));
		Assert.Equal(4, answers.Count(answer => answer[instanceId] == WorkflowScheduleStartStatus.AlreadyStarted));
		Assert.Single(await Store.GetAllExecutionStatesAsync(instanceId, ct).ConfigureAwait(false));
	}

	/// <summary>Starts built from an earlier revision of the definition create nothing.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task StartScheduledAsync_AtAStaleRevision_IsRefusedAndStartsNothing()
	{
		IWorkflowScheduleStore schedules = RequireScheduleStore();
		CancellationToken ct = TestContext.Current.CancellationToken;
		_ = await CreateScheduleAsync(schedules, BuildSchedule(SCHEDULE), nextDueAt: null).ConfigureAwait(false);
		_ = await schedules.UpdateScheduleAsync(BuildSchedule(SCHEDULE, "Payroll/Run"), 1, null, "bob", ct).ConfigureAwait(false);
		CreateWorkflowRequest first = BuildStart(0);
		CreateWorkflowRequest second = BuildStart(1);

		_ = await Assert.ThrowsAsync<WorkflowScheduleRevisionConflictException>(
			() => schedules.StartScheduledAsync(SCHEDULE, 1, [first, second], ct)).ConfigureAwait(false);

		Assert.Empty(await Store.GetAllExecutionStatesAsync(first.InstanceId, ct).ConfigureAwait(false));
		Assert.Empty(await Store.GetAllExecutionStatesAsync(second.InstanceId, ct).ConfigureAwait(false));
		IReadOnlyDictionary<string, WorkflowScheduleStartStatus>? started = await schedules.StartScheduledAsync(SCHEDULE, 2, [first], ct).ConfigureAwait(false);
		Assert.Equal(WorkflowScheduleStartStatus.Created, started?[first.InstanceId]);
		Assert.Equal(2, (await ReadScheduleAsync(schedules, SCHEDULE).ConfigureAwait(false)).Revision);
	}

	/// <summary>A schedule that was never there, or has been deleted, starts nothing.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task StartScheduledAsync_OfAScheduleThatIsNotThere_StartsNothing()
	{
		IWorkflowScheduleStore schedules = RequireScheduleStore();
		CancellationToken ct = TestContext.Current.CancellationToken;
		CreateWorkflowRequest request = BuildStart(0);

		Assert.Null(await schedules.StartScheduledAsync(SCHEDULE, 1, [request], ct).ConfigureAwait(false));
		_ = await CreateScheduleAsync(schedules, BuildSchedule(SCHEDULE), nextDueAt: null).ConfigureAwait(false);
		Assert.True(await schedules.DeleteScheduleAsync(SCHEDULE, 1, ct).ConfigureAwait(false));
		Assert.Null(await schedules.StartScheduledAsync(SCHEDULE, 1, [request], ct).ConfigureAwait(false));

		Assert.Empty(await Store.GetAllExecutionStatesAsync(request.InstanceId, ct).ConfigureAwait(false));
	}

	/// <summary>
	/// An instance that is not the schedule's own keeps its id: it is not counted as started, a round records the clash
	/// and goes on with its other starts.
	/// </summary>
	/// <param name="name">The workflow name of the instance that holds the id.</param>
	/// <param name="tag">Its schedule tag, or an empty text for none.</param>
	[Theory]
	[InlineData("AnotherWorkflow", SCHEDULE)]
	[InlineData("ConformanceTestWorkflow", "")]
	[InlineData("ConformanceTestWorkflow", "another-schedule")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ScheduledStart_OfAnIdThatAnotherInstanceHolds_IsTakenByAnother(string name, string tag)
	{
		ArgumentNullException.ThrowIfNull(tag);
		IWorkflowScheduleStore schedules = RequireScheduleStore();
		CancellationToken ct = TestContext.Current.CancellationToken;
		CreateWorkflowRequest holder = BuildStart(0) with
		{
			Name = name,
			Tags = tag.Length == 0 ? null : new Dictionary<string, string> { [WorkflowScheduleTags.SCHEDULE_ID] = tag },
		};
		await Store.CreateWorkflowAsync(holder, ct).ConfigureAwait(false);
		await TakeTurnAsync(holder, WorkflowStatus.Running).ConfigureAwait(false);
		_ = await CreateScheduleAsync(schedules, BuildSchedule(SCHEDULE), ScheduleTime(TimeSpan.FromMinutes(-1))).ConfigureAwait(false);
		CreateWorkflowRequest taken = BuildStart(0);
		CreateWorkflowRequest free = BuildStart(1);

		IReadOnlyDictionary<string, WorkflowScheduleStartStatus> manual = await StartAsync(schedules, taken).ConfigureAwait(false);
		WorkflowScheduleClaim claim = await ClaimDueAsync(schedules).ConfigureAwait(false);
		DateTime nextDueAt = ScheduleTime(TimeSpan.FromHours(1));
		IReadOnlyDictionary<string, WorkflowScheduleStartStatus>? round = await schedules.CompleteScheduleRoundAsync(
			BuildRound(claim, nextDueAt) with { Starts = [taken, free], LastError = "planned" }, ct).ConfigureAwait(false);

		Assert.NotNull(round);
		Assert.Equal(2, round.Count);
		Assert.Equal(WorkflowScheduleStartStatus.TakenByAnother, round[taken.InstanceId]);
		Assert.Equal(WorkflowScheduleStartStatus.Created, round[free.InstanceId]);

		Assert.Equal(WorkflowScheduleStartStatus.TakenByAnother, manual[taken.InstanceId]);
		WorkflowSnapshot kept = await ReadInstanceAsync(holder.InstanceId).ConfigureAwait(false);
		Assert.Equal(holder.ExecutionId, kept.Instance.ExecutionId);
		Assert.Equal(name, kept.Name);
		Assert.Equal(WorkflowStatus.Pending, (await ReadInstanceAsync(free.InstanceId).ConfigureAwait(false)).Status);
		WorkflowSchedule after = await ReadScheduleAsync(schedules, SCHEDULE).ConfigureAwait(false);
		Assert.Equal([free.InstanceId], after.RecentInstanceIds);
		Assert.Equal(nextDueAt, after.NextDueAt);
		Assert.False(string.IsNullOrWhiteSpace(after.LastError));
		Assert.NotEqual("planned", after.LastError);
	}

	/// <summary>
	/// A claim names the recent instances that are not finished, pending and suspended ones included, and leaves out a
	/// purged one and an id that another instance has taken since.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TryClaimDueScheduleAsync_NamesTheRecentInstancesThatStillRun()
	{
		IWorkflowScheduleStore schedules = RequireScheduleStore();
		CancellationToken ct = TestContext.Current.CancellationToken;
		_ = await CreateScheduleAsync(schedules, BuildSchedule(SCHEDULE), ScheduleTime(TimeSpan.FromMinutes(-1))).ConfigureAwait(false);
		WorkflowStatus[] statuses =
		[
			WorkflowStatus.Running, WorkflowStatus.Suspended, WorkflowStatus.Completed, WorkflowStatus.Failed,
			WorkflowStatus.Terminated, WorkflowStatus.Completed, WorkflowStatus.Completed,
		];
		List<CreateWorkflowRequest> starts = [];
		for (int i = 0; i < statuses.Length; i++)
		{
			starts.Add(BuildStart(i));
			await ApplyRoundAsync(schedules, starts[i]).ConfigureAwait(false);
			await TakeTurnAsync(starts[i], statuses[i]).ConfigureAwait(false);
		}

		// The last but one is purged; the last one is purged and its id taken by an instance without the tag.
		await PurgeAsync(starts[5].InstanceId).ConfigureAwait(false);
		await PurgeAsync(starts[6].InstanceId).ConfigureAwait(false);
		await Store.CreateWorkflowAsync(BuildStart(6) with { Tags = null }, ct).ConfigureAwait(false);
		CreateWorkflowRequest pending = BuildStart(7);
		await ApplyRoundAsync(schedules, pending).ConfigureAwait(false);

		WorkflowScheduleClaim claim = await ClaimDueAsync(schedules).ConfigureAwait(false);

		Assert.Equal(
			[starts[0].InstanceId, starts[1].InstanceId, pending.InstanceId],
			claim.RunningInstanceIds.Order(StringComparer.Ordinal));
	}

	/// <summary>Past the limit of recent ids, the finished instances leave first, however old a running one is.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CompleteScheduleRoundAsync_PastTheRecentLimit_DropsFinishedInstancesFirst()
	{
		IWorkflowScheduleStore schedules = RequireScheduleStore();
		_ = await CreateScheduleAsync(schedules, BuildSchedule(SCHEDULE), ScheduleTime(TimeSpan.FromMinutes(-1))).ConfigureAwait(false);
		List<string> started = [];

		// The oldest stays running and every later one finishes, two more than the list holds.
		for (int i = 0; i < WorkflowScheduleLimits.MAX_RECENT_INSTANCE_IDS + 2; i++)
		{
			CreateWorkflowRequest start = BuildStart(i);
			await ApplyRoundAsync(schedules, start).ConfigureAwait(false);
			await TakeTurnAsync(start, i == 0 ? WorkflowStatus.Running : WorkflowStatus.Completed).ConfigureAwait(false);
			started.Add(start.InstanceId);
		}

		WorkflowSchedule after = await ReadScheduleAsync(schedules, SCHEDULE).ConfigureAwait(false);
		Assert.Equal([started[0], .. started.Skip(3)], after.RecentInstanceIds);
	}

	/// <summary>When every recent instance runs, the oldest ids leave.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CompleteScheduleRoundAsync_PastTheRecentLimitWithAllRunning_DropsTheOldest()
	{
		IWorkflowScheduleStore schedules = RequireScheduleStore();
		_ = await CreateScheduleAsync(schedules, BuildSchedule(SCHEDULE), ScheduleTime(TimeSpan.FromMinutes(-1))).ConfigureAwait(false);
		CreateWorkflowRequest[] starts = [.. Enumerable.Range(0, WorkflowScheduleLimits.MAX_RECENT_INSTANCE_IDS + 2).Select(BuildStart)];

		await ApplyRoundAsync(schedules, starts).ConfigureAwait(false);

		WorkflowSchedule after = await ReadScheduleAsync(schedules, SCHEDULE).ConfigureAwait(false);
		Assert.Equal(starts.Skip(2).Select(start => start.InstanceId), after.RecentInstanceIds);
	}

	/// <summary>Deleting a task hub deletes its schedules.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task DeleteAsync_RemovesTheSchedulesOfTheHub()
	{
		IWorkflowScheduleStore schedules = RequireScheduleStore();
		CancellationToken ct = TestContext.Current.CancellationToken;
		_ = await CreateScheduleAsync(schedules, BuildSchedule(SCHEDULE), ScheduleTime(TimeSpan.FromMinutes(-1))).ConfigureAwait(false);

		await Store.DeleteAsync(ct).ConfigureAwait(false);
		await Store.CreateIfNotExistsAsync(ct).ConfigureAwait(false);

		Assert.Null(await schedules.GetScheduleAsync(SCHEDULE, ct).ConfigureAwait(false));
		Assert.Empty(await QueryScheduleIdsAsync(schedules, new WorkflowScheduleQuery()).ConfigureAwait(false));
		Assert.Null(await schedules.TryClaimDueScheduleAsync(_scheduleLease, ct).ConfigureAwait(false));
	}

	// The start of the due time that many minutes after a fixed one, as the engine builds it. Each call is a new request
	// with its own execution id, for the same instance id when the minutes are the same.
	private static CreateWorkflowRequest BuildStart(int minute)
	{
		string instanceId = WorkflowScheduleInstanceId.ForDueTime(SCHEDULE, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMinutes(minute));
		return new CreateWorkflowRequest
		{
			InstanceId = instanceId,
			ExecutionId = Guid.NewGuid().ToString("N"),
			ExecutionCreatedAt = ScheduleTime(TimeSpan.Zero),
			Name = "ConformanceTestWorkflow",
			Version = "1.0",
			StartMessagePayload = $$"""{"eventType":"ExecutionStarted","instanceId":"{{instanceId}}"}""",
			Tags = new Dictionary<string, string> { [WorkflowScheduleTags.SCHEDULE_ID] = SCHEDULE },
			DedupeStatuses = [],
		};
	}

	private static WorkflowOutboundMessage BuildTermination(string instanceId)
		=> new() { TargetInstanceId = instanceId, Payload = """{"eventType":"ExecutionTerminated"}""" };

	// Starts from the definition as it was created.
	private static async Task<IReadOnlyDictionary<string, WorkflowScheduleStartStatus>> StartAsync(IWorkflowScheduleStore schedules, params CreateWorkflowRequest[] requests)
	{
		IReadOnlyDictionary<string, WorkflowScheduleStartStatus>? started = await schedules.StartScheduledAsync(SCHEDULE, 1, requests, TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.NotNull(started);
		return started;
	}

	private static async Task<WorkflowScheduleClaim> ClaimDueAsync(IWorkflowScheduleStore schedules)
	{
		WorkflowScheduleClaim? claim = await schedules.TryClaimDueScheduleAsync(_scheduleLease, TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.NotNull(claim);
		return claim;
	}

	// Claims the schedule and applies a round that makes the starts and leaves it due again.
	private static async Task ApplyRoundAsync(IWorkflowScheduleStore schedules, params CreateWorkflowRequest[] starts)
	{
		WorkflowScheduleClaim claim = await ClaimDueAsync(schedules).ConfigureAwait(false);
		Assert.NotNull(await schedules.CompleteScheduleRoundAsync(
			BuildRound(claim, ScheduleTime(TimeSpan.FromMinutes(-1))) with { Starts = starts },
			TestContext.Current.CancellationToken).ConfigureAwait(false));
	}

	// Takes the first turn of a started instance, which has to be the only one with something waiting, and leaves it with
	// the status. The checkpoint keeps the name and the tags, as the engine's do.
	private async Task TakeTurnAsync(CreateWorkflowRequest start, WorkflowStatus status)
	{
		WorkflowClaim claim = await ClaimInstanceAsync(start.InstanceId).ConfigureAwait(false);
		WorkflowStoreCheckpoint checkpoint = BuildCheckpoint(
			start.InstanceId,
			start.ExecutionId,
			start.ExecutionCreatedAt,
			claim.LockToken,
			consumedMessageIds: [.. claim.Messages.Select(message => message.MessageId)],
			status: status);

		await Store.CheckpointWorkflowAsync(
			checkpoint with { State = BuildState(start.InstanceId, start.ExecutionId, status, start.ExecutionCreatedAt) with { Name = start.Name, Tags = start.Tags } },
			TestContext.Current.CancellationToken).ConfigureAwait(false);
	}

	private async Task<WorkflowSnapshot> ReadInstanceAsync(string instanceId)
	{
		WorkflowSnapshot? snapshot = await Store.GetWorkflowStateAsync(instanceId, null, TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.NotNull(snapshot);
		return snapshot;
	}

	private async Task PurgeAsync(string instanceId)
	{
		WorkflowPurgeResult purged = await Store.PurgeInstancesAsync(
			new WorkflowPurgeFilter { CreatedTimeFrom = DateTime.UnixEpoch, RuntimeStatus = [WorkflowStatus.Completed], InstanceIds = [instanceId] },
			TestContext.Current.CancellationToken).ConfigureAwait(false);

		Assert.Equal(1, purged.DeletedInstanceCount);
	}
}
