// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// The due times of a schedule. The expected instants are worked out by hand from the clock changes of 2026: Berlin moves
/// from UTC+1 to UTC+2 on 29 March at 01:00 UTC and back on 25 October at 01:00 UTC; New York moves from UTC-5 to UTC-4 on
/// 8 March at 07:00 UTC and back on 1 November at 06:00 UTC. A skipped local time runs at the next valid one. A repeated
/// local time runs in both passes when the minute or hour field holds <c>*</c>, a range or a step, and in the first pass
/// otherwise.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WorkflowScheduleCalculatorTests
{
	private const string BERLIN = "Europe/Berlin";

	private const string NEW_YORK = "America/New_York";

	private static readonly DateTime _created = Utc("2026-01-01T00:00:10Z");

	[Theory]
	// 02:30 does not exist on the day of the change, so the start is at 03:00 local time.
	[InlineData(BERLIN, "2026-03-27T12:00:00Z", "2026-03-28T01:30:00Z", "2026-03-29T01:00:00Z", "2026-03-30T00:30:00Z")]
	[InlineData(NEW_YORK, "2026-03-06T12:00:00Z", "2026-03-07T07:30:00Z", "2026-03-08T07:00:00Z", "2026-03-09T06:30:00Z")]
	public void ADailyTimeInTheSkippedHour_RunsAtTheNextValidTime(string zone, string from, string before, string gap, string after)
		=> AssertOccurrences(Cron("30 2 * * *", zone), from, before, gap, after);

	[Theory]
	[InlineData(BERLIN, "30 2 * * *", "2026-10-23T12:00:00Z", "2026-10-24T00:30:00Z", "2026-10-25T00:30:00Z", "2026-10-26T01:30:00Z")]
	[InlineData(NEW_YORK, "30 1 * * *", "2026-10-30T12:00:00Z", "2026-10-31T05:30:00Z", "2026-11-01T05:30:00Z", "2026-11-02T06:30:00Z")]
	public void ADailyTimeInTheRepeatedHour_RunsOnce(string zone, string cron, string from, string before, string repeated, string after)
		=> AssertOccurrences(Cron(cron, zone), from, before, repeated, after);

	// Every half hour of real time: the skipped local times add nothing and the repeated ones run twice.
	[Theory]
	[InlineData(BERLIN, "2026-03-29T00:00:00Z")]
	[InlineData(BERLIN, "2026-10-24T23:30:00Z")]
	[InlineData(NEW_YORK, "2026-03-08T06:00:00Z")]
	[InlineData(NEW_YORK, "2026-11-01T04:30:00Z")]
	public void EveryThirtyMinutes_AcrossAClockChange_RunsEveryThirtyMinutesOfRealTime(string zone, string from)
	{
		DateTime start = Utc(from);

		DateTime[] occurrences = [.. WorkflowScheduleCalculator.GetOccurrences(Cron("*/30 * * * *", zone), _created, start, inclusive: true).Take(8)];

		Assert.Equal(Enumerable.Range(0, 8).Select(index => start.AddMinutes(30 * index)), occurrences);
	}

	[Fact]
	public void ARangeInTheHourField_RunsInBothPassesOfTheRepeatedHour()
		=> AssertOccurrences(
			Cron("30 1-3 * * *", BERLIN),
			"2026-10-24T22:00:00Z",
			"2026-10-24T23:30:00Z",
			"2026-10-25T00:30:00Z",
			"2026-10-25T01:30:00Z",
			"2026-10-25T02:30:00Z");

	[Fact]
	public void ARangeInTheHourField_RunsOnceAtTheNextValidTimeForTheSkippedHour()
		=> AssertOccurrences(
			Cron("30 1-3 * * *", BERLIN),
			"2026-03-29T00:00:00Z",
			"2026-03-29T00:30:00Z",
			"2026-03-29T01:00:00Z",
			"2026-03-29T01:30:00Z",
			"2026-03-29T23:30:00Z");

	[Theory]
	[InlineData(BERLIN, "30 2 * * *")]
	[InlineData(BERLIN, "*/7 1-3 * * *")]
	[InlineData(NEW_YORK, "30 1 * * *")]
	[InlineData(NEW_YORK, "0,30 * * * *")]
	public void OverAWholeYear_TheDueTimesOnlyMoveForward(string zone, string cron)
	{
		DateTime previous = Utc("2026-01-01T00:00:00Z");
		DateTime end = Utc("2027-01-01T00:00:00Z");

		foreach (DateTime occurrence in WorkflowScheduleCalculator.GetOccurrences(Cron(cron, zone), _created, previous).TakeWhile(time => time < end))
		{
			Assert.True(occurrence > previous, $"{occurrence:O} follows {previous:O}");
			Assert.Equal(DateTimeKind.Utc, occurrence.Kind);
			previous = occurrence;
		}

		Assert.True(previous > Utc("2026-12-30T00:00:00Z"));
	}

	// Unix cron would take every 13th and every Friday.
	[Fact]
	public void DayOfMonthAndDayOfWeek_BothHaveToMatch()
		=> AssertOccurrences(
			Cron("0 12 13 * FRI"),
			"2026-01-01T00:00:00Z",
			"2026-02-13T12:00:00Z",
			"2026-03-13T12:00:00Z",
			"2026-11-13T12:00:00Z");

	[Theory]
	[InlineData("@daily", "2026-01-02T00:00:00Z", "2026-01-03T00:00:00Z")]
	[InlineData("@hourly", "2026-01-01T11:00:00Z", "2026-01-01T12:00:00Z")]
	public void AMacro_RunsAsItsExpression(string macro, string first, string second)
		=> AssertOccurrences(Cron(macro), "2026-01-01T10:00:00Z", first, second);

	[Fact]
	public void AnExpressionThatNeverOccurs_HasNoDueTime()
	{
		Assert.Null(WorkflowScheduleCalculator.GetNextOccurrence(Cron("0 0 30 2 *"), _created, _created));
		Assert.Empty(WorkflowScheduleCalculator.GetOccurrences(Cron("0 0 30 2 *"), _created, _created));
	}

	[Fact]
	public void AnExclusiveSearch_LeavesOutTheInstantItStartsAt()
	{
		DateTime due = Utc("2026-01-01T10:00:00Z");

		Assert.Equal(due, WorkflowScheduleCalculator.GetNextOccurrence(Cron("0 * * * *"), _created, due, inclusive: true));
		Assert.Equal(due.AddHours(1), WorkflowScheduleCalculator.GetNextOccurrence(Cron("0 * * * *"), _created, due));
	}

	[Fact]
	public void AnIntervalWithoutAStart_RunsFirstOneIntervalAfterTheCreation()
		=> AssertOccurrences(Every(5), "2026-01-01T00:00:10Z", "2026-01-01T00:05:10Z", "2026-01-01T00:10:10Z");

	[Fact]
	public void AnIntervalWithAStart_RunsFirstAtIt()
		=> AssertOccurrences(
			Every(5) with { StartAt = Utc("2026-01-01T06:00:00Z") },
			"2026-01-01T00:00:10Z",
			"2026-01-01T06:00:00Z",
			"2026-01-01T06:05:00Z");

	[Theory]
	[InlineData("2026-01-01T06:07:00Z", false, "2026-01-01T06:10:00Z")]
	[InlineData("2026-01-01T06:10:00Z", true, "2026-01-01T06:10:00Z")]
	[InlineData("2026-01-01T06:10:00Z", false, "2026-01-01T06:15:00Z")]
	public void AnInterval_StaysOnTheGridOfItsStart(string from, bool inclusive, string expected)
	{
		WorkflowScheduleDefinition definition = Every(5) with { StartAt = Utc("2026-01-01T06:00:00Z") };

		Assert.Equal(Utc(expected), WorkflowScheduleCalculator.GetNextOccurrence(definition, _created, Utc(from), inclusive));
	}

	[Fact]
	public void AnInterval_IsNotMovedByAClockChange()
		=> AssertOccurrences(
			Every(60) with { StartAt = Utc("2026-10-25T00:00:00Z"), TimeZoneId = BERLIN },
			"2026-10-24T00:00:00Z",
			"2026-10-25T00:00:00Z",
			"2026-10-25T01:00:00Z",
			"2026-10-25T02:00:00Z");

	[Theory]
	[InlineData("0 * * * *", null)]
	[InlineData(null, 60)]
	public void StartAndEnd_BoundTheDueTimesAndAreBothPartOfThem(string? cron, int? minutes)
	{
		WorkflowScheduleDefinition definition = (cron is null ? Every(minutes!.Value) : Cron(cron)) with
		{
			StartAt = Utc("2026-01-01T05:00:00Z"),
			EndAt = Utc("2026-01-01T06:00:00Z"),
		};

		DateTime[] occurrences = [.. WorkflowScheduleCalculator.GetOccurrences(definition, _created, _created)];

		Assert.Equal([Utc("2026-01-01T05:00:00Z"), Utc("2026-01-01T06:00:00Z")], occurrences);
		Assert.Null(WorkflowScheduleCalculator.GetNextOccurrence(definition, _created, Utc("2026-01-01T06:00:00Z")));
	}

	// The scheduler records the error and backs off; these are the exceptions it can expect.
	[Fact]
	public void ADefinitionThatCannotBeEvaluated_Throws()
	{
		Assert.Throws<FormatException>(() => WorkflowScheduleCalculator.GetNextOccurrence(Cron("not a cron"), _created, _created));
		Assert.Throws<TimeZoneNotFoundException>(() => WorkflowScheduleCalculator.GetNextOccurrence(Cron("@daily", "Mars/Olympus"), _created, _created));
	}

	[Fact]
	public void ALocalTimeToSearchFrom_IsRefused()
		=> Assert.Throws<ArgumentException>(() => WorkflowScheduleCalculator.GetNextOccurrence(
			Cron("@daily"), _created, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Local)));

	private static void AssertOccurrences(WorkflowScheduleDefinition definition, string from, params string[] expected)
		=> Assert.Equal(
			expected.Select(Utc),
			WorkflowScheduleCalculator.GetOccurrences(definition, _created, Utc(from)).Take(expected.Length));

	private static WorkflowScheduleDefinition Cron(string cron, string zone = "UTC")
		=> new() { Id = "nightly", WorkflowName = "Report", Cron = cron, TimeZoneId = zone };

	private static WorkflowScheduleDefinition Every(int minutes)
		=> new() { Id = "nightly", WorkflowName = "Report", Interval = TimeSpan.FromMinutes(minutes) };

	private static DateTime Utc(string value)
		=> DateTime.Parse(value, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal);
}
