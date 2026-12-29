// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Schedules;

namespace GoldBull.Workflow.Store.Conformance;

/// <summary>
/// Exercises how <see cref="IWorkflowScheduleStore"/> keeps schedules: create, read, query, update, pause and delete.
/// Skipped for a store without the facet.
/// </summary>
/// <remarks>
/// The expectations are what the XML documentation of the facet and of its records states. Which rows a name pattern
/// keeps comes from <see cref="WorkflowNamePatterns"/>, never from the store.
/// </remarks>
public abstract partial class WorkflowStoreConformanceTests
{
	private static readonly (string Id, string WorkflowName)[] _listed =
	[
		("orders-nightly", "Orders/Ship"),
		("orders-hourly", "Orders/Cancel"),
		("billing-nightly", "Billing/Charge"),
		("Orders-weekly", "orders/ship"),
		("a_b", "Ledger%"),
		("axb", "LedgerX"),
	];

	/// <summary>Every member of a definition is read back as it was given, on a schedule that has not run yet.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateScheduleAsync_WithEveryFieldSet_ReadsBackAsGiven()
	{
		IWorkflowScheduleStore schedules = RequireScheduleStore();
		DateTime startAt = ScheduleTime(TimeSpan.FromDays(1));
		WorkflowScheduleDefinition definition = new()
		{
			Id = "tenant:eu:nightly",
			WorkflowName = "Orders/Ship",
			WorkflowVersion = "V2",
			Input = """{ "b": 1, "a": "ä" }""",
			Tags = new Dictionary<string, string> { ["team"] = "ops", ["cost-center"] = "42" },
			IsHidden = true,
			Cron = "15 4 * * MON-FRI",
			TimeZoneId = "Europe/Berlin",
			StartAt = startAt,
			EndAt = startAt.AddDays(90),
			Overlap = WorkflowScheduleOverlapPolicy.BufferOne,
			CatchUpWindow = TimeSpan.FromMinutes(90),
			Note = "Ships what was ordered the day before.",
		};
		DateTime nextDueAt = startAt.AddHours(4);

		WorkflowSchedule created = await CreateScheduleAsync(schedules, definition, nextDueAt, "alice").ConfigureAwait(false);
		WorkflowSchedule read = await ReadScheduleAsync(schedules, definition.Id).ConfigureAwait(false);

		foreach (WorkflowSchedule schedule in (WorkflowSchedule[])[created, read])
		{
			AssertDefinition(definition, schedule.Definition);
			Assert.Equal(1, schedule.Revision);
			Assert.False(schedule.Paused);
			Assert.Equal(nextDueAt, schedule.NextDueAt);
			Assert.Equal(DateTimeKind.Utc, schedule.NextDueAt!.Value.Kind);
			Assert.Equal(DateTimeKind.Utc, schedule.Definition.StartAt!.Value.Kind);
			Assert.Null(schedule.LastDueAt);
			Assert.Null(schedule.BufferedDueAt);
			Assert.Empty(schedule.RecentInstanceIds);
			Assert.Equal(0, schedule.MissedCount);
			Assert.Equal(0, schedule.SkippedCount);
			Assert.Null(schedule.LastError);
			Assert.Equal("alice", schedule.CreatedBy);
			Assert.NotEqual(default, schedule.CreatedAt);
			Assert.True(schedule.UpdatedAt >= schedule.CreatedAt);
		}
	}

	/// <summary>What a definition leaves out stays out, and a schedule may have nothing due.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateScheduleAsync_WithAnIntervalAndTheDefaults_ReadsBackAsGiven()
	{
		IWorkflowScheduleStore schedules = RequireScheduleStore();
		WorkflowScheduleDefinition definition = new() { Id = "poll", WorkflowName = "Orders/Poll", Interval = TimeSpan.FromSeconds(90) };

		_ = await CreateScheduleAsync(schedules, definition, nextDueAt: null).ConfigureAwait(false);
		WorkflowSchedule read = await ReadScheduleAsync(schedules, "poll").ConfigureAwait(false);

		AssertDefinition(definition, read.Definition);
		Assert.Null(read.NextDueAt);
	}

	/// <summary>Nothing is found, changed or created under an id that no schedule has.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ScheduleMembers_OfAnUnknownId_FindNothing()
	{
		IWorkflowScheduleStore schedules = RequireScheduleStore();
		CancellationToken ct = TestContext.Current.CancellationToken;

		Assert.Null(await schedules.GetScheduleAsync("nobody", ct).ConfigureAwait(false));
		Assert.Null(await schedules.UpdateScheduleAsync(BuildSchedule("nobody"), 1, null, "alice", ct).ConfigureAwait(false));
		Assert.Null(await schedules.SetSchedulePausedAsync("nobody", true, null, null, "alice", ct).ConfigureAwait(false));
		Assert.False(await schedules.DeleteScheduleAsync("nobody", null, ct).ConfigureAwait(false));
		Assert.False(await schedules.DeleteScheduleAsync("nobody", 1, ct).ConfigureAwait(false));
		Assert.Null(await schedules.GetScheduleAsync("nobody", ct).ConfigureAwait(false));
	}

	/// <summary>A second schedule under a taken id is refused and the first one is left as it was.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateScheduleAsync_WithATakenId_IsRefusedAndKeepsTheFirst()
	{
		IWorkflowScheduleStore schedules = RequireScheduleStore();
		_ = await CreateScheduleAsync(schedules, BuildSchedule("nightly", "Orders/Ship"), nextDueAt: null).ConfigureAwait(false);

		await Assert.ThrowsAsync<WorkflowScheduleAlreadyExistsException>(
			() => CreateScheduleAsync(schedules, BuildSchedule("nightly", "Orders/Cancel"), nextDueAt: null)).ConfigureAwait(false);

		WorkflowSchedule kept = await ReadScheduleAsync(schedules, "nightly").ConfigureAwait(false);
		Assert.Equal("Orders/Ship", kept.Definition.WorkflowName);
		Assert.Equal(1, kept.Revision);
	}

	/// <summary>A hub holds no more schedules than the limit, and deleting one makes room again.</summary>
	/// <remarks>The creates run one after another, because a provider may let concurrent ones pass the limit by a few.</remarks>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateScheduleAsync_BeyondTheHubLimit_IsRefused()
	{
		IWorkflowScheduleStore schedules = RequireScheduleStore();
		for (int i = 0; i < WorkflowScheduleLimits.MAX_SCHEDULES_PER_HUB; i++)
		{
			_ = await CreateScheduleAsync(schedules, BuildSchedule($"schedule-{i}"), nextDueAt: null).ConfigureAwait(false);
		}

		await Assert.ThrowsAsync<WorkflowScheduleLimitExceededException>(
			() => CreateScheduleAsync(schedules, BuildSchedule("one-too-many"), nextDueAt: null)).ConfigureAwait(false);
		Assert.Null(await schedules.GetScheduleAsync("one-too-many", TestContext.Current.CancellationToken).ConfigureAwait(false));

		Assert.True(await schedules.DeleteScheduleAsync("schedule-0", null, TestContext.Current.CancellationToken).ConfigureAwait(false));
		_ = await CreateScheduleAsync(schedules, BuildSchedule("one-too-many"), nextDueAt: null).ConfigureAwait(false);
	}

	/// <summary>A deleted schedule is gone, and its id can be used by a new one.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task DeleteScheduleAsync_RemovesTheScheduleAndFreesItsId()
	{
		IWorkflowScheduleStore schedules = RequireScheduleStore();
		CancellationToken ct = TestContext.Current.CancellationToken;
		_ = await CreateScheduleAsync(schedules, BuildSchedule("nightly"), nextDueAt: null).ConfigureAwait(false);
		_ = await schedules.SetSchedulePausedAsync("nightly", true, null, null, "alice", ct).ConfigureAwait(false);

		Assert.True(await schedules.DeleteScheduleAsync("nightly", null, ct).ConfigureAwait(false));

		Assert.Null(await schedules.GetScheduleAsync("nightly", ct).ConfigureAwait(false));
		Assert.Empty(await QueryScheduleIdsAsync(schedules, new WorkflowScheduleQuery()).ConfigureAwait(false));
		Assert.False(await schedules.DeleteScheduleAsync("nightly", null, ct).ConfigureAwait(false));
		WorkflowSchedule again = await CreateScheduleAsync(schedules, BuildSchedule("nightly"), nextDueAt: null).ConfigureAwait(false);
		// Above the two revisions the deleted one had.
		Assert.True(again.Revision > 2);
		Assert.False(again.Paused);
	}

	/// <summary>
	/// A schedule created under the id of a deleted one is another schedule: no revision that was read from the deleted one
	/// is accepted by it, so nothing that was decided about the old definition is applied to the new one.
	/// </summary>
	/// <param name="deleteTheHub">Whether the first schedule goes with its hub, rather than by itself.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AScheduleCreatedAfterADelete_AcceptsNoRevisionOfTheDeletedOne(bool deleteTheHub)
	{
		IWorkflowScheduleStore schedules = RequireScheduleStore();
		CancellationToken ct = TestContext.Current.CancellationToken;
		_ = await CreateScheduleAsync(schedules, BuildSchedule(SCHEDULE), ScheduleTime(TimeSpan.FromHours(1))).ConfigureAwait(false);
		_ = await schedules.SetSchedulePausedAsync(SCHEDULE, true, null, null, "bob", ct).ConfigureAwait(false);
		WorkflowSchedule? last = await schedules.UpdateScheduleAsync(BuildSchedule(SCHEDULE), 2, null, "bob", ct).ConfigureAwait(false);
		Assert.Equal(3, last?.Revision);
		if (deleteTheHub)
		{
			await Store.DeleteAsync(ct).ConfigureAwait(false);
			await Store.CreateIfNotExistsAsync(ct).ConfigureAwait(false);
		}
		else
		{
			Assert.True(await schedules.DeleteScheduleAsync(SCHEDULE, 3, ct).ConfigureAwait(false));
		}

		WorkflowSchedule created = await CreateScheduleAsync(schedules, BuildSchedule(SCHEDULE, "Payroll/Run"), ScheduleTime(TimeSpan.FromHours(1)), "carol").ConfigureAwait(false);
		CreateWorkflowRequest start = BuildStart(0);

		Assert.True(created.Revision > 3);
		for (long stale = 1; stale <= 3; stale++)
		{
			long revision = stale;
			Func<Task>[] calls =
			[
				() => schedules.UpdateScheduleAsync(BuildSchedule(SCHEDULE), revision, null, "bob", ct),
				() => schedules.DeleteScheduleAsync(SCHEDULE, revision, ct),
				() => schedules.SetSchedulePausedAsync(SCHEDULE, true, null, revision, "bob", ct),
				() => schedules.SetSchedulePausedAsync(SCHEDULE, false, ScheduleTime(TimeSpan.FromHours(2)), revision, "bob", ct),
				() => schedules.StartScheduledAsync(SCHEDULE, revision, [start], ct),
			];
			foreach (Func<Task> call in calls)
			{
				_ = await Assert.ThrowsAsync<WorkflowScheduleRevisionConflictException>(call).ConfigureAwait(false);
			}
		}

		WorkflowSchedule kept = await ReadScheduleAsync(schedules, SCHEDULE).ConfigureAwait(false);
		Assert.Equal("Payroll/Run", kept.Definition.WorkflowName);
		Assert.False(kept.Paused);
		Assert.Equal(created.Revision, kept.Revision);
		Assert.Equal(created.NextDueAt, kept.NextDueAt);
		// A new schedule, not a changed one.
		Assert.Equal(kept.CreatedAt, kept.UpdatedAt);
		Assert.Equal("carol", kept.CreatedBy);
		Assert.Equal("carol", kept.UpdatedBy);
		Assert.Empty(await Store.GetAllExecutionStatesAsync(start.InstanceId, ct).ConfigureAwait(false));

		// The same holds for the schedule after this one.
		Assert.True(await schedules.DeleteScheduleAsync(SCHEDULE, created.Revision, ct).ConfigureAwait(false));
		WorkflowSchedule next = await CreateScheduleAsync(schedules, BuildSchedule(SCHEDULE), nextDueAt: null).ConfigureAwait(false);
		Assert.True(next.Revision > created.Revision);
	}

	/// <summary>An update at the revision that was read replaces the definition and raises the revision.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task UpdateScheduleAsync_AtTheReadRevision_ReplacesTheDefinition()
	{
		IWorkflowScheduleStore schedules = RequireScheduleStore();
		WorkflowScheduleDefinition first = BuildSchedule("nightly") with { Note = "first", Tags = new Dictionary<string, string> { ["team"] = "ops" } };
		WorkflowSchedule created = await CreateScheduleAsync(schedules, first, ScheduleTime(TimeSpan.FromHours(1))).ConfigureAwait(false);
		WorkflowScheduleDefinition second = new() { Id = "nightly", WorkflowName = "Orders/Cancel", Interval = TimeSpan.FromMinutes(5) };
		DateTime nextDueAt = ScheduleTime(TimeSpan.FromHours(2));

		WorkflowSchedule? updated = await schedules.UpdateScheduleAsync(second, created.Revision, nextDueAt, "bob", TestContext.Current.CancellationToken).ConfigureAwait(false);
		WorkflowSchedule read = await ReadScheduleAsync(schedules, "nightly").ConfigureAwait(false);

		Assert.NotNull(updated);
		foreach (WorkflowSchedule schedule in (WorkflowSchedule[])[updated, read])
		{
			AssertDefinition(second, schedule.Definition);
			Assert.Equal(2, schedule.Revision);
			Assert.Equal(nextDueAt, schedule.NextDueAt);
			Assert.Equal(created.CreatedAt, schedule.CreatedAt);
		}
	}

	/// <summary>An update at an earlier revision is refused and changes nothing.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task UpdateScheduleAsync_AtAStaleRevision_IsRefusedAndChangesNothing()
	{
		IWorkflowScheduleStore schedules = RequireScheduleStore();
		CancellationToken ct = TestContext.Current.CancellationToken;
		_ = await CreateScheduleAsync(schedules, BuildSchedule("nightly"), nextDueAt: null).ConfigureAwait(false);
		DateTime nextDueAt = ScheduleTime(TimeSpan.FromHours(1));
		_ = await schedules.UpdateScheduleAsync(BuildSchedule("nightly") with { Note = "second" }, 1, nextDueAt, "bob", ct).ConfigureAwait(false);

		await Assert.ThrowsAsync<WorkflowScheduleRevisionConflictException>(
			() => schedules.UpdateScheduleAsync(BuildSchedule("nightly") with { Note = "stale" }, 1, null, "carol", ct)).ConfigureAwait(false);

		WorkflowSchedule kept = await ReadScheduleAsync(schedules, "nightly").ConfigureAwait(false);
		Assert.Equal("second", kept.Definition.Note);
		Assert.Equal(2, kept.Revision);
		Assert.Equal(nextDueAt, kept.NextDueAt);
		Assert.Equal("bob", kept.UpdatedBy);
	}

	/// <summary>A buffered due time belongs to the old definition; the counts belong to the schedule.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task UpdateScheduleAsync_AfterARound_ClearsTheBufferedTimeAndKeepsTheCounts()
	{
		IWorkflowScheduleStore schedules = RequireScheduleStore();
		await CompleteBufferingRoundAsync(schedules, "nightly").ConfigureAwait(false);

		WorkflowSchedule? updated = await schedules.UpdateScheduleAsync(
			BuildSchedule("nightly"), 1, ScheduleTime(TimeSpan.FromHours(1)), "bob", TestContext.Current.CancellationToken).ConfigureAwait(false);

		Assert.NotNull(updated);
		Assert.Null(updated.BufferedDueAt);
		Assert.Equal(2, updated.MissedCount);
		Assert.Equal(3, updated.SkippedCount);
	}

	/// <summary>An update neither resumes a paused schedule nor gives it something due.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task UpdateScheduleAsync_OfAPausedSchedule_LeavesItPaused()
	{
		IWorkflowScheduleStore schedules = RequireScheduleStore();
		CancellationToken ct = TestContext.Current.CancellationToken;
		_ = await CreateScheduleAsync(schedules, BuildSchedule("nightly"), ScheduleTime(TimeSpan.FromHours(1))).ConfigureAwait(false);
		WorkflowSchedule? paused = await schedules.SetSchedulePausedAsync("nightly", true, null, null, "alice", ct).ConfigureAwait(false);
		Assert.NotNull(paused);

		WorkflowSchedule? updated = await schedules.UpdateScheduleAsync(
			BuildSchedule("nightly") with { Note = "changed" }, paused.Revision, ScheduleTime(TimeSpan.FromMinutes(-1)), "bob", ct).ConfigureAwait(false);

		Assert.NotNull(updated);
		Assert.True(updated.Paused);
		Assert.Null(updated.NextDueAt);
		Assert.Equal("changed", updated.Definition.Note);
		Assert.Null(await schedules.TryClaimDueScheduleAsync(LeaseDuration, ct).ConfigureAwait(false));
	}

	/// <summary>A pause leaves nothing due and nothing buffered; a resume sets what is due next. Both raise the revision.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SetSchedulePausedAsync_PausesAndResumes()
	{
		IWorkflowScheduleStore schedules = RequireScheduleStore();
		CancellationToken ct = TestContext.Current.CancellationToken;
		await CompleteBufferingRoundAsync(schedules, "nightly").ConfigureAwait(false);

		WorkflowSchedule? paused = await schedules.SetSchedulePausedAsync("nightly", true, ScheduleTime(TimeSpan.FromHours(1)), null, "alice", ct).ConfigureAwait(false);
		WorkflowSchedule readPaused = await ReadScheduleAsync(schedules, "nightly").ConfigureAwait(false);
		DateTime nextDueAt = ScheduleTime(TimeSpan.FromHours(2));
		WorkflowSchedule? resumed = await schedules.SetSchedulePausedAsync("nightly", false, nextDueAt, null, "alice", ct).ConfigureAwait(false);
		WorkflowSchedule readResumed = await ReadScheduleAsync(schedules, "nightly").ConfigureAwait(false);

		Assert.NotNull(paused);
		foreach (WorkflowSchedule schedule in (WorkflowSchedule[])[paused, readPaused])
		{
			Assert.True(schedule.Paused);
			Assert.Equal(2, schedule.Revision);
			Assert.Null(schedule.NextDueAt);
			Assert.Null(schedule.BufferedDueAt);
			Assert.Equal(2, schedule.MissedCount);
		}

		Assert.NotNull(resumed);
		foreach (WorkflowSchedule schedule in (WorkflowSchedule[])[resumed, readResumed])
		{
			Assert.False(schedule.Paused);
			Assert.Equal(3, schedule.Revision);
			Assert.Equal(nextDueAt, schedule.NextDueAt);
		}
	}

	/// <summary>A resume computed from an older definition is refused: the schedule stays paused as it was.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SetSchedulePausedAsync_AtAStaleRevision_IsRefusedAndChangesNothing()
	{
		IWorkflowScheduleStore schedules = RequireScheduleStore();
		CancellationToken ct = TestContext.Current.CancellationToken;
		_ = await CreateScheduleAsync(schedules, BuildSchedule("nightly"), ScheduleTime(TimeSpan.FromHours(1))).ConfigureAwait(false);
		WorkflowSchedule? paused = await schedules.SetSchedulePausedAsync("nightly", true, null, null, "alice", ct).ConfigureAwait(false);
		Assert.NotNull(paused);
		_ = await schedules.UpdateScheduleAsync(BuildSchedule("nightly") with { Note = "changed" }, paused.Revision, null, "bob", ct).ConfigureAwait(false);

		_ = await Assert.ThrowsAsync<WorkflowScheduleRevisionConflictException>(
			() => schedules.SetSchedulePausedAsync("nightly", false, ScheduleTime(TimeSpan.FromHours(2)), paused.Revision, "carol", ct)).ConfigureAwait(false);

		WorkflowSchedule after = await ReadScheduleAsync(schedules, "nightly").ConfigureAwait(false);
		Assert.True(after.Paused);
		Assert.Null(after.NextDueAt);
		Assert.Equal(paused.Revision + 1, after.Revision);
		Assert.Equal("bob", after.UpdatedBy);
		Assert.NotNull(await schedules.SetSchedulePausedAsync("nightly", false, ScheduleTime(TimeSpan.FromHours(2)), after.Revision, "carol", ct).ConfigureAwait(false));
		Assert.Null(await schedules.SetSchedulePausedAsync("nobody", false, null, 1, "carol", ct).ConfigureAwait(false));
	}

	/// <summary>
	/// A delete and a pause that name an earlier revision are refused and leave the schedule as it is: what was decided about
	/// one definition, such as whether the caller may act on its workflow, is not applied to another.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task DeleteAndPause_AtAStaleRevision_AreRefusedAndChangeNothing()
	{
		IWorkflowScheduleStore schedules = RequireScheduleStore();
		CancellationToken ct = TestContext.Current.CancellationToken;
		_ = await CreateScheduleAsync(schedules, BuildSchedule("nightly", "Orders/Ship"), ScheduleTime(TimeSpan.FromHours(1))).ConfigureAwait(false);
		DateTime nextDueAt = ScheduleTime(TimeSpan.FromHours(2));
		_ = await schedules.UpdateScheduleAsync(BuildSchedule("nightly", "Payroll/Run"), 1, nextDueAt, "bob", ct).ConfigureAwait(false);

		_ = await Assert.ThrowsAsync<WorkflowScheduleRevisionConflictException>(
			() => schedules.DeleteScheduleAsync("nightly", 1, ct)).ConfigureAwait(false);
		_ = await Assert.ThrowsAsync<WorkflowScheduleRevisionConflictException>(
			() => schedules.SetSchedulePausedAsync("nightly", true, null, 1, "carol", ct)).ConfigureAwait(false);

		WorkflowSchedule kept = await ReadScheduleAsync(schedules, "nightly").ConfigureAwait(false);
		Assert.Equal("Payroll/Run", kept.Definition.WorkflowName);
		Assert.False(kept.Paused);
		Assert.Equal(2, kept.Revision);
		Assert.Equal(nextDueAt, kept.NextDueAt);
		Assert.Equal("bob", kept.UpdatedBy);

		// The revision the schedule is at is accepted.
		Assert.NotNull(await schedules.SetSchedulePausedAsync("nightly", true, null, 2, "carol", ct).ConfigureAwait(false));
		Assert.True(await schedules.DeleteScheduleAsync("nightly", 3, ct).ConfigureAwait(false));
		Assert.Null(await schedules.GetScheduleAsync("nightly", ct).ConfigureAwait(false));
	}

	/// <summary>The creator is kept for good, and whoever changed the schedule last is named.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ScheduleChanges_KeepWhoMadeThem()
	{
		IWorkflowScheduleStore schedules = RequireScheduleStore();
		CancellationToken ct = TestContext.Current.CancellationToken;
		WorkflowSchedule created = await CreateScheduleAsync(schedules, BuildSchedule("nightly"), nextDueAt: null, "alice").ConfigureAwait(false);

		_ = await schedules.UpdateScheduleAsync(BuildSchedule("nightly"), 1, null, "bob", ct).ConfigureAwait(false);
		WorkflowSchedule updated = await ReadScheduleAsync(schedules, "nightly").ConfigureAwait(false);
		_ = await schedules.SetSchedulePausedAsync("nightly", true, null, null, "carol", ct).ConfigureAwait(false);
		WorkflowSchedule paused = await ReadScheduleAsync(schedules, "nightly").ConfigureAwait(false);
		_ = await schedules.SetSchedulePausedAsync("nightly", false, null, null, "dave", ct).ConfigureAwait(false);
		WorkflowSchedule resumed = await ReadScheduleAsync(schedules, "nightly").ConfigureAwait(false);

		Assert.Equal("alice", created.CreatedBy);
		Assert.Equal(["bob", "carol", "dave"], [updated.UpdatedBy, paused.UpdatedBy, resumed.UpdatedBy]);
		Assert.All([updated, paused, resumed], schedule => Assert.Equal("alice", schedule.CreatedBy));
		Assert.All([updated, paused, resumed], schedule => Assert.Equal(created.CreatedAt, schedule.CreatedAt));
		Assert.True(created.UpdatedAt <= updated.UpdatedAt && updated.UpdatedAt <= paused.UpdatedAt && paused.UpdatedAt <= resumed.UpdatedAt);
	}

	/// <summary>A claim and a round are the scheduler's work, not a change that somebody made.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ScheduleRounds_LeaveWhoChangedTheScheduleLast()
	{
		IWorkflowScheduleStore schedules = RequireScheduleStore();
		WorkflowSchedule created = await CreateScheduleAsync(schedules, BuildSchedule("nightly"), ScheduleTime(TimeSpan.FromMinutes(-1)), "alice").ConfigureAwait(false);

		WorkflowScheduleClaim claim = await ClaimScheduleAsync(schedules).ConfigureAwait(false);
		WorkflowSchedule claimed = await ReadScheduleAsync(schedules, "nightly").ConfigureAwait(false);
		Assert.NotNull(await schedules.CompleteScheduleRoundAsync(
			BuildRound(claim, ScheduleTime(TimeSpan.FromHours(1))), TestContext.Current.CancellationToken).ConfigureAwait(false));
		WorkflowSchedule completed = await ReadScheduleAsync(schedules, "nightly").ConfigureAwait(false);

		Assert.All([claimed, completed], schedule => Assert.Equal("alice", schedule.UpdatedBy));
		Assert.All([claimed, completed], schedule => Assert.Equal(created.UpdatedAt, schedule.UpdatedAt));
	}

	/// <summary>What the last round reported stays until another round says otherwise.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ScheduleChanges_KeepTheLastError()
	{
		IWorkflowScheduleStore schedules = RequireScheduleStore();
		CancellationToken ct = TestContext.Current.CancellationToken;
		_ = await CreateScheduleAsync(schedules, BuildSchedule("nightly"), ScheduleTime(TimeSpan.FromMinutes(-1))).ConfigureAwait(false);
		WorkflowScheduleClaim claim = await ClaimScheduleAsync(schedules).ConfigureAwait(false);
		Assert.NotNull(await schedules.CompleteScheduleRoundAsync(
			BuildRound(claim, ScheduleTime(TimeSpan.FromHours(1))) with { LastError = "The zone is missing." }, ct).ConfigureAwait(false));

		WorkflowSchedule? updated = await schedules.UpdateScheduleAsync(BuildSchedule("nightly"), 1, ScheduleTime(TimeSpan.FromHours(1)), "bob", ct).ConfigureAwait(false);
		WorkflowSchedule? paused = await schedules.SetSchedulePausedAsync("nightly", true, null, null, "bob", ct).ConfigureAwait(false);
		WorkflowSchedule? resumed = await schedules.SetSchedulePausedAsync("nightly", false, ScheduleTime(TimeSpan.FromHours(1)), null, "bob", ct).ConfigureAwait(false);

		Assert.Equal(["The zone is missing.", "The zone is missing.", "The zone is missing."], [updated?.LastError, paused?.LastError, resumed?.LastError]);
	}

	/// <summary>A paused schedule is not claimed, however long ago it fell due.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TryClaimDueScheduleAsync_NeverTakesAPausedSchedule()
	{
		IWorkflowScheduleStore schedules = RequireScheduleStore();
		CancellationToken ct = TestContext.Current.CancellationToken;
		_ = await CreateScheduleAsync(schedules, BuildSchedule("nightly"), ScheduleTime(TimeSpan.FromDays(-1))).ConfigureAwait(false);
		_ = await schedules.SetSchedulePausedAsync("nightly", true, null, null, "alice", ct).ConfigureAwait(false);

		Assert.Null(await schedules.TryClaimDueScheduleAsync(LeaseDuration, ct).ConfigureAwait(false));

		_ = await schedules.SetSchedulePausedAsync("nightly", false, ScheduleTime(TimeSpan.FromMinutes(-1)), null, "alice", ct).ConfigureAwait(false);
		WorkflowScheduleClaim claim = await ClaimScheduleAsync(schedules).ConfigureAwait(false);
		Assert.Equal("nightly", claim.Schedule.Definition.Id);
	}

	/// <summary>A round under a live claim is applied. The cases below that expect a refusal rest on this.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CompleteScheduleRoundAsync_UnderALiveClaim_IsApplied()
	{
		IWorkflowScheduleStore schedules = RequireScheduleStore();
		_ = await CreateScheduleAsync(schedules, BuildSchedule("nightly"), ScheduleTime(TimeSpan.FromMinutes(-1))).ConfigureAwait(false);
		WorkflowScheduleClaim claim = await ClaimScheduleAsync(schedules).ConfigureAwait(false);
		DateTime nextDueAt = ScheduleTime(TimeSpan.FromHours(1));

		Assert.NotNull(await schedules.CompleteScheduleRoundAsync(BuildRound(claim, nextDueAt), TestContext.Current.CancellationToken).ConfigureAwait(false));

		WorkflowSchedule after = await ReadScheduleAsync(schedules, "nightly").ConfigureAwait(false);
		Assert.Equal(nextDueAt, after.NextDueAt);
		Assert.Equal(claim.Schedule.NextDueAt, after.LastDueAt);
		Assert.Equal(1, after.Revision);
	}

	/// <summary>A round planned before a pause or a resume is refused and changes nothing.</summary>
	/// <param name="pause">Whether the schedule is paused after the claim.</param>
	/// <param name="resume">Whether it is resumed after the claim.</param>
	[Theory]
	[InlineData(true, false)]
	[InlineData(true, true)]
	[InlineData(false, true)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CompleteScheduleRoundAsync_AfterAPauseOrAResume_IsRefused(bool pause, bool resume)
	{
		IWorkflowScheduleStore schedules = RequireScheduleStore();
		CancellationToken ct = TestContext.Current.CancellationToken;
		_ = await CreateScheduleAsync(schedules, BuildSchedule("nightly"), ScheduleTime(TimeSpan.FromMinutes(-1))).ConfigureAwait(false);
		WorkflowScheduleClaim claim = await ClaimScheduleAsync(schedules).ConfigureAwait(false);

		if (pause)
		{
			_ = await schedules.SetSchedulePausedAsync("nightly", true, null, null, "alice", ct).ConfigureAwait(false);
		}

		if (resume)
		{
			_ = await schedules.SetSchedulePausedAsync("nightly", false, ScheduleTime(TimeSpan.FromHours(2)), null, "alice", ct).ConfigureAwait(false);
		}

		WorkflowSchedule before = await ReadScheduleAsync(schedules, "nightly").ConfigureAwait(false);
		IReadOnlyDictionary<string, WorkflowScheduleStartStatus>? applied = await schedules.CompleteScheduleRoundAsync(
			BuildRound(claim, ScheduleTime(TimeSpan.FromHours(1))) with { MissedIncrement = 1, LastError = "late" }, ct).ConfigureAwait(false);
		WorkflowSchedule after = await ReadScheduleAsync(schedules, "nightly").ConfigureAwait(false);

		Assert.Null(applied);
		Assert.Equal(before.Paused, after.Paused);
		Assert.Equal(before.Revision, after.Revision);
		Assert.Equal(before.NextDueAt, after.NextDueAt);
		Assert.Null(after.LastDueAt);
		Assert.Equal(0, after.MissedCount);
		Assert.Null(after.LastError);
	}

	/// <summary>The id and the workflow name patterns are wildcards over the whole value, with case, and both have to match.</summary>
	/// <param name="idPattern">The pattern for the id, or an empty text for none.</param>
	/// <param name="namePattern">The pattern for the workflow name, or an empty text for none.</param>
	[Theory]
	[InlineData("", "")]
	[InlineData("orders-*", "")]
	[InlineData("*-nightly", "")]
	[InlineData("?rders-*", "")]
	[InlineData("a_b", "")]
	[InlineData("orders", "")]
	[InlineData("", "Orders/*")]
	[InlineData("", "Orders/Shi?")]
	[InlineData("", "Ledger%")]
	[InlineData("*-nightly", "Orders/*")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task QuerySchedulesAsync_ByPatterns_ListsTheMatchesOrderedById(string idPattern, string namePattern)
	{
		ArgumentNullException.ThrowIfNull(idPattern);
		ArgumentNullException.ThrowIfNull(namePattern);
		IWorkflowScheduleStore schedules = RequireScheduleStore();
		await CreateListedSchedulesAsync(schedules).ConfigureAwait(false);
		WorkflowScheduleQuery query = new()
		{
			IdPattern = idPattern.Length == 0 ? null : idPattern,
			WorkflowNamePattern = namePattern.Length == 0 ? null : namePattern,
		};

		IReadOnlyList<string> found = await QueryScheduleIdsAsync(schedules, query).ConfigureAwait(false);

		Assert.Equal(
			_listed
				.Where(listed => (query.IdPattern is null || WorkflowNamePatterns.IsAllowed([query.IdPattern], listed.Id))
					&& (query.WorkflowNamePattern is null || WorkflowNamePatterns.IsAllowed([query.WorkflowNamePattern], listed.WorkflowName)))
				.Select(listed => listed.Id)
				.Order(StringComparer.Ordinal),
			found);
	}

	/// <summary>A restricted query lists only the schedules of allowed workflow names, and pages after the restriction.</summary>
	/// <param name="patterns">The allowed patterns joined by <c>|</c>; an empty text is an empty list.</param>
	[Theory]
	[InlineData("Orders/*")]
	[InlineData("Orders/*|Billing/*")]
	[InlineData("Ledger%")]
	[InlineData("*")]
	[InlineData("")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task QuerySchedulesAsync_UnderAllowedNamePatterns_ListsOnlyAllowedNames(string patterns)
	{
		ArgumentNullException.ThrowIfNull(patterns);
		IWorkflowScheduleStore schedules = RequireScheduleStore();
		Assert.SkipWhen(Store is not IWorkflowNameFilteringStore, "The store does not declare IWorkflowNameFilteringStore, so it promises no name filtering.");
		await CreateListedSchedulesAsync(schedules).ConfigureAwait(false);
		string[] allowed = patterns.Length == 0 ? [] : patterns.Split('|');

		IReadOnlyList<string> found = await QueryScheduleIdsAsync(schedules, new WorkflowScheduleQuery { AllowedNamePatterns = allowed, PageSize = 2 }).ConfigureAwait(false);

		Assert.Equal(
			_listed.Where(listed => WorkflowNamePatterns.IsAllowed(allowed, listed.WorkflowName)).Select(listed => listed.Id).Order(StringComparer.Ordinal),
			found);
	}

	/// <summary>Paging lists every schedule once, in order, with no page larger than asked for.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task QuerySchedulesAsync_PagesThroughEveryScheduleOnce()
	{
		IWorkflowScheduleStore schedules = RequireScheduleStore();
		await CreateListedSchedulesAsync(schedules).ConfigureAwait(false);

		IReadOnlyList<string> found = await QueryScheduleIdsAsync(schedules, new WorkflowScheduleQuery { PageSize = 2 }).ConfigureAwait(false);

		Assert.Equal(_listed.Select(listed => listed.Id).Order(StringComparer.Ordinal), found);
	}

	/// <summary>The same id is another schedule in another hub, and neither hub lists, claims or deletes the other's.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Schedules_OfTwoHubs_AreApart()
	{
		IWorkflowScheduleStore schedules = RequireScheduleStore();
		CancellationToken ct = TestContext.Current.CancellationToken;
		IWorkflowStore otherStore = await factory.CreateStoreAsync($"conformance-{Guid.NewGuid():N}", ct).ConfigureAwait(false);
		try
		{
			await otherStore.CreateIfNotExistsAsync(ct).ConfigureAwait(false);
			await otherStore.StartAsync(ct).ConfigureAwait(false);
			IWorkflowScheduleStore others = (IWorkflowScheduleStore)otherStore;
			_ = await CreateScheduleAsync(others, BuildSchedule("nightly", "Billing/Charge"), ScheduleTime(TimeSpan.FromMinutes(-1))).ConfigureAwait(false);

			Assert.Null(await schedules.GetScheduleAsync("nightly", ct).ConfigureAwait(false));
			Assert.Empty(await QueryScheduleIdsAsync(schedules, new WorkflowScheduleQuery()).ConfigureAwait(false));
			Assert.Null(await schedules.TryClaimDueScheduleAsync(LeaseDuration, ct).ConfigureAwait(false));

			_ = await CreateScheduleAsync(schedules, BuildSchedule("nightly", "Orders/Ship"), nextDueAt: null).ConfigureAwait(false);
			Assert.True(await schedules.DeleteScheduleAsync("nightly", null, ct).ConfigureAwait(false));

			Assert.Equal("Billing/Charge", (await ReadScheduleAsync(others, "nightly").ConfigureAwait(false)).Definition.WorkflowName);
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

	/// <summary>Gets the store's schedule facet, or skips the test for a store without one.</summary>
	private IWorkflowScheduleStore RequireScheduleStore()
	{
		Assert.SkipWhen(Store is not IWorkflowScheduleStore, "The store does not implement IWorkflowScheduleStore.");
		return (IWorkflowScheduleStore)Store;
	}

	// Whole milliseconds, which every provider's timestamp type keeps, so that a time reads back equal.
	private static DateTime ScheduleTime(TimeSpan fromNow)
	{
		DateTime time = DateTime.UtcNow + fromNow;
		return time.AddTicks(-(time.Ticks % TimeSpan.TicksPerMillisecond));
	}

	private static WorkflowScheduleDefinition BuildSchedule(string id, string workflowName = "ConformanceTestWorkflow")
		=> new() { Id = id, WorkflowName = workflowName, Cron = "0 0 * * *" };

	private static Task<WorkflowSchedule> CreateScheduleAsync(IWorkflowScheduleStore schedules, WorkflowScheduleDefinition definition, DateTime? nextDueAt, string? actor = "conformance")
		=> schedules.CreateScheduleAsync(definition, nextDueAt, actor, TestContext.Current.CancellationToken);

	private static async Task<WorkflowSchedule> ReadScheduleAsync(IWorkflowScheduleStore schedules, string scheduleId)
	{
		WorkflowSchedule? schedule = await schedules.GetScheduleAsync(scheduleId, TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.NotNull(schedule);
		return schedule;
	}

	private static async Task CreateListedSchedulesAsync(IWorkflowScheduleStore schedules)
	{
		foreach ((string id, string workflowName) in _listed)
		{
			_ = await CreateScheduleAsync(schedules, BuildSchedule(id, workflowName), nextDueAt: null).ConfigureAwait(false);
		}
	}

	// Reads every page, and checks on the way that none is larger than the query asks for.
	private static async Task<IReadOnlyList<string>> QueryScheduleIdsAsync(IWorkflowScheduleStore schedules, WorkflowScheduleQuery query)
	{
		List<string> ids = [];
		string? continuationToken = null;
		int pages = 0;
		do
		{
			WorkflowScheduleQueryResult page = await schedules.QuerySchedulesAsync(
				query with { ContinuationToken = continuationToken }, TestContext.Current.CancellationToken).ConfigureAwait(false);
			Assert.True(page.Schedules.Count <= query.PageSize, $"A page holds {page.Schedules.Count} schedules, more than {query.PageSize}.");
			ids.AddRange(page.Schedules.Select(schedule => schedule.Definition.Id));
			continuationToken = page.ContinuationToken;
			Assert.True(++pages <= WorkflowScheduleLimits.MAX_SCHEDULES_PER_HUB, "The paging does not come to an end.");
		}
		while (continuationToken is not null);

		return ids;
	}

	private async Task<WorkflowScheduleClaim> ClaimScheduleAsync(IWorkflowScheduleStore schedules)
	{
		WorkflowScheduleClaim? claim = await schedules.TryClaimDueScheduleAsync(LeaseDuration, TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.NotNull(claim);
		return claim;
	}

	private static WorkflowScheduleRound BuildRound(WorkflowScheduleClaim claim, DateTime? nextDueAt) => new()
	{
		ScheduleId = claim.Schedule.Definition.Id,
		LockToken = claim.LockToken,
		NextDueAt = nextDueAt,
		NextActionAt = nextDueAt,
		LastDueAt = claim.Schedule.NextDueAt,
		BufferedDueAt = null,
		LastError = null,
	};

	// A schedule with a buffered due time, 2 missed and 3 skipped, which only a round can give it.
	private async Task CompleteBufferingRoundAsync(IWorkflowScheduleStore schedules, string scheduleId)
	{
		_ = await CreateScheduleAsync(schedules, BuildSchedule(scheduleId), ScheduleTime(TimeSpan.FromMinutes(-1))).ConfigureAwait(false);
		WorkflowScheduleClaim claim = await ClaimScheduleAsync(schedules).ConfigureAwait(false);
		DateTime buffered = ScheduleTime(TimeSpan.FromMinutes(-1));

		Assert.NotNull(await schedules.CompleteScheduleRoundAsync(
			BuildRound(claim, ScheduleTime(TimeSpan.FromHours(1))) with { BufferedDueAt = buffered, MissedIncrement = 2, SkippedIncrement = 3 },
			TestContext.Current.CancellationToken).ConfigureAwait(false));

		WorkflowSchedule after = await ReadScheduleAsync(schedules, scheduleId).ConfigureAwait(false);
		Assert.Equal(buffered, after.BufferedDueAt);
		Assert.Equal(2, after.MissedCount);
		Assert.Equal(3, after.SkippedCount);
	}

	// Tags are compared apart, because a record compares a dictionary by reference.
	private static void AssertDefinition(WorkflowScheduleDefinition expected, WorkflowScheduleDefinition actual)
	{
		Assert.Equal(expected with { Tags = null }, actual with { Tags = null });
		Assert.Equal(expected.Tags, actual.Tags);
	}
}
