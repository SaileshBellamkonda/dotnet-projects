// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Workflow.Escalation;

/// <summary>
/// Tests what an escalation does when it cannot take its plain course: handing over to another group, repeats, a missing
/// policy, a newer run, a page that did not arrive and a fallback page that keeps failing.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class EscalationFailureTests
{
	private static readonly Guid First = Guid.Parse("00000000-0000-0000-0000-000000000001");
	private static readonly Guid Second = Guid.Parse("00000000-0000-0000-0000-000000000002");
	private static readonly TimeSpan Delay = TimeSpan.FromMinutes(5);

	private static Guid Group => FakeEscalationSteps.GroupId;

	private static Guid Other => FakeEscalationSteps.OtherGroupId;

	// The store sends one page per occurrence, so the second group needs a new plan number to page the same person.
	[Fact]
	public async Task Reassign_GoesOnWithTheOtherGroupsLevels_UnderANewPlanNumber()
	{
		FakeEscalationSteps steps = new();
		steps.AddLevel(1, Delay, First);
		steps.AddReassign(Group, 2, Delay, Other);
		steps.AddLevel(Other, 1, Delay, NotificationType.Email, First);

		EscalationResultV1 result = await RunToTheEndAsync(steps);

		Assert.Equal(EscalationOutcomeV1.Unacknowledged, result.Outcome);
		Assert.Equal([(First, 1, 1), (First, 2, 1)], steps.Pages.Select(page => (page.UserId, page.PlanNumber, page.Level)));
		Assert.Equal(2, Assert.Single(steps.FallbackPages).PlanNumber);
		Assert.Contains(steps.Events, entry => entry.Kind == AlertEventKind.Reassigned && entry.Detail == $"Level 2, group {Other}");
	}

	// Group to group and back would page for ever; a cap of zero allows no handover at all.
	[Theory]
	[InlineData(5, 2)]
	[InlineData(0, 1)]
	public async Task Reassign_InALoopOrPastTheCap_StopsAtTheFallbackPage(int maxReassignments, int pages)
	{
		FakeEscalationSteps steps = new();
		steps.AddLevel(1, Delay, First);
		steps.AddReassign(Group, 2, Delay, Other);
		steps.AddLevel(Other, 1, Delay, NotificationType.Email, Second);
		steps.AddReassign(Other, 2, Delay, Group);

		EscalationResultV1 result = await RunToTheEndAsync(steps, maxReassignments: maxReassignments);

		Assert.Equal(EscalationOutcomeV1.Unacknowledged, result.Outcome);
		Assert.Equal(pages, steps.Pages.Count);
		Assert.Single(steps.FallbackPages);
		Assert.Single(steps.Events, entry => entry.Kind == AlertEventKind.ReassignmentStopped);
	}

	[Fact]
	public async Task Reassign_ToAGroupWithoutALevel_EndsWithNoPolicy()
	{
		FakeEscalationSteps steps = new();
		steps.AddReassign(Group, 1, Delay, Other);

		EscalationResultV1 result = await RunToTheEndAsync(steps);

		Assert.Equal(EscalationOutcomeV1.NoPolicy, result.Outcome);
		Assert.Empty(steps.Pages);
		Assert.Single(steps.FallbackPages);
		Assert.Contains(steps.Events, entry => entry.Kind == AlertEventKind.NoPolicy);
	}

	[Fact]
	public async Task Repeats_GoThroughTheLevelsAgain()
	{
		FakeEscalationSteps steps = new();
		steps.AddLevel(1, Delay, First);
		steps.AddLevel(2, Delay, Second);

		EscalationResultV1 result = await RunToTheEndAsync(steps, repeats: 2);

		Assert.Equal(
			[(0, First), (0, Second), (1, First), (1, Second), (2, First), (2, Second)],
			steps.Pages.Select(page => (page.Repeat, page.UserId)));
		Assert.Equal((EscalationOutcomeV1.Unacknowledged, 2, 2, 6), (result.Outcome, result.Level, result.Repeat, result.Notified));
		Assert.Single(steps.FallbackPages);
	}

	[Theory]
	[InlineData("OpenAlertAsync", 0)]
	[InlineData("ResolveRecipientsAsync", 0)]
	[InlineData("NotifyRecipientAsync", 0)]
	[InlineData("CloseEscalationAsync", 1)]
	public async Task NewerRun_EndsThisOneWithoutAFallbackPage(string step, int pages)
	{
		FakeEscalationSteps steps = new() { SupersededAt = step };
		steps.AddLevel(1, Delay, First);

		EscalationResultV1 result = await RunToTheEndAsync(steps);

		Assert.Equal(EscalationOutcomeV1.Superseded, result.Outcome);
		Assert.Equal(pages, steps.Pages.Count);
		Assert.Empty(steps.FallbackPages);
	}

	[Fact]
	public async Task DeliveryCheck_RunsBesideTheNextLevel_OncePerMessage()
	{
		FakeEscalationSteps steps = new() { Delivery = DeliveryOutcomeV1.Failed };
		steps.AddLevel(Group, 1, Delay, NotificationType.Sms, First);
		steps.AddLevel(2, Delay, Second);
		TimeSpan checkAfter = TimeSpan.FromSeconds(30);
		EscalationHost host = await EscalationHost.StartAsync(steps, deliveryCheckAfter: checkAfter);
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		await host.ExpectLevelTimerAsync(1, Delay);
		host.Elapse(Delay);
		await host.ExpectLevelTimerAsync(2, Delay);

		host.Elapse(checkAfter);
		await host.WaitForAsync(() => steps.Events.Any(entry => entry.Kind == AlertEventKind.DeliveryFailed), "the delivery check");
		Assert.Single(steps.Pages);
		EscalationResultV1 result = await host.ElapseToTheEndAsync();

		// An e-mail has no delivery to ask about, and the failed message does not count as a page that reached somebody.
		CheckDeliveryRequestV1 check = Assert.Single(steps.Checks);
		Assert.Equal((First, NotificationType.Sms, $"message-{First:N}", EscalationHost.RunNumber), (check.UserId, check.Channel, check.ProviderMessageId, check.RunNumber));
		Assert.Equal(1, result.Notified);
		Assert.Contains(steps.Events, entry => entry.Kind == AlertEventKind.DeliveryFailed && entry.Detail == $"Level 1, user {First}, Sms");
	}

	// The check of the last level falls due after the fallback page, and the run stays for it.
	[Theory]
	[InlineData(DeliveryOutcomeV1.Failed, 0)]
	[InlineData(DeliveryOutcomeV1.Delivered, 1)]
	[InlineData(DeliveryOutcomeV1.Unknown, 1)]
	public async Task DeliveryCheck_DueAfterTheLevels_IsStillMade(DeliveryOutcomeV1 delivery, int notified)
	{
		FakeEscalationSteps steps = new() { Delivery = delivery };
		steps.AddLevel(Group, 1, Delay, NotificationType.PhoneCall, First);

		EscalationResultV1 result = await RunToTheEndAsync(steps, deliveryCheckAfter: TimeSpan.FromHours(1));

		Assert.Single(steps.Checks);
		Assert.Single(steps.FallbackPages);
		Assert.Equal(notified, result.Notified);
		Assert.Equal(delivery == DeliveryOutcomeV1.Failed, steps.Events.Any(entry => entry.Kind == AlertEventKind.DeliveryFailed));
	}

	// Nine failures are more than six minutes of waits.
	[Fact]
	public async Task FallbackPage_IsRetriedThroughAnOutageOfSeveralMinutes()
	{
		FakeEscalationSteps steps = new();
		steps.Failures["NotifyFallbackAsync"] = 9;

		EscalationResultV1 result = await RunToTheEndAsync(steps);

		Assert.Equal(EscalationOutcomeV1.NoPolicy, result.Outcome);
		Assert.Equal(10, steps.FallbackAttempts);
		Assert.Single(steps.FallbackPages);
		Assert.DoesNotContain(steps.Events, entry => entry.Kind == AlertEventKind.NotificationFailed);
	}

	[Fact]
	public async Task FallbackPage_ThatAlwaysFails_IsGivenUpAndRecorded()
	{
		FakeEscalationSteps steps = new();
		steps.Failures["NotifyFallbackAsync"] = int.MaxValue;

		EscalationResultV1 result = await RunToTheEndAsync(steps);

		Assert.Equal(EscalationOutcomeV1.NoPolicy, result.Outcome);
		Assert.Equal(12, steps.FallbackAttempts);
		Assert.Contains(steps.Events, entry => entry.Kind == AlertEventKind.NotificationFailed && entry.Detail == "Fallback group");
	}

	private static async Task<EscalationResultV1> RunToTheEndAsync(
		FakeEscalationSteps steps,
		int repeats = 0,
		int maxReassignments = 5,
		TimeSpan deliveryCheckAfter = default)
	{
		EscalationHost host = await EscalationHost
			.StartAsync(steps, repeats: repeats, maxReassignments: maxReassignments, deliveryCheckAfter: deliveryCheckAfter)
			.ConfigureAwait(false);
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(false);
		return await host.ElapseToTheEndAsync().ConfigureAwait(false);
	}
}
