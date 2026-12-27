// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Workflow.Escalation;

/// <summary>
/// Tests paging, acknowledging, resolving and the fallback page of the escalation workflow over fake steps and a clock the
/// test moves. The expected behaviour: every level waits its own delay, the first included; after the last level the same
/// delay is waited once more before the alert is closed and the fallback group paged.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class EscalationWorkflowTests
{
	private static readonly Guid First = Guid.Parse("00000000-0000-0000-0000-000000000001");
	private static readonly Guid Second = Guid.Parse("00000000-0000-0000-0000-000000000002");
	private static readonly TimeSpan FirstDelay = TimeSpan.FromMinutes(5);
	private static readonly TimeSpan SecondDelay = TimeSpan.FromMinutes(10);

	[Fact]
	public async Task Levels_ArePagedAfterTheirDelay_TheFirstIncluded()
	{
		FakeEscalationSteps steps = TwoLevels();
		EscalationHost host = await EscalationHost.StartAsync(steps);
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);

		await host.ExpectLevelTimerAsync(1, FirstDelay);
		Assert.Empty(steps.Pages);
		host.Elapse(FirstDelay);
		await host.ExpectLevelTimerAsync(2, SecondDelay);
		Assert.Equal([(1, First)], steps.Pages.Select(page => (page.Level, page.UserId)));
		host.Elapse(SecondDelay);
		await host.WaitForAsync(() => steps.Pages.Count == 2, "the second page");

		Assert.Equal([(1, First), (2, Second)], steps.Pages.Select(page => (page.Level, page.UserId)));
		Assert.All(steps.Pages, page => Assert.Equal((FakeEscalationSteps.AlertId, NotificationType.Email), (page.AlertId, page.Channel)));
		Assert.All(steps.RunNumbers, number => Assert.Equal(EscalationHost.RunNumber, number));
	}

	[Fact]
	public async Task Acknowledge_EndsTheRunWithoutAnotherPage()
	{
		FakeEscalationSteps steps = TwoLevels();
		EscalationHost host = await EscalationHost.StartAsync(steps);
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		await host.ExpectLevelTimerAsync(1, FirstDelay);
		host.Elapse(FirstDelay);
		await host.ExpectLevelTimerAsync(2, SecondDelay);

		// The service writes the state first and raises the event after it.
		steps.Status = AlertStatus.Acknowledged;
		await host.RaiseAsync(AlertActionKindV1.Acknowledged);
		EscalationResultV1 result = await host.CompleteAsync();

		Assert.Equal(EscalationOutcomeV1.Acknowledged, result.Outcome);
		Assert.Equal(1, result.Notified);
		Assert.Single(steps.Pages);
		Assert.Empty(steps.FallbackPages);
	}

	[Fact]
	public async Task Resolve_EndsTheRunWithoutAPage()
	{
		FakeEscalationSteps steps = TwoLevels();
		EscalationHost host = await EscalationHost.StartAsync(steps);
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		await host.ExpectLevelTimerAsync(1, FirstDelay);

		steps.Status = AlertStatus.Resolved;
		await host.RaiseAsync(AlertActionKindV1.Resolved);
		EscalationResultV1 result = await host.CompleteAsync();

		Assert.Equal(EscalationOutcomeV1.Resolved, result.Outcome);
		Assert.Empty(steps.Pages);
		Assert.Empty(steps.FallbackPages);
	}

	[Fact]
	public async Task Acknowledge_WhileTheLevelTimerIsDue_SendsNoPage()
	{
		FakeEscalationSteps steps = TwoLevels();
		EscalationHost host = await EscalationHost.StartAsync(steps);
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		await host.ExpectLevelTimerAsync(1, FirstDelay);

		// Whichever of the timer and the event the run sees first, the stored state stops the page.
		steps.Status = AlertStatus.Acknowledged;
		host.Elapse(FirstDelay);
		await host.RaiseAsync(AlertActionKindV1.Acknowledged);
		EscalationResultV1 result = await host.CompleteAsync();

		Assert.Equal(EscalationOutcomeV1.Acknowledged, result.Outcome);
		Assert.Empty(steps.Pages);
		Assert.Empty(steps.FallbackPages);
	}

	[Fact]
	public async Task NobodyAcknowledges_PagesTheFallbackGroupOnceAfterTheLastDelay()
	{
		FakeEscalationSteps steps = TwoLevels();
		EscalationHost host = await EscalationHost.StartAsync(steps);
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		await host.ExpectLevelTimerAsync(1, FirstDelay);
		host.Elapse(FirstDelay);
		await host.ExpectLevelTimerAsync(2, SecondDelay);
		host.Elapse(SecondDelay);
		await host.ExpectLevelTimerAsync(3, SecondDelay);
		Assert.Empty(steps.FallbackPages);
		Assert.Equal(AlertStatus.Open, steps.Status);

		host.Elapse(SecondDelay);
		EscalationResultV1 result = await host.CompleteAsync();

		Assert.Equal(EscalationOutcomeV1.Unacknowledged, result.Outcome);
		Assert.Equal(AlertStatus.Unacknowledged, steps.Status);
		Assert.Equal(2, steps.Pages.Count);
		Assert.Equal(EscalationHost.RunNumber, Assert.Single(steps.FallbackPages).RunNumber);
	}

	// The event is left out, as if it was lost: closing the escalation reads what the alert is.
	[Fact]
	public async Task AcknowledgedBeforeTheClose_PagesNoFallbackGroup()
	{
		FakeEscalationSteps steps = new();
		steps.AddLevel(1, FirstDelay, First);
		EscalationHost host = await EscalationHost.StartAsync(steps);
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		await host.ExpectLevelTimerAsync(1, FirstDelay);
		host.Elapse(FirstDelay);
		await host.ExpectLevelTimerAsync(2, FirstDelay);

		steps.Status = AlertStatus.Acknowledged;
		host.Elapse(FirstDelay);
		EscalationResultV1 result = await host.CompleteAsync();

		Assert.Equal(EscalationOutcomeV1.Acknowledged, result.Outcome);
		Assert.Empty(steps.FallbackPages);
	}

	[Fact]
	public async Task NoLevel_PagesTheFallbackGroupAtOnce()
	{
		FakeEscalationSteps steps = new();
		EscalationHost host = await EscalationHost.StartAsync(steps);
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);

		EscalationResultV1 result = await host.CompleteAsync();

		Assert.Equal(EscalationOutcomeV1.NoPolicy, result.Outcome);
		Assert.Equal(AlertStatus.Unacknowledged, steps.Status);
		Assert.Single(steps.FallbackPages);
		Assert.Empty(steps.Pages);
	}

	[Fact]
	public async Task StoreDownThroughSeveralAttempts_StillEndsAtTheFallbackPage()
	{
		FakeEscalationSteps steps = TwoLevels();
		steps.Failures["PlanLevelsAsync"] = 5;
		steps.Failures["CloseEscalationAsync"] = 5;
		EscalationHost host = await EscalationHost.StartAsync(steps);
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);

		EscalationResultV1 result = await host.ElapseToTheEndAsync();

		Assert.Equal(EscalationOutcomeV1.Unacknowledged, result.Outcome);
		Assert.Equal(2, steps.Pages.Count);
		Assert.Single(steps.FallbackPages);
	}

	// The second user of the level is paged although the send to the first one hangs or fails.
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task SendThatHangsOrFails_IsTriedThreeTimes_Recorded_AndTheRunGoesOn(bool hangs)
	{
		FakeEscalationSteps steps = new() { HangsFor = hangs ? First : null, RefusedFor = hangs ? null : First };
		steps.AddLevel(1, FirstDelay, First, Second);
		EscalationHost host = await EscalationHost.StartAsync(steps, TimeSpan.FromSeconds(1));
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		await host.ExpectLevelTimerAsync(1, FirstDelay);
		host.Elapse(FirstDelay);
		await host.ExpectLevelTimerAsync(2, FirstDelay);
		host.Elapse(FirstDelay);

		EscalationResultV1 result = await host.CompleteAsync();

		Assert.Equal(EscalationOutcomeV1.Unacknowledged, result.Outcome);
		Assert.Equal(1, result.Notified);
		Assert.Equal(3, steps.Attempts.Count(user => user == First));
		Assert.Equal(Second, Assert.Single(steps.Pages).UserId);
		Assert.Single(steps.FallbackPages);
		Assert.Contains(steps.Events, entry => entry.Kind == AlertEventKind.NotificationFailed
			&& entry.Detail == $"Level 1, user {First}, Email");
	}

	[Fact]
	public async Task NobodyOnShiftOnAnyLevel_RecordsEachAndPagesTheFallbackGroup()
	{
		FakeEscalationSteps steps = new();
		steps.AddLevel(1, FirstDelay);
		steps.AddLevel(2, SecondDelay);
		EscalationHost host = await EscalationHost.StartAsync(steps);
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);

		EscalationResultV1 result = await host.ElapseToTheEndAsync();

		Assert.Equal((EscalationOutcomeV1.Unacknowledged, 0), (result.Outcome, result.Notified));
		Assert.Single(steps.FallbackPages);
		Assert.Equal(
			[(AlertEventKind.NoRecipient, "Level 1"), (AlertEventKind.NoRecipient, "Level 2"), (AlertEventKind.Unacknowledged, null)],
			steps.Events.Select(entry => (entry.Kind, entry.Detail)));
	}

	[Fact]
	public async Task EventRecordThatKeepsFailing_DoesNotEndTheRun()
	{
		FakeEscalationSteps steps = TwoLevels();
		steps.Failures["RecordAlertEventAsync"] = int.MaxValue;
		EscalationHost host = await EscalationHost.StartAsync(steps);
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);

		EscalationResultV1 result = await host.ElapseToTheEndAsync();

		Assert.Equal(EscalationOutcomeV1.Unacknowledged, result.Outcome);
		Assert.Equal(2, steps.Pages.Count);
		Assert.Single(steps.FallbackPages);
	}

	[Fact]
	public async Task GroupLevel_WithAGroupChannel_PostsOnceAndPagesNoMember()
	{
		Guid team = Guid.NewGuid();
		FakeEscalationSteps steps = new();
		steps.GroupsWithChannel.Add(team);
		steps.AddGroupLevel(1, FirstDelay, NotificationType.Slack, team, First, Second);
		EscalationHost host = await EscalationHost.StartAsync(steps);
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);

		EscalationResultV1 result = await host.ElapseToTheEndAsync();

		NotifyRecipientRequestV1 post = Assert.Single(steps.Pages);
		Assert.Equal((team, (Guid?)null), (post.GroupId!.Value, post.UserId));
		Assert.Empty(steps.Attempts);
		Assert.Equal(1, result.Notified);
	}

	[Theory]
	[InlineData(NotificationType.Slack, 1)]
	[InlineData(NotificationType.Email, 0)]
	public async Task GroupLevel_WithoutAGroupChannel_PagesEachMember(NotificationType channel, int groupTries)
	{
		FakeEscalationSteps steps = new();
		steps.AddGroupLevel(1, FirstDelay, channel, Guid.NewGuid(), First, Second);
		EscalationHost host = await EscalationHost.StartAsync(steps);
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);

		EscalationResultV1 result = await host.ElapseToTheEndAsync();

		Assert.Equal([First, Second], steps.Pages.Select(page => page.UserId!.Value).Order());
		Assert.Equal(groupTries, steps.GroupPosts.Count);
		Assert.Equal(2, result.Notified);
	}

	[Fact]
	public async Task GroupLevel_PostThatFails_IsRecordedAndPagesNoMember()
	{
		Guid team = Guid.NewGuid();
		FakeEscalationSteps steps = new() { GroupPostsFail = true };
		steps.GroupsWithChannel.Add(team);
		steps.AddGroupLevel(1, FirstDelay, NotificationType.Webhook, team, First);
		EscalationHost host = await EscalationHost.StartAsync(steps);
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);

		EscalationResultV1 result = await host.ElapseToTheEndAsync();

		Assert.Equal(3, steps.GroupPosts.Count);
		Assert.Empty(steps.Attempts);
		Assert.Equal(0, result.Notified);
		Assert.Contains(steps.Events, entry => entry.Kind == AlertEventKind.NotificationFailed && entry.Detail == $"Level 1, group {team}, Webhook");
	}

	// One event for each page that could not be made, so two passes over the level give two.
	[Theory]
	[InlineData(nameof(AlertNotificationOutcome.NoAddress), "no address")]
	[InlineData(nameof(AlertNotificationOutcome.ChannelNotConfigured), "no service for the channel")]
	public async Task RecipientThatCannotBePaged_IsRecordedForEachPage(string outcome, string reason)
	{
		FakeEscalationSteps steps = new();
		steps.AddLevel(1, FirstDelay, First, Second);
		steps.Unreachable[First] = Enum.Parse<AlertNotificationOutcome>(outcome);
		EscalationHost host = await EscalationHost.StartAsync(steps, repeats: 1);
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);

		EscalationResultV1 result = await host.ElapseToTheEndAsync();

		Assert.Equal(2, result.Notified);
		Assert.Equal(
			[$"Level 1, user {First}, Email: {reason}", $"Level 1, user {First}, Email: {reason}"],
			steps.Events.Where(entry => entry.Kind == AlertEventKind.NotificationFailed).Select(entry => entry.Detail!));
	}

	[Fact]
	public async Task GroupThatCannotBePosted_IsRecorded()
	{
		Guid team = Guid.NewGuid();
		FakeEscalationSteps steps = new();
		steps.Unreachable[team] = AlertNotificationOutcome.ChannelNotConfigured;
		steps.AddGroupLevel(1, FirstDelay, NotificationType.Slack, team, First);
		EscalationHost host = await EscalationHost.StartAsync(steps);
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);

		await host.ElapseToTheEndAsync();

		Assert.Equal(
			$"Level 1, group {team}, Slack: no service for the channel",
			Assert.Single(steps.Events, entry => entry.Kind == AlertEventKind.NotificationFailed).Detail);
	}

	private static FakeEscalationSteps TwoLevels()
	{
		FakeEscalationSteps steps = new();
		steps.AddLevel(1, FirstDelay, First);
		steps.AddLevel(2, SecondDelay, Second);
		return steps;
	}
}
