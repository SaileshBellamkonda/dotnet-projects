// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Proves what the client does with schedules over a scripted store: what it refuses, which due times it computes, and which instances a trigger and a backfill ask the store to start.
/// </summary>
/// <remarks>
/// The clock of the client stands at 2026-03-10 12:00:05 UTC. Unless a test says otherwise the schedule runs every ten minutes, in UTC, and was created on 2026-03-01.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WorkflowScheduleClientTests
{
	private const string ID = "reports";

	private static readonly DateTime _now = At(12, 0, 5);

	private static readonly DateTime _created = new(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc);

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	[Fact]
	public async Task CreateScheduleAsync_StoresTheDefinitionWithItsFirstDueTimeAndTheActor()
	{
		ScriptedScheduleWorkflowStore store = new();

		WorkflowSchedule created = await Client(store).CreateScheduleAsync(Cron(), "alice", Ct);

		StoredWrite write = Assert.Single(store.Writes);
		Assert.Equal(new StoredWrite("create", At(12, 10), "alice"), write);
		Assert.Same(store.Schedules[ID], created);
	}

	// An interval without a start is first due an interval after the creation; a start is the first due time; after the end there is none.
	[Theory]
	[InlineData(false, false, 12, 10, 5)]
	[InlineData(true, false, 13, 0, 0)]
	[InlineData(false, true, null, null, null)]
	public async Task CreateScheduleAsync_ComputesTheFirstDueTimeFromTheClockOfTheClient(bool startsLater, bool ended, int? hour, int? minute, int? second)
	{
		ScriptedScheduleWorkflowStore store = new();
		WorkflowScheduleDefinition definition = Interval() with { StartAt = startsLater ? At(13, 0) : null, EndAt = ended ? At(11, 0) : null };

		_ = await Client(store).CreateScheduleAsync(definition, cancellationToken: Ct);

		Assert.Equal(hour is null ? null : At(hour.Value, minute!.Value, second!.Value), Assert.Single(store.Writes).NextDueAt);
	}

	[Fact]
	public async Task CreateAndUpdate_ADefinitionThatBreaksARule_StoreNothing()
	{
		ScriptedScheduleWorkflowStore store = Stored();
		WorkflowClient client = Client(store);
		WorkflowScheduleDefinition broken = Cron() with { Cron = "not a cron" };

		_ = await Assert.ThrowsAsync<ArgumentException>(() => client.CreateScheduleAsync(broken, cancellationToken: Ct));
		_ = await Assert.ThrowsAsync<ArgumentException>(() => client.UpdateScheduleAsync(broken, 3, cancellationToken: Ct));

		Assert.Empty(store.Writes);
	}

	// Either name would let a schedule call an entity or raise an event past a restriction on workflow names.
	[Theory]
	[InlineData("Workflow/EntityCall")]
	[InlineData("Workflow/EventRelay")]
	public async Task CreateAndUpdate_AReservedWorkflowName_AreRefused(string name)
	{
		ScriptedScheduleWorkflowStore store = Stored();
		WorkflowClient client = Client(store);
		WorkflowScheduleDefinition reserved = Cron() with { WorkflowName = name };

		ArgumentException create = await Assert.ThrowsAsync<ArgumentException>(() => client.CreateScheduleAsync(reserved, cancellationToken: Ct));
		ArgumentException update = await Assert.ThrowsAsync<ArgumentException>(() => client.UpdateScheduleAsync(reserved, 3, cancellationToken: Ct));

		Assert.Contains(name, create.Message, StringComparison.Ordinal);
		Assert.Contains(name, update.Message, StringComparison.Ordinal);
		Assert.Empty(store.Writes);
	}

	// Cleaning up on a schedule is an ordinary use. A name that only differs in case is another workflow.
	[Theory]
	[InlineData("CleanupWorkflow")]
	[InlineData("workflow/entitycall")]
	public async Task CreateScheduleAsync_AnyOtherName_IsAccepted(string name)
	{
		ScriptedScheduleWorkflowStore store = new();

		WorkflowSchedule created = await Client(store).CreateScheduleAsync(Cron() with { WorkflowName = name }, cancellationToken: Ct);

		Assert.Equal(name, created.Definition.WorkflowName);
	}

	[Fact]
	public async Task UpdateScheduleAsync_StoresTheDueTimeOfTheNewDefinitionAgainstTheGivenRevision()
	{
		ScriptedScheduleWorkflowStore store = Stored();

		WorkflowSchedule? updated = await Client(store).UpdateScheduleAsync(Cron() with { Cron = "0 * * * *" }, 3, "bob", Ct);

		Assert.NotNull(updated);
		Assert.Equal(new StoredWrite("update", At(13, 0), "bob", 3), Assert.Single(store.Writes));
	}

	[Fact]
	public async Task UpdateScheduleAsync_AnUnknownSchedule_ReturnsNullAndWritesNothing()
	{
		ScriptedScheduleWorkflowStore store = new();

		Assert.Null(await Client(store).UpdateScheduleAsync(Cron(), 1, cancellationToken: Ct));

		Assert.Empty(store.Writes);
	}

	// The stored due times of an interval without a start are three seconds off the creation time of the row. They are what the schedule runs by.
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task UpdateScheduleAsync_AnIntervalWithoutAStart_KeepsToTheStoredDueTimes(bool waitingForTheNext)
	{
		// A paused schedule has no next due time; the last one it acted on lies on the same grid.
		ScriptedScheduleWorkflowStore store = Stored(Interval(), schedule => schedule with
		{
			NextDueAt = waitingForTheNext ? At(12, 10, 2) : null,
			LastDueAt = At(12, 0, 2),
			Paused = !waitingForTheNext,
			CreatedAt = At(11, 49, 59),
		});

		_ = await Client(store).UpdateScheduleAsync(Interval() with { Note = "renamed" }, 3, cancellationToken: Ct);

		Assert.Equal(At(12, 10, 2), Assert.Single(store.Writes).NextDueAt);
	}

	[Fact]
	public async Task GetQueryAndDelete_AskTheStore()
	{
		ScriptedScheduleWorkflowStore store = Stored();
		WorkflowClient client = Client(store);
		WorkflowScheduleQuery query = new() { IdPattern = "rep*" };

		Assert.Same(store.Schedules[ID], await client.GetScheduleAsync(ID, Ct));
		Assert.Null(await client.GetScheduleAsync("other", Ct));
		Assert.Single((await client.QuerySchedulesAsync(query, Ct)).Schedules);
		Assert.Same(query, store.Query);
		Assert.True(await client.DeleteScheduleAsync(ID, cancellationToken: Ct));
		Assert.False(await client.DeleteScheduleAsync(ID, cancellationToken: Ct));
	}

	[Fact]
	public async Task PauseScheduleAsync_PausesWithoutADueTime()
	{
		ScriptedScheduleWorkflowStore store = Stored();

		WorkflowSchedule? paused = await Client(store).PauseScheduleAsync(ID, "carol", cancellationToken: Ct);

		Assert.True(paused?.Paused);
		Assert.Equal(new StoredWrite("pause", null, "carol"), Assert.Single(store.Writes));
		Assert.Null(await Client(store).PauseScheduleAsync("other", cancellationToken: Ct));
	}

	[Fact]
	public async Task ResumeScheduleAsync_ComputesTheDueTimeFromNow()
	{
		ScriptedScheduleWorkflowStore store = Stored(change: schedule => schedule with { Paused = true, NextDueAt = null, LastDueAt = At(9, 0) });

		WorkflowSchedule? resumed = await Client(store).ResumeScheduleAsync(ID, "carol", cancellationToken: Ct);

		Assert.False(resumed?.Paused);
		Assert.Equal(new StoredWrite("resume", At(12, 10), "carol", 3), Assert.Single(store.Writes));
	}

	// The next due time belongs to the definition it was computed from, so a resume that meets an update is computed again from the new one.
	[Fact]
	public async Task ResumeScheduleAsync_MeetingAnUpdate_ReadsAgainAndTriesOnce()
	{
		ScriptedScheduleWorkflowStore store = Stored(change: schedule => schedule with { Paused = true, NextDueAt = null });
		store.Conflicts = 1;
		store.InBetween = static schedule => schedule with { Revision = 4, Definition = schedule.Definition with { Cron = "0 * * * *" } };

		WorkflowSchedule? resumed = await Client(store).ResumeScheduleAsync(ID, "carol", cancellationToken: Ct);

		Assert.False(resumed?.Paused);
		Assert.Equal([new StoredWrite("resume", At(12, 10), "carol", 3), new StoredWrite("resume", At(13, 0), "carol", 4)], store.Writes);
	}

	[Fact]
	public async Task ResumeScheduleAsync_MeetingAnUpdateTwice_Refuses()
	{
		ScriptedScheduleWorkflowStore store = Stored(change: schedule => schedule with { Paused = true, NextDueAt = null });
		store.Conflicts = 2;

		_ = await Assert.ThrowsAsync<WorkflowScheduleRevisionConflictException>(() => Client(store).ResumeScheduleAsync(ID, cancellationToken: Ct));

		Assert.Equal(2, store.Writes.Count);
	}

	[Fact]
	public async Task ResumeScheduleAsync_ResumedByAnotherInBetween_ChangesNothingMore()
	{
		ScriptedScheduleWorkflowStore store = Stored(change: schedule => schedule with { Paused = true, NextDueAt = null });
		store.Conflicts = 1;
		store.InBetween = static schedule => schedule with { Revision = 4, Paused = false };

		WorkflowSchedule? resumed = await Client(store).ResumeScheduleAsync(ID, cancellationToken: Ct);

		Assert.Same(store.Schedules[ID], resumed);
		Assert.Single(store.Writes);
	}

	// Computing from now again would drop a due time that is about to start.
	[Fact]
	public async Task ResumeScheduleAsync_AScheduleThatIsNotPaused_ChangesNothing()
	{
		ScriptedScheduleWorkflowStore store = Stored();

		Assert.Same(store.Schedules[ID], await Client(store).ResumeScheduleAsync(ID, cancellationToken: Ct));
		Assert.Null(await Client(store).ResumeScheduleAsync("other", cancellationToken: Ct));

		Assert.Empty(store.Writes);
	}

	[Fact]
	public async Task TriggerScheduleAsync_WithARequestId_StartsTheInstanceOfThatRequest()
	{
		ScriptedScheduleWorkflowStore store = Stored(Cron() with { Tags = new Dictionary<string, string> { ["team"] = "ops" }, Input = "{}" });

		WorkflowScheduleStartResult? result = await Client(store).TriggerScheduleAsync(ID, "abc", cancellationToken: Ct);

		Assert.Equal(new WorkflowScheduleStartResult { InstanceId = "schedule:reports:manual-abc", Status = WorkflowScheduleStartStatus.Created }, result);
		CreateWorkflowRequest request = Assert.Single(store.Started);
		Assert.Equal("schedule:reports:manual-abc", request.InstanceId);
		Assert.Equal("Report", request.Name);
		Assert.Equal(_now, request.ExecutionCreatedAt);
		Assert.Empty(request.DedupeStatuses);
		Assert.Equal(ID, request.Tags?[WorkflowScheduleTags.SCHEDULE_ID]);
		Assert.Equal("2026-03-10T12:00:05Z", request.Tags?[WorkflowScheduleTags.SCHEDULE_DUE]);
		Assert.Equal("ops", request.Tags?["team"]);
	}

	[Fact]
	public async Task TriggerScheduleAsync_WithoutARequestId_UsesANewOneEachTime()
	{
		ScriptedScheduleWorkflowStore store = Stored(change: schedule => schedule with { Paused = true, NextDueAt = null });
		WorkflowClient client = Client(store);

		WorkflowScheduleStartResult? first = await client.TriggerScheduleAsync(ID, cancellationToken: Ct);
		WorkflowScheduleStartResult? second = await client.TriggerScheduleAsync(ID, cancellationToken: Ct);

		Assert.StartsWith("schedule:reports:manual-", first?.InstanceId, StringComparison.Ordinal);
		Assert.NotEqual(first?.InstanceId, second?.InstanceId);
	}

	[Theory]
	[InlineData(WorkflowScheduleStartStatus.AlreadyStarted)]
	[InlineData(WorkflowScheduleStartStatus.TakenByAnother)]
	public async Task TriggerScheduleAsync_ReturnsWhatTheStoreSaysBecameOfTheStart(WorkflowScheduleStartStatus status)
	{
		ScriptedScheduleWorkflowStore store = Stored();
		store.Status = status;

		Assert.Equal(status, (await Client(store).TriggerScheduleAsync(ID, "abc", cancellationToken: Ct))?.Status);
	}

	[Fact]
	public async Task TriggerScheduleAsync_AnUnknownScheduleOrABadRequestId_StartsNothing()
	{
		ScriptedScheduleWorkflowStore store = Stored();
		WorkflowClient client = Client(store);

		Assert.Null(await client.TriggerScheduleAsync("other", cancellationToken: Ct));
		_ = await Assert.ThrowsAsync<ArgumentException>(() => client.TriggerScheduleAsync(ID, "a:b", cancellationToken: Ct));

		Assert.Empty(store.Started);
	}

	[Fact]
	public async Task BackfillScheduleAsync_StartsTheDueTimesOfTheRangeWithTheIdsOfScheduledStarts()
	{
		ScriptedScheduleWorkflowStore store = Stored();

		IReadOnlyList<WorkflowScheduleStartResult>? results = await Client(store).BackfillScheduleAsync(ID, At(10, 0), At(10, 20), cancellationToken: Ct);

		string[] ids = [DueId(At(10, 0)), DueId(At(10, 10)), DueId(At(10, 20))];
		Assert.Equal(ids, results?.Select(static result => result.InstanceId));
		Assert.Equal(ids, store.Started.Select(static request => request.InstanceId));
		Assert.Equal("2026-03-10T10:10:00Z", store.Started[1].Tags?[WorkflowScheduleTags.SCHEDULE_DUE]);
		Assert.All(store.Started, request => Assert.Equal(_now, request.ExecutionCreatedAt));
		Assert.Empty(store.Writes);
	}

	// One hundred due times of ten minutes reach from 00:00 to 16:30 of the day before.
	[Fact]
	public async Task BackfillScheduleAsync_TakesOneHundredDueTimesAndNoMore()
	{
		ScriptedScheduleWorkflowStore store = Stored();
		WorkflowClient client = Client(store);
		DateTime from = At(0, 0).AddDays(-1);

		_ = await Assert.ThrowsAsync<ArgumentException>(() => client.BackfillScheduleAsync(ID, from, from.AddMinutes(10 * 100), cancellationToken: Ct));
		Assert.Empty(store.Started);

		Assert.Equal(100, (await client.BackfillScheduleAsync(ID, from, from.AddMinutes(10 * 99), cancellationToken: Ct))?.Count);
	}

	[Fact]
	public async Task BackfillScheduleAsync_ARangeThatIsNotInThePast_IsRefused()
	{
		ScriptedScheduleWorkflowStore store = Stored();
		WorkflowClient client = Client(store);

		_ = await Assert.ThrowsAsync<ArgumentException>(() => client.BackfillScheduleAsync(ID, At(11, 0), At(10, 0), cancellationToken: Ct));
		_ = await Assert.ThrowsAsync<ArgumentException>(() => client.BackfillScheduleAsync(ID, At(12, 0), At(12, 10), cancellationToken: Ct));
		_ = await Assert.ThrowsAsync<ArgumentException>(() => client.BackfillScheduleAsync(ID, new DateTime(2026, 3, 10, 9, 0, 0, DateTimeKind.Local), At(12, 0), cancellationToken: Ct));

		Assert.Empty(store.Started);
	}

	[Fact]
	public async Task BackfillScheduleAsync_ARangeWithoutDueTimesOrAnUnknownSchedule_StartsNothing()
	{
		ScriptedScheduleWorkflowStore store = Stored();
		WorkflowClient client = Client(store);

		Assert.Empty((await client.BackfillScheduleAsync(ID, At(10, 1), At(10, 9), cancellationToken: Ct))!);
		Assert.Null(await client.BackfillScheduleAsync("other", At(10, 0), At(11, 0), cancellationToken: Ct));

		Assert.Equal(0, store.StartCalls);
	}

	// The schedule was created at 11:30:01, so its first due time was 11:40:02 on the stored grid. Nothing before that ever was due.
	[Fact]
	public async Task BackfillScheduleAsync_AnIntervalWithoutAStart_UsesTheStoredGridFromTheCreationOn()
	{
		ScriptedScheduleWorkflowStore store = Stored(Interval(), schedule => schedule with { NextDueAt = At(12, 10, 2), CreatedAt = At(11, 30, 1) });

		IReadOnlyList<WorkflowScheduleStartResult>? results = await Client(store).BackfillScheduleAsync(ID, At(9, 0), _now, cancellationToken: Ct);

		Assert.Equal([DueId(At(11, 40, 2)), DueId(At(11, 50, 2)), DueId(At(12, 0, 2))], results?.Select(static result => result.InstanceId));
	}

	// A caller that decided from the revision it read acts on that revision or not at all.
	[Theory]
	[InlineData("delete")]
	[InlineData("pause")]
	[InlineData("resume")]
	[InlineData("trigger")]
	[InlineData("backfill")]
	[InlineData("preview")]
	public async Task AnExpectedRevision_ThatTheScheduleIsNotAt_Refuses_AndChangesNothing(string operation)
	{
		ScriptedScheduleWorkflowStore store = Stored(change: schedule => schedule with { Paused = operation == "resume" });
		WorkflowSchedule before = store.Schedules[ID];

		_ = await Assert.ThrowsAsync<WorkflowScheduleRevisionConflictException>(() => Act(Client(store), operation, expectedRevision: 2));

		Assert.Same(before, store.Schedules[ID]);
		Assert.Empty(store.Started);
	}

	[Theory]
	[InlineData("delete")]
	[InlineData("pause")]
	[InlineData("resume")]
	[InlineData("trigger")]
	[InlineData("backfill")]
	[InlineData("preview")]
	public async Task AnExpectedRevision_ThatTheScheduleIsAt_IsAccepted(string operation)
	{
		ScriptedScheduleWorkflowStore store = Stored(change: schedule => schedule with { Paused = operation == "resume" });

		await Act(Client(store), operation, expectedRevision: 3);

		Assert.Equal(operation is "trigger" or "backfill" ? 1 : 0, store.StartCalls);
	}

	// A change between the read of the definition and the start: the starts built from the old one are not made.
	[Theory]
	[InlineData("trigger")]
	[InlineData("backfill")]
	public async Task AStart_MeetingAnUpdate_ReadsAgainAndStartsTheNewDefinition(string operation)
	{
		ScriptedScheduleWorkflowStore store = Stored();
		store.Conflicts = 1;
		store.InBetween = static schedule => schedule with { Revision = 4, Definition = schedule.Definition with { WorkflowName = "Summary" } };

		await Act(Client(store), operation, expectedRevision: null);

		Assert.Equal("Summary", Assert.Single(store.Started).Name);
		Assert.Equal(2, store.StartCalls);
	}

	[Theory]
	[InlineData("trigger")]
	[InlineData("backfill")]
	public async Task AStart_AtAnExpectedRevision_MeetingAnUpdate_Refuses_AndStartsNothing(string operation)
	{
		ScriptedScheduleWorkflowStore store = Stored();
		store.Conflicts = 1;

		_ = await Assert.ThrowsAsync<WorkflowScheduleRevisionConflictException>(() => Act(Client(store), operation, expectedRevision: 3));

		Assert.Empty(store.Started);
		Assert.Equal(1, store.StartCalls);
	}

	[Theory]
	[InlineData("trigger")]
	[InlineData("backfill")]
	public async Task AStart_MeetingAnUpdateTwice_Refuses_AndStartsNothing(string operation)
	{
		ScriptedScheduleWorkflowStore store = Stored();
		store.Conflicts = 2;

		_ = await Assert.ThrowsAsync<WorkflowScheduleRevisionConflictException>(() => Act(Client(store), operation, expectedRevision: null));

		Assert.Empty(store.Started);
		Assert.Equal(2, store.StartCalls);
	}

	[Fact]
	public async Task AStart_OfAScheduleDeletedInBetween_StartsNothing()
	{
		ScriptedScheduleWorkflowStore store = Stored();
		store.DeletedInBetween = true;
		WorkflowClient client = Client(store);

		Assert.Null(await client.TriggerScheduleAsync(ID, "abc", cancellationToken: Ct));
		store.Schedules[ID] = Schedule(Cron());
		Assert.Null(await client.BackfillScheduleAsync(ID, At(10, 0), At(10, 0), cancellationToken: Ct));

		Assert.Empty(store.Started);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task PreviewScheduleAsync_GivesTheNextDueTimesFromNow(bool paused)
	{
		ScriptedScheduleWorkflowStore store = Stored(change: schedule => paused ? schedule with { Paused = true, NextDueAt = null } : schedule);

		IReadOnlyList<DateTime>? times = await Client(store).PreviewScheduleAsync(ID, 3, cancellationToken: Ct);

		Assert.Equal([At(12, 10), At(12, 20), At(12, 30)], times);
		Assert.Null(await Client(store).PreviewScheduleAsync("other", 3, cancellationToken: Ct));
		Assert.Empty(store.Writes);
	}

	[Fact]
	public async Task PreviewScheduleAsync_AnIntervalWithoutAStart_UsesTheStoredGrid()
	{
		ScriptedScheduleWorkflowStore store = Stored(Interval(), schedule => schedule with { NextDueAt = At(12, 10, 2), CreatedAt = At(11, 30, 1) });

		Assert.Equal([At(12, 10, 2), At(12, 20, 2)], await Client(store).PreviewScheduleAsync(ID, 2, cancellationToken: Ct));
	}

	[Fact]
	public void PreviewSchedule_GivesTheDueTimesOfADefinitionThatIsNotStored()
	{
		ScriptedScheduleWorkflowStore store = new();
		WorkflowClient client = Client(store);

		Assert.Equal([At(12, 10), At(12, 20)], client.PreviewSchedule(Cron(), 2));
		Assert.Equal([At(12, 10, 5), At(12, 20, 5)], client.PreviewSchedule(Interval(), 2));
		Assert.Equal([At(12, 10)], client.PreviewSchedule(Cron() with { EndAt = At(12, 15) }, 5));
		_ = Assert.Throws<ArgumentException>(() => client.PreviewSchedule(Cron() with { TimeZoneId = "Nowhere/Town" }, 2));
	}

	[Theory]
	[InlineData(0)]
	[InlineData(101)]
	public async Task Preview_ACountOutOfRange_IsRefused(int count)
	{
		WorkflowClient client = Client(Stored());

		_ = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(nameof(count), () => client.PreviewScheduleAsync(ID, count, cancellationToken: Ct));
		_ = Assert.Throws<ArgumentOutOfRangeException>(nameof(count), () => client.PreviewSchedule(Cron(), count));
	}

	[Fact]
	public async Task EveryMemberThatNeedsTheStore_OverAStoreWithoutSchedules_Throws()
	{
		WorkflowClient client = Client(new ScriptedWorkflowStore());
		Func<Task>[] calls =
		[
			() => client.CreateScheduleAsync(Cron(), cancellationToken: Ct),
			() => client.GetScheduleAsync(ID, Ct),
			() => client.QuerySchedulesAsync(new WorkflowScheduleQuery(), Ct),
			() => client.UpdateScheduleAsync(Cron(), 1, cancellationToken: Ct),
			() => client.DeleteScheduleAsync(ID, cancellationToken: Ct),
			() => client.PauseScheduleAsync(ID, cancellationToken: Ct),
			() => client.ResumeScheduleAsync(ID, cancellationToken: Ct),
			() => client.TriggerScheduleAsync(ID, cancellationToken: Ct),
			() => client.BackfillScheduleAsync(ID, At(10, 0), At(11, 0), cancellationToken: Ct),
			() => client.PreviewScheduleAsync(ID, 1, cancellationToken: Ct),
		];

		foreach (Func<Task> call in calls)
		{
			WorkflowStoreConfigurationException refused = await Assert.ThrowsAsync<WorkflowStoreConfigurationException>(call);
			Assert.Contains(nameof(IWorkflowScheduleStore), refused.Message, StringComparison.Ordinal);
		}
	}

	[Fact]
	public void AddWorkflowClient_RegistersTheScheduleClientAsTheSameInstance()
	{
		ServiceCollection services = new();
		_ = services.AddSingleton<IWorkflowStore>(new ScriptedWorkflowStore()).AddWorkflowClient();
		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Same(provider.GetRequiredService<WorkflowClient>(), provider.GetService<IWorkflowScheduleClient>());
	}

	private static Task Act(WorkflowClient client, string operation, long? expectedRevision) => operation switch
	{
		"delete" => client.DeleteScheduleAsync(ID, expectedRevision, Ct),
		"pause" => client.PauseScheduleAsync(ID, "carol", expectedRevision, Ct),
		"resume" => client.ResumeScheduleAsync(ID, "carol", expectedRevision, Ct),
		"trigger" => client.TriggerScheduleAsync(ID, "abc", expectedRevision, Ct),
		"backfill" => client.BackfillScheduleAsync(ID, At(10, 0), At(10, 0), expectedRevision, Ct),
		_ => client.PreviewScheduleAsync(ID, 1, expectedRevision, Ct),
	};

	private static DateTime At(int hour, int minute, int second = 0) => new(2026, 3, 10, hour, minute, second, DateTimeKind.Utc);

	private static string DueId(DateTime dueAt) => WorkflowScheduleInstanceId.ForDueTime(ID, dueAt);

	private static WorkflowClient Client(IWorkflowStore store) => new(store) { TimeProvider = new FixedTimeProvider(_now) };

	private static WorkflowScheduleDefinition Cron() => new() { Id = ID, WorkflowName = "Report", Cron = "*/10 * * * *" };

	private static WorkflowScheduleDefinition Interval() => Cron() with { Cron = null, Interval = TimeSpan.FromMinutes(10) };

	private static ScriptedScheduleWorkflowStore Stored(WorkflowScheduleDefinition? definition = null, Func<WorkflowSchedule, WorkflowSchedule>? change = null)
	{
		WorkflowSchedule schedule = Schedule(definition ?? Cron()) with { NextDueAt = At(12, 10) };
		ScriptedScheduleWorkflowStore store = new();
		store.Schedules[ID] = change?.Invoke(schedule) ?? schedule;
		return store;
	}

	private static WorkflowSchedule Schedule(WorkflowScheduleDefinition definition)
		=> new() { Definition = definition, Revision = 3, CreatedAt = _created, UpdatedAt = _created };

	/// <summary>One change the client asked the store to make.</summary>
	private sealed record StoredWrite(string Operation, DateTime? NextDueAt, string? Actor, long? Revision = null);

	private sealed class FixedTimeProvider(DateTime now) : TimeProvider
	{
		public override DateTimeOffset GetUtcNow() => new(now);
	}

	/// <summary>A <see cref="ScriptedWorkflowStore"/> that records what it is asked to do with schedules and answers from a dictionary.</summary>
	private sealed class ScriptedScheduleWorkflowStore : ScriptedWorkflowStore, IWorkflowScheduleStore
	{
		public Dictionary<string, WorkflowSchedule> Schedules { get; } = new(StringComparer.Ordinal);

		public List<StoredWrite> Writes { get; } = [];

		public List<CreateWorkflowRequest> Started { get; } = [];

		public int StartCalls { get; private set; }

		public WorkflowScheduleStartStatus Status { get; set; } = WorkflowScheduleStartStatus.Created;

		public WorkflowScheduleQuery? Query { get; private set; }

		public Task<WorkflowSchedule> CreateScheduleAsync(WorkflowScheduleDefinition definition, DateTime? nextDueAt, string? actor, CancellationToken cancellationToken = default)
		{
			Writes.Add(new StoredWrite("create", nextDueAt, actor));
			return Task.FromResult(Schedules[definition.Id] = Schedule(definition) with { NextDueAt = nextDueAt });
		}

		public Task<WorkflowSchedule?> GetScheduleAsync(string scheduleId, CancellationToken cancellationToken = default)
			=> Task.FromResult(Schedules.GetValueOrDefault(scheduleId));

		public Task<WorkflowScheduleQueryResult> QuerySchedulesAsync(WorkflowScheduleQuery query, CancellationToken cancellationToken = default)
		{
			Query = query;
			return Task.FromResult(new WorkflowScheduleQueryResult { Schedules = [.. Schedules.Values] });
		}

		public Task<WorkflowSchedule?> UpdateScheduleAsync(WorkflowScheduleDefinition definition, long expectedRevision, DateTime? nextDueAt, string? actor, CancellationToken cancellationToken = default)
		{
			Writes.Add(new StoredWrite("update", nextDueAt, actor, expectedRevision));
			return Task.FromResult<WorkflowSchedule?>(Schedules[definition.Id] with { Definition = definition, NextDueAt = nextDueAt });
		}

		/// <summary>Gets or sets how many of the next changes meet an update made in between.</summary>
		public int Conflicts { get; set; }

		/// <summary>Gets or sets a value indicating whether a start finds the schedule deleted since it was read.</summary>
		public bool DeletedInBetween { get; set; }

		/// <summary>Gets or sets what the update in between left.</summary>
		public Func<WorkflowSchedule, WorkflowSchedule> InBetween { get; set; } = static schedule => schedule with { Revision = schedule.Revision + 1 };

		public Task<WorkflowSchedule?> SetSchedulePausedAsync(string scheduleId, bool paused, DateTime? nextDueAt, long? expectedRevision, string? actor, CancellationToken cancellationToken = default)
		{
			Writes.Add(new StoredWrite(paused ? "pause" : "resume", nextDueAt, actor, expectedRevision));
			if (Conflicts > 0)
			{
				Conflicts--;
				Schedules[scheduleId] = InBetween(Schedules[scheduleId]);
				throw new WorkflowScheduleRevisionConflictException("The schedule was changed.");
			}

			if (Schedules.TryGetValue(scheduleId, out WorkflowSchedule? stored))
			{
				CheckRevision(stored, expectedRevision);
			}

			return Task.FromResult(Schedules.TryGetValue(scheduleId, out WorkflowSchedule? schedule) ? schedule with { Paused = paused, NextDueAt = nextDueAt } : null);
		}

		public Task<bool> DeleteScheduleAsync(string scheduleId, long? expectedRevision, CancellationToken cancellationToken = default)
		{
			if (Schedules.TryGetValue(scheduleId, out WorkflowSchedule? schedule))
			{
				CheckRevision(schedule, expectedRevision);
			}

			return Task.FromResult(Schedules.Remove(scheduleId));
		}

		public Task<WorkflowScheduleClaim?> TryClaimDueScheduleAsync(TimeSpan leaseDuration, CancellationToken cancellationToken = default)
			=> throw new NotSupportedException();

		public Task<IReadOnlyDictionary<string, WorkflowScheduleStartStatus>?> CompleteScheduleRoundAsync(WorkflowScheduleRound round, CancellationToken cancellationToken = default)
			=> throw new NotSupportedException();

		public Task<IReadOnlyDictionary<string, WorkflowScheduleStartStatus>?> StartScheduledAsync(string scheduleId, long expectedRevision, IReadOnlyList<CreateWorkflowRequest> requests, CancellationToken cancellationToken = default)
		{
			Assert.Equal(ID, scheduleId);
			StartCalls++;
			if (DeletedInBetween)
			{
				_ = Schedules.Remove(scheduleId);
			}

			if (Conflicts > 0)
			{
				Conflicts--;
				Schedules[scheduleId] = InBetween(Schedules[scheduleId]);
			}

			if (!Schedules.TryGetValue(scheduleId, out WorkflowSchedule? schedule))
			{
				return Task.FromResult<IReadOnlyDictionary<string, WorkflowScheduleStartStatus>?>(null);
			}

			CheckRevision(schedule, expectedRevision);
			Started.AddRange(requests);
			return Task.FromResult<IReadOnlyDictionary<string, WorkflowScheduleStartStatus>?>(requests.ToDictionary(static request => request.InstanceId, _ => Status, StringComparer.Ordinal));
		}

		private static void CheckRevision(WorkflowSchedule schedule, long? expectedRevision)
		{
			if (expectedRevision is not null && expectedRevision != schedule.Revision)
			{
				throw new WorkflowScheduleRevisionConflictException("The schedule was changed.");
			}
		}
	}
}
