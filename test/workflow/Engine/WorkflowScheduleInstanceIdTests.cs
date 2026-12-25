// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// The instance ids of scheduled and manual starts. The id of a due time is what keeps that time from being started
/// twice, and a workflow reads its due time back from it, so building and reading have to agree for every schedule id.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WorkflowScheduleInstanceIdTests
{
	private static readonly DateTime _due = new(2026, 3, 29, 2, 30, 0, DateTimeKind.Utc);

	private static readonly string _longestScheduleId = new('s', WorkflowScheduleLimits.MAX_SCHEDULE_ID_LENGTH);

	private static readonly string _longestRequestId = new('r', WorkflowScheduleLimits.MAX_REQUEST_ID_LENGTH);

	[Fact]
	public void ForDueTime_JoinsTheScheduleIdAndTheUtcTime()
		=> Assert.Equal("schedule:nightly:20260329T023000Z", WorkflowScheduleInstanceId.ForDueTime("nightly", _due));

	[Fact]
	public void ForRequest_JoinsTheScheduleIdAndTheRequestId()
		=> Assert.Equal("schedule:nightly:manual-req1", WorkflowScheduleInstanceId.ForRequest("nightly", "req1"));

	// A schedule id may hold ':' and may even end like a time, so only the last part of an instance id is the time.
	[Theory]
	[InlineData("nightly")]
	[InlineData("tenant:eu:nightly")]
	[InlineData("nightly:20260101T000000Z")]
	[InlineData("nightly:manual-1")]
	[InlineData("@ops@nightly")]
	[InlineData("Nächtlich_1-b")]
	public void TryParse_OfTheIdOfADueTime_GivesTheScheduleIdAndTheTimeBack(string scheduleId)
	{
		bool parsed = WorkflowScheduleInstanceId.TryParse(WorkflowScheduleInstanceId.ForDueTime(scheduleId, _due), out string? read, out DateTime dueAt);

		Assert.True(parsed);
		Assert.Equal(scheduleId, read);
		Assert.Equal(_due, dueAt);
		Assert.Equal(DateTimeKind.Utc, dueAt.Kind);
	}

	[Fact]
	public void TryParse_OfATimeWithAFractionOfASecond_GivesTheWholeSecond()
	{
		string instanceId = WorkflowScheduleInstanceId.ForDueTime("nightly", _due.AddMilliseconds(999));

		Assert.True(WorkflowScheduleInstanceId.TryParse(instanceId, out _, out DateTime dueAt));
		Assert.Equal(_due, dueAt);
	}

	[Theory]
	[InlineData("nightly", "req1")]
	[InlineData("tenant:eu:nightly", "req1")]
	[InlineData("nightly", "20260101T000000Z")]
	public void TryParse_OfTheIdOfAManualStart_IsFalse(string scheduleId, string requestId)
	{
		bool parsed = WorkflowScheduleInstanceId.TryParse(WorkflowScheduleInstanceId.ForRequest(scheduleId, requestId), out string? read, out DateTime dueAt);

		Assert.False(parsed);
		Assert.Null(read);
		Assert.Equal(default, dueAt);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("schedule:")]
	[InlineData("nightly:20260329T023000Z")]
	[InlineData("Schedule:nightly:20260329T023000Z")]
	[InlineData("schedule:20260329T023000Z")]
	[InlineData("schedule::20260329T023000Z")]
	[InlineData("schedule:nightly:")]
	[InlineData("schedule:nightly:20260329T023000")]
	[InlineData("schedule:nightly:20261329T023000Z")]
	[InlineData("schedule:nightly:2026-03-29T023000Z")]
	[InlineData("schedule:nightly:20260329t023000z")]
	[InlineData("schedule:nightly:20260329T023000Z ")]
	[InlineData("schedule:night ly:20260329T023000Z")]
	[InlineData("schedule:night/ly:20260329T023000Z")]
	public void TryParse_OfAnotherId_IsFalse(string? instanceId)
		=> Assert.False(WorkflowScheduleInstanceId.TryParse(instanceId, out _, out _));

	[Fact]
	public void TryParse_OfAScheduleIdBeyondTheLimit_IsFalse()
		=> Assert.False(WorkflowScheduleInstanceId.TryParse("schedule:" + _longestScheduleId + "s:20260329T023000Z", out _, out _));

	[Fact]
	public void TheLongestIds_AreInstanceIds()
	{
		string due = WorkflowScheduleInstanceId.ForDueTime(_longestScheduleId, _due);
		string manual = WorkflowScheduleInstanceId.ForRequest(_longestScheduleId, _longestRequestId);

		Assert.True(InstanceIdRule.TryValidate(due, "due", out _));
		Assert.True(InstanceIdRule.TryValidate(manual, "manual", out _));
		Assert.True(WorkflowScheduleInstanceId.TryParse(due, out string? read, out _));
		Assert.Equal(_longestScheduleId, read);
	}

	[Theory]
	[InlineData("")]
	[InlineData("night ly")]
	[InlineData("night/ly")]
	[InlineData("night.ly")]
	public void Build_OfAScheduleIdThatIsNoInstanceId_Throws(string scheduleId)
	{
		_ = Assert.Throws<ArgumentException>(nameof(scheduleId), () => WorkflowScheduleInstanceId.ForDueTime(scheduleId, _due));
		_ = Assert.Throws<ArgumentException>(nameof(scheduleId), () => WorkflowScheduleInstanceId.ForRequest(scheduleId, "req1"));
	}

	[Fact]
	public void Build_OfAScheduleIdBeyondTheLimit_Throws()
		=> _ = Assert.Throws<ArgumentException>("scheduleId", () => WorkflowScheduleInstanceId.ForDueTime(_longestScheduleId + "s", _due));

	// A ':' in a request id could make a manual id end like the id of a due time.
	[Theory]
	[InlineData("")]
	[InlineData("a:20260329T023000Z")]
	[InlineData("a b")]
	[InlineData("rrrrrrrrrrrrrrrrrrrrrrrrrrrrrrrrr")]
	public void ForRequest_OfARequestIdThatIsNotAllowed_Throws(string requestId)
		=> _ = Assert.Throws<ArgumentException>(nameof(requestId), () => WorkflowScheduleInstanceId.ForRequest("nightly", requestId));

	[Fact]
	public void Build_OfANullArgument_Throws()
	{
		_ = Assert.Throws<ArgumentNullException>("scheduleId", () => WorkflowScheduleInstanceId.ForDueTime(null!, _due));
		_ = Assert.Throws<ArgumentNullException>("requestId", () => WorkflowScheduleInstanceId.ForRequest("nightly", null!));
	}

	// The id says UTC, so a local time would name another instant on every host with another zone.
	[Fact]
	public void ForDueTime_OfALocalTime_Throws()
		=> _ = Assert.Throws<ArgumentException>("dueAtUtc", () => WorkflowScheduleInstanceId.ForDueTime("nightly", new DateTime(2026, 3, 29, 2, 30, 0, DateTimeKind.Local)));
}
