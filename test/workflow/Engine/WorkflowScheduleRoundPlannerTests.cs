// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Proves what a round of the scheduler does with a claimed schedule: which due times start, which are skipped or missed under each overlap policy and catch-up window, what waits, and when the schedule is
/// looked at again.
/// </summary>
/// <remarks>
/// The planner reads no clock: every test states the time of the claim. Unless a test says otherwise the schedule runs every ten minutes, in UTC, with a catch-up window of one hour.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WorkflowScheduleRoundPlannerTests
{
	private const string EVERY_TEN_MINUTES = "*/10 * * * *";

	private const string ID = "reports";

	private const int MAX_STARTS = 10;

	// The overlap policies under which a round acts on the latest due time only.
	public static TheoryData<WorkflowScheduleOverlapPolicy> LatestOnlyPolicies { get; } =
		[WorkflowScheduleOverlapPolicy.Skip, WorkflowScheduleOverlapPolicy.BufferOne, WorkflowScheduleOverlapPolicy.TerminateRunning];

	public static TheoryData<WorkflowScheduleOverlapPolicy> AllPolicies { get; } =
		[WorkflowScheduleOverlapPolicy.Skip, WorkflowScheduleOverlapPolicy.BufferOne, WorkflowScheduleOverlapPolicy.AllowAll, WorkflowScheduleOverlapPolicy.TerminateRunning];

	[Theory]
	[MemberData(nameof(AllPolicies))]
	public void Plan_OneDueTimeAndNothingRunning_StartsItAndMovesOn(WorkflowScheduleOverlapPolicy overlap)
	{
		WorkflowScheduleRound round = Plan(Claim(overlap, nextDueAt: At(12, 0), now: At(12, 0, 5)));

		Assert.Equal([DueId(At(12, 0))], Started(round));
		Assert.Empty(round.Terminations);
		Assert.Equal(At(12, 10), round.NextDueAt);
		Assert.Equal(At(12, 10), round.NextActionAt);
		Assert.Equal(At(12, 0), round.LastDueAt);
		Assert.Null(round.BufferedDueAt);
		Assert.Equal(0, round.MissedIncrement);
		Assert.Equal(0, round.SkippedIncrement);
		Assert.Null(round.LastError);
		Assert.Equal(ID, round.ScheduleId);
		Assert.Equal("token-1", round.LockToken);
	}

	// The start is what a start through the client would send for the same workflow, with the two tags of a schedule added.
	[Fact]
	public void Plan_AStart_CarriesTheDefinitionAndTheTagsOfTheSchedule()
	{
		const string INPUT = """ { "region" : "north" } """;
		WorkflowScheduleDefinition definition = Cron() with { WorkflowVersion = "V2", Input = INPUT, Tags = new Dictionary<string, string> { ["team"] = "ops" }, IsHidden = true };

		WorkflowScheduleRound round = Plan(Claim(definition, nextDueAt: At(12, 0), now: At(12, 0, 5)));

		CreateWorkflowRequest request = Assert.Single(round.Starts);
		Assert.Equal(DueId(At(12, 0)), request.InstanceId);
		Assert.False(string.IsNullOrEmpty(request.ExecutionId));
		Assert.Equal(At(12, 0, 5), request.ExecutionCreatedAt);
		Assert.Equal("Report", request.Name);
		Assert.Equal("V2", request.Version);
		Assert.True(request.IsHidden);
		Assert.Null(request.ScheduledStartTime);
		// A scheduled start never replaces an instance: the store decides whether an existing one is its own.
		Assert.Empty(request.DedupeStatuses);
		Dictionary<string, string> tags = new() { ["team"] = "ops", [WorkflowScheduleTags.SCHEDULE_ID] = ID, [WorkflowScheduleTags.SCHEDULE_DUE] = "2026-03-10T12:00:00Z" };
		Assert.Equal(tags, request.Tags);
		ExecutionStartedRecord started = Assert.IsType<ExecutionStartedRecord>(Message(request.StartMessagePayload).Event);
		Assert.Equal(INPUT, started.Input);
		Assert.Equal(tags, started.Tags);
		Assert.Equal(request.ExecutionId, started.Instance?.ExecutionId);
		Assert.Equal(At(12, 0, 5), started.Timestamp);
	}

	[Fact]
	public void Plan_ADefinitionWithoutVersionAndTags_StartsTheUnversionedWorkflowWithTheScheduleTags()
	{
		CreateWorkflowRequest request = Assert.Single(Plan(Claim(WorkflowScheduleOverlapPolicy.Skip, nextDueAt: At(12, 0), now: At(12, 0, 5))).Starts);

		Assert.Equal(string.Empty, request.Version);
		Assert.False(request.IsHidden);
		Assert.NotNull(request.Tags);
		Assert.Equal([WorkflowScheduleTags.SCHEDULE_DUE, WorkflowScheduleTags.SCHEDULE_ID], request.Tags.Keys.Order(StringComparer.Ordinal));
	}

	[Fact]
	public void Plan_SkipWhileAnInstanceRuns_StartsNothingAndCountsTheSkip()
	{
		WorkflowScheduleRound round = Plan(Claim(WorkflowScheduleOverlapPolicy.Skip, nextDueAt: At(12, 0), now: At(12, 0, 5), running: ["earlier"]));

		Assert.Empty(round.Starts);
		Assert.Empty(round.Terminations);
		Assert.Equal(1, round.SkippedIncrement);
		Assert.Equal(0, round.MissedIncrement);
		Assert.Equal(At(12, 0), round.LastDueAt);
		Assert.Equal(At(12, 10), round.NextDueAt);
		Assert.Equal(At(12, 10), round.NextActionAt);
		Assert.Null(round.BufferedDueAt);
	}

	[Fact]
	public void Plan_BufferOneWhileAnInstanceRuns_KeepsTheDueTimeAndLooksAgainSoon()
	{
		WorkflowScheduleRound round = Plan(Claim(WorkflowScheduleOverlapPolicy.BufferOne, nextDueAt: At(12, 0), now: At(12, 0, 5), running: ["earlier"]));

		Assert.Empty(round.Starts);
		Assert.Equal(At(12, 0), round.BufferedDueAt);
		Assert.Equal(At(12, 0), round.LastDueAt);
		Assert.Equal(At(12, 10), round.NextDueAt);
		Assert.Equal(At(12, 0, 15), round.NextActionAt);
		Assert.Equal(0, round.SkippedIncrement);
	}

	[Fact]
	public void Plan_AllowAllWhileAnInstanceRuns_Starts()
	{
		WorkflowScheduleRound round = Plan(Claim(WorkflowScheduleOverlapPolicy.AllowAll, nextDueAt: At(12, 0), now: At(12, 0, 5), running: ["earlier"]));

		Assert.Equal([DueId(At(12, 0))], Started(round));
		Assert.Empty(round.Terminations);
		Assert.Equal(0, round.SkippedIncrement);
	}

	// Each message is the one a terminate through the client sends, stamped with the time of the claim.
	[Fact]
	public void Plan_TerminateRunningWithRunningInstances_TerminatesEachAndStartsInTheSameRound()
	{
		WorkflowScheduleRound round = Plan(Claim(WorkflowScheduleOverlapPolicy.TerminateRunning, nextDueAt: At(12, 0), now: At(12, 0, 5), running: ["first", "second"]));

		Assert.Equal([DueId(At(12, 0))], Started(round));
		Assert.Equal(["first", "second"], round.Terminations.Select(static message => message.TargetInstanceId));
		Assert.All(round.Terminations, message =>
		{
			Assert.Null(message.TargetInstanceBootstrap);
			Assert.False(message.RevivesTerminalInstance);
			Assert.False(message.RevivesForRerun);
			WorkflowMessage sent = Message(message.Payload);
			Assert.Equal(message.TargetInstanceId, sent.Instance.InstanceId);
			Assert.Null(sent.Instance.ExecutionId);
			ExecutionTerminatedRecord terminated = Assert.IsType<ExecutionTerminatedRecord>(sent.Event);
			Assert.Contains(ID, terminated.Input, StringComparison.Ordinal);
			Assert.Equal(At(12, 0, 5), terminated.Timestamp);
		});
		Assert.Equal(0, round.SkippedIncrement);
	}

	// The planner cannot know whether the store will create the start, and the store ends nothing when it does not. An instance that already holds the id of the start makes it one of those cases.
	[Fact]
	public void Plan_TerminateRunningWhenTheStartedIdAlreadyRuns_StillNamesEveryRunningInstance()
	{
		WorkflowScheduleRound round = Plan(Claim(WorkflowScheduleOverlapPolicy.TerminateRunning, nextDueAt: At(12, 0), now: At(12, 0, 5), running: ["first", DueId(At(12, 0))]));

		Assert.Equal(["first", DueId(At(12, 0))], round.Terminations.Select(static message => message.TargetInstanceId));
	}

	[Theory]
	[MemberData(nameof(LatestOnlyPolicies))]
	public void Plan_SeveralDueTimesInsideTheWindow_ActsOnTheLatestAndSkipsTheRest(WorkflowScheduleOverlapPolicy overlap)
	{
		WorkflowScheduleRound round = Plan(Claim(overlap, nextDueAt: At(11, 30), now: At(12, 0, 5)));

		Assert.Equal([DueId(At(12, 0))], Started(round));
		Assert.Equal(3, round.SkippedIncrement);
		Assert.Equal(0, round.MissedIncrement);
		Assert.Equal(At(12, 0), round.LastDueAt);
		Assert.Equal(At(12, 10), round.NextDueAt);
	}

	[Fact]
	public void Plan_AllowAllWithSeveralDueTimesInsideTheWindow_StartsEachOldestFirst()
	{
		WorkflowScheduleRound round = Plan(Claim(WorkflowScheduleOverlapPolicy.AllowAll, nextDueAt: At(11, 30), now: At(12, 0, 5)));

		Assert.Equal([DueId(At(11, 30)), DueId(At(11, 40)), DueId(At(11, 50)), DueId(At(12, 0))], Started(round));
		Assert.Equal(0, round.SkippedIncrement);
		Assert.Equal(At(12, 0), round.LastDueAt);
		Assert.Equal(At(12, 10), round.NextDueAt);
	}

	// Skip with a running instance takes every due time of the window off the schedule; BufferOne keeps only the latest.
	[Theory]
	[InlineData(WorkflowScheduleOverlapPolicy.Skip, 4)]
	[InlineData(WorkflowScheduleOverlapPolicy.BufferOne, 3)]
	public void Plan_SeveralDueTimesWhileAnInstanceRuns_CountsThoseThatWillNeverStart(WorkflowScheduleOverlapPolicy overlap, int skipped)
	{
		WorkflowScheduleRound round = Plan(Claim(overlap, nextDueAt: At(11, 30), now: At(12, 0, 5), running: ["earlier"]));

		Assert.Empty(round.Starts);
		Assert.Equal(skipped, round.SkippedIncrement);
		Assert.Equal(At(12, 0), round.LastDueAt);
	}

	// From 10:00 to 11:30 are ten due times older than 11:30:05, the start of a window of half an hour.
	[Theory]
	[MemberData(nameof(LatestOnlyPolicies))]
	public void Plan_DueTimesOlderThanTheWindow_CountsThemAsMissed(WorkflowScheduleOverlapPolicy overlap)
	{
		WorkflowScheduleRound round = Plan(Claim(overlap, nextDueAt: At(10, 0), now: At(12, 0, 5), window: TimeSpan.FromMinutes(30)));

		Assert.Equal([DueId(At(12, 0))], Started(round));
		Assert.Equal(10, round.MissedIncrement);
		Assert.Equal(2, round.SkippedIncrement);
		Assert.Equal(At(12, 10), round.NextDueAt);
	}

	[Fact]
	public void Plan_AllowAllWithDueTimesOlderThanTheWindow_StartsOnlyThoseInside()
	{
		WorkflowScheduleRound round = Plan(Claim(WorkflowScheduleOverlapPolicy.AllowAll, nextDueAt: At(10, 0), now: At(12, 0, 5), window: TimeSpan.FromMinutes(30)));

		Assert.Equal([DueId(At(11, 40)), DueId(At(11, 50)), DueId(At(12, 0))], Started(round));
		Assert.Equal(10, round.MissedIncrement);
		Assert.Equal(0, round.SkippedIncrement);
	}

	[Fact]
	public void Plan_ADueTimeExactlyAsOldAsTheWindow_IsStillInside()
	{
		WorkflowScheduleRound round = Plan(Claim(WorkflowScheduleOverlapPolicy.AllowAll, nextDueAt: At(11, 0), now: At(12, 0)));

		Assert.Equal(7, round.Starts.Count);
		Assert.Equal(DueId(At(11, 0)), round.Starts[0].InstanceId);
		Assert.Equal(0, round.MissedIncrement);
	}

	// A missed due time was not acted on, so the latest due time acted on stays where it was.
	[Theory]
	[MemberData(nameof(AllPolicies))]
	public void Plan_EveryDueTimeOlderThanTheWindow_StartsNothing(WorkflowScheduleOverlapPolicy overlap)
	{
		WorkflowScheduleDefinition hourly = Cron("0 * * * *", overlap) with { CatchUpWindow = TimeSpan.FromMinutes(1) };

		WorkflowScheduleRound round = Plan(Claim(hourly, nextDueAt: At(12, 0), now: At(12, 30), lastDueAt: At(11, 0)));

		Assert.Empty(round.Starts);
		Assert.Equal(1, round.MissedIncrement);
		Assert.Equal(0, round.SkippedIncrement);
		Assert.Equal(At(11, 0), round.LastDueAt);
		Assert.Equal(At(13, 0), round.NextDueAt);
		Assert.Equal(At(13, 0), round.NextActionAt);
	}

	[Fact]
	public void Plan_AllowAllWithMoreDueTimesThanARoundStarts_CarriesTheRestOver()
	{
		WorkflowScheduleRound first = Plan(Claim(WorkflowScheduleOverlapPolicy.AllowAll, nextDueAt: At(11, 30), now: At(12, 0, 5)), maxStartsPerRound: 2);

		Assert.Equal([DueId(At(11, 30)), DueId(At(11, 40))], Started(first));
		Assert.Equal(At(11, 40), first.LastDueAt);
		Assert.Equal(At(11, 50), first.NextDueAt);
		// In the past, so the schedule is claimed again at once.
		Assert.Equal(At(11, 50), first.NextActionAt);

		WorkflowScheduleRound second = Plan(Claim(WorkflowScheduleOverlapPolicy.AllowAll, nextDueAt: first.NextDueAt, now: At(12, 0, 6), lastDueAt: first.LastDueAt), maxStartsPerRound: 2);

		Assert.Equal([DueId(At(11, 50)), DueId(At(12, 0))], Started(second));
		Assert.Equal(At(12, 10), second.NextDueAt);
		Assert.Equal(0, first.SkippedIncrement + second.SkippedIncrement);
	}

	[Theory]
	[InlineData(12, 0, 15, 12, 0, 25)]
	// The next due time comes before the ten seconds have passed.
	[InlineData(12, 9, 55, 12, 10, 0)]
	public void Plan_BufferOneStillRunningAtTheRecheck_KeepsWaiting(int hour, int minute, int second, int actionHour, int actionMinute, int actionSecond)
	{
		WorkflowScheduleRound round = Plan(Claim(
			WorkflowScheduleOverlapPolicy.BufferOne, nextDueAt: At(12, 10), now: At(hour, minute, second), running: ["earlier"], bufferedDueAt: At(12, 0), lastDueAt: At(12, 0)));

		Assert.Empty(round.Starts);
		Assert.Equal(At(12, 0), round.BufferedDueAt);
		Assert.Equal(At(12, 10), round.NextDueAt);
		Assert.Equal(At(actionHour, actionMinute, actionSecond), round.NextActionAt);
		Assert.Equal(At(12, 0), round.LastDueAt);
		Assert.Equal(0, round.SkippedIncrement);
	}

	[Fact]
	public void Plan_BufferOneAfterTheRunEnded_StartsTheWaitingDueTime()
	{
		WorkflowScheduleRound round = Plan(Claim(WorkflowScheduleOverlapPolicy.BufferOne, nextDueAt: At(12, 10), now: At(12, 0, 25), bufferedDueAt: At(12, 0), lastDueAt: At(12, 0)));

		Assert.Equal([DueId(At(12, 0))], Started(round));
		Assert.Null(round.BufferedDueAt);
		Assert.Equal(At(12, 10), round.NextDueAt);
		Assert.Equal(At(12, 10), round.NextActionAt);
		Assert.Equal(At(12, 0), round.LastDueAt);
		Assert.Equal(0, round.SkippedIncrement);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void Plan_BufferOneWithANewerDueTime_LetsItTakeTheWaitingPlace(bool stillRunning)
	{
		WorkflowScheduleRound round = Plan(Claim(
			WorkflowScheduleOverlapPolicy.BufferOne, nextDueAt: At(12, 10), now: At(12, 10, 1), running: stillRunning ? ["earlier"] : [], bufferedDueAt: At(12, 0), lastDueAt: At(12, 0)));

		Assert.Equal(stillRunning ? [] : [DueId(At(12, 10))], Started(round));
		Assert.Equal(stillRunning ? At(12, 10) : null, round.BufferedDueAt);
		// The one that waited will not start.
		Assert.Equal(1, round.SkippedIncrement);
		Assert.Equal(At(12, 10), round.LastDueAt);
		Assert.Equal(At(12, 20), round.NextDueAt);
	}

	// The window judges due times that nobody took yet. One that waits for a run was taken in time, so a long run does not turn it into a miss.
	[Fact]
	public void Plan_BufferOneWaitingLongerThanTheWindow_StillStartsIt()
	{
		WorkflowScheduleDefinition ended = Cron(overlap: WorkflowScheduleOverlapPolicy.BufferOne) with { EndAt = At(12, 0) };

		WorkflowScheduleRound round = Plan(Claim(ended, nextDueAt: null, now: At(14, 0), bufferedDueAt: At(12, 0), lastDueAt: At(12, 0)));

		Assert.Equal([DueId(At(12, 0))], Started(round));
		Assert.Equal(0, round.MissedIncrement);
		Assert.Null(round.BufferedDueAt);
		Assert.Null(round.NextDueAt);
		Assert.Null(round.NextActionAt);
	}

	[Theory]
	[MemberData(nameof(AllPolicies))]
	public void Plan_TheLastDueTimeBeforeTheEnd_StartsItAndSchedulesNothingMore(WorkflowScheduleOverlapPolicy overlap)
	{
		WorkflowScheduleDefinition ending = Cron(overlap: overlap) with { EndAt = At(12, 0) };

		WorkflowScheduleRound round = Plan(Claim(ending, nextDueAt: At(12, 0), now: At(12, 0, 5)));

		Assert.Equal([DueId(At(12, 0))], Started(round));
		Assert.Null(round.NextDueAt);
		Assert.Null(round.NextActionAt);
	}

	[Fact]
	public void Plan_BufferOneAtTheEndWhileAnInstanceRuns_StillLooksForTheRunToEnd()
	{
		WorkflowScheduleDefinition ending = Cron(overlap: WorkflowScheduleOverlapPolicy.BufferOne) with { EndAt = At(12, 0) };

		WorkflowScheduleRound round = Plan(Claim(ending, nextDueAt: At(12, 0), now: At(12, 0, 5), running: ["earlier"]));

		Assert.Equal(At(12, 0), round.BufferedDueAt);
		Assert.Null(round.NextDueAt);
		Assert.Equal(At(12, 0, 15), round.NextActionAt);
	}

	// A resume gives a next due time from then on. Whatever fell into the pause is before it and is neither started nor counted.
	[Theory]
	[MemberData(nameof(AllPolicies))]
	public void Plan_AfterAPause_DoesNotCatchUpThePausedTime(WorkflowScheduleOverlapPolicy overlap)
	{
		WorkflowScheduleRound round = Plan(Claim(overlap, nextDueAt: At(12, 10), now: At(12, 10, 1), lastDueAt: At(12, 10).AddDays(-2)));

		Assert.Equal([DueId(At(12, 10))], Started(round));
		Assert.Equal(0, round.MissedIncrement);
		Assert.Equal(0, round.SkippedIncrement);
	}

	[Fact]
	public void Plan_BeforeTheNextDueTime_ChangesNothing()
	{
		WorkflowScheduleRound round = Plan(Claim(WorkflowScheduleOverlapPolicy.Skip, nextDueAt: At(12, 10), now: At(12, 5), lastDueAt: At(12, 0)));

		Assert.Empty(round.Starts);
		Assert.Empty(round.Terminations);
		Assert.Equal(At(12, 10), round.NextDueAt);
		Assert.Equal(At(12, 10), round.NextActionAt);
		Assert.Equal(At(12, 0), round.LastDueAt);
		Assert.Equal(0, round.MissedIncrement + round.SkippedIncrement);
	}

	// The stored next due time was computed before the store wrote when the schedule was created, so the two differ by a little, either way.
	[Theory]
	[InlineData(-3)]
	[InlineData(3)]
	public void Plan_AnIntervalWithoutAStart_CountsFromTheStoredDueTime(int createdDriftSeconds)
	{
		WorkflowScheduleDefinition interval = Cron(overlap: WorkflowScheduleOverlapPolicy.AllowAll) with { Cron = null, Interval = TimeSpan.FromMinutes(10) };

		WorkflowScheduleRound round = Plan(Claim(interval, nextDueAt: At(12, 0), now: At(12, 10, 5), createdAt: At(11, 50).AddSeconds(createdDriftSeconds)));

		Assert.Equal([DueId(At(12, 0)), DueId(At(12, 10))], Started(round));
		Assert.Equal(At(12, 20), round.NextDueAt);
	}

	[Fact]
	public void Plan_AnIntervalWithAStart_KeepsToTheStart()
	{
		WorkflowScheduleDefinition interval = Cron() with { Cron = null, Interval = TimeSpan.FromMinutes(10), StartAt = At(9, 0) };

		WorkflowScheduleRound round = Plan(Claim(interval, nextDueAt: At(12, 0), now: At(12, 0, 5), createdAt: At(8, 0, 7)));

		Assert.Equal([DueId(At(12, 0))], Started(round));
		Assert.Equal(At(12, 10), round.NextDueAt);
	}

	// A year of a minute cron is over half a million due times. The round counts ten thousand of them, then goes on from the start of the window.
	[Theory]
	[InlineData(WorkflowScheduleOverlapPolicy.Skip, 1, 60)]
	[InlineData(WorkflowScheduleOverlapPolicy.AllowAll, MAX_STARTS, 0)]
	public void Plan_AYearOfOutage_CountsNoMoreThanTheLimitAndDoesNotWalkTheGap(WorkflowScheduleOverlapPolicy overlap, int starts, int skipped)
	{
		WorkflowScheduleDefinition everyMinute = Cron("* * * * *", overlap);
		int asked = 0;
		IEnumerable<DateTime> Counting(WorkflowScheduleDefinition definition, DateTime createdAt, DateTime from, bool inclusive)
		{
			foreach (DateTime occurrence in WorkflowScheduleCalculator.GetOccurrences(definition, createdAt, from, inclusive))
			{
				asked++;
				yield return occurrence;
			}
		}

		WorkflowScheduleRound round = WorkflowScheduleRoundPlanner.Plan(Claim(everyMinute, nextDueAt: At(12, 0).AddDays(-365), now: At(12, 0)), MAX_STARTS, Counting);

		Assert.Equal(WorkflowScheduleLimits.MAX_MISSED_PER_ROUND, round.MissedIncrement);
		Assert.Equal(starts, round.Starts.Count);
		Assert.Equal(skipped, round.SkippedIncrement);
		// The counted gap, the 61 due times of the window and a few to find where each stretch ends.
		Assert.InRange(asked, WorkflowScheduleLimits.MAX_MISSED_PER_ROUND, WorkflowScheduleLimits.MAX_MISSED_PER_ROUND + 70);
		Assert.Equal(overlap == WorkflowScheduleOverlapPolicy.AllowAll ? At(11, 10) : At(12, 1), round.NextDueAt);
		Assert.Equal(overlap == WorkflowScheduleOverlapPolicy.AllowAll ? DueId(At(11, 0)) : DueId(At(12, 0)), round.Starts[0].InstanceId);
	}

	[Fact]
	public void Plan_WithoutAClaimOrWithoutRoomForAStart_Throws()
	{
		WorkflowScheduleClaim claim = Claim(WorkflowScheduleOverlapPolicy.Skip, nextDueAt: At(12, 0), now: At(12, 0, 5));

		Assert.Throws<ArgumentNullException>("claim", () => WorkflowScheduleRoundPlanner.Plan(null!, MAX_STARTS));
		Assert.Throws<ArgumentOutOfRangeException>("maxStartsPerRound", () => WorkflowScheduleRoundPlanner.Plan(claim, 0));
	}

	private static DateTime At(int hour, int minute, int second = 0) => new(2026, 3, 10, hour, minute, second, DateTimeKind.Utc);

	private static string DueId(DateTime dueAt) => WorkflowScheduleInstanceId.ForDueTime(ID, dueAt);

	private static IEnumerable<string> Started(WorkflowScheduleRound round) => round.Starts.Select(static request => request.InstanceId);

	private static WorkflowMessage Message(string payload) => (WorkflowMessage)JsonPayloadSerializer.Default.Deserialize(payload, typeof(WorkflowMessage))!;

	private static WorkflowScheduleDefinition Cron(string expression = EVERY_TEN_MINUTES, WorkflowScheduleOverlapPolicy overlap = WorkflowScheduleOverlapPolicy.Skip)
		=> new() { Id = ID, WorkflowName = "Report", Cron = expression, Overlap = overlap };

	private static WorkflowScheduleRound Plan(WorkflowScheduleClaim claim, int maxStartsPerRound = MAX_STARTS) => WorkflowScheduleRoundPlanner.Plan(claim, maxStartsPerRound);

	private static WorkflowScheduleClaim Claim(
		WorkflowScheduleOverlapPolicy overlap,
		DateTime? nextDueAt,
		DateTime now,
		string[]? running = null,
		TimeSpan? window = null,
		DateTime? bufferedDueAt = null,
		DateTime? lastDueAt = null)
		=> Claim(Cron(overlap: overlap) with { CatchUpWindow = window ?? TimeSpan.FromHours(1) }, nextDueAt, now, running, bufferedDueAt, lastDueAt);

	private static WorkflowScheduleClaim Claim(
		WorkflowScheduleDefinition definition,
		DateTime? nextDueAt,
		DateTime now,
		string[]? running = null,
		DateTime? bufferedDueAt = null,
		DateTime? lastDueAt = null,
		DateTime? createdAt = null)
	{
		DateTime created = createdAt ?? new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc);
		return new WorkflowScheduleClaim
		{
			LockToken = "token-1",
			Now = now,
			RunningInstanceIds = running ?? [],
			Schedule = new WorkflowSchedule
			{
				Definition = definition,
				Revision = 3,
				NextDueAt = nextDueAt,
				LastDueAt = lastDueAt,
				BufferedDueAt = bufferedDueAt,
				RecentInstanceIds = running ?? [],
				CreatedAt = created,
				UpdatedAt = created,
			},
		};
	}
}
