// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

using GoldBull.OpsRotaPlus.Ui.Pages;
using GoldBull.Ui.Components;

namespace GoldBull.OpsRotaPlus.Ui;

/// <summary>The schedule of a group, and handing shifts over and taking them back.</summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SchedulePageTests : OpsRotaPlusUiTestContext
{
	private const string CREATE = nameof(IOpsRotaPlusApiClient.CreateOverrideAsync);

	private static readonly Guid _overrideId = Guid.Parse("00000000-0000-0000-0000-0000000000f1");

	[Fact]
	public void Schedule_ShowsWhoWorksWhen_AndMarksOverridesWithWhoSetThemAndWhetherNotified()
	{
		Returns([Segment(AliceId), Segment(BobId, _overrideId, AliceId)], Override(createdBy: "Alice Doe"));

		IRenderedComponent<SchedulePage> page = Render<SchedulePage>();

		page.WaitForAssertion(() => Assert.Equal(2, page.FindAll("[data-testid=schedule-segment]").Count));
		IReadOnlyList<AngleSharp.Dom.IElement> segments = page.FindAll("[data-testid=schedule-segment]");
		Assert.Contains("Alice Doe", segments[0].TextContent, StringComparison.Ordinal);
		Assert.Null(segments[0].QuerySelector("[data-testid=schedule-override]"));
		string mark = segments[1].QuerySelector("[data-testid=schedule-override]")!.TextContent;
		Assert.Contains("In place of Alice Doe", mark, StringComparison.Ordinal);
		Assert.Contains("set by Alice Doe", mark, StringComparison.Ordinal);
		Assert.Contains("Not notified", mark, StringComparison.Ordinal);
		object?[] asked = [.. Api.Calls.First(static call => call.Name == nameof(IOpsRotaPlusApiClient.GetScheduleAsync)).Arguments];
		Assert.Equal(GroupId, asked[0]);
		Assert.Equal(new DateTimeOffset(Now), asked[1]);
		Assert.Equal(new DateTimeOffset(Now.AddDays(14)), asked[2]);
	}

	[Fact]
	public void Overrides_AreListedWithTheNotice_EvenWhenSetByAnUnknownAccount()
	{
		Returns([], Override(createdBy: "service-account") with { NotifiedAt = Now });

		IRenderedComponent<SchedulePage> page = Render<SchedulePage>();

		page.WaitForAssertion(() => Assert.Contains("set by service-account", page.Find("[data-testid=override-row]").TextContent, StringComparison.Ordinal));
		Assert.DoesNotContain("Not notified", page.Find("[data-testid=override-row]").TextContent, StringComparison.Ordinal);
		Assert.Contains("Notified", page.Find("[data-testid=override-row]").TextContent, StringComparison.Ordinal);
		Assert.Empty(page.FindAll("[draggable=true]"));
	}

	[Fact]
	public void WithoutTheRespondPolicy_NothingCanBeChanged()
	{
		Returns([Segment(AliceId)], Override());

		IRenderedComponent<SchedulePage> page = Render<SchedulePage>();

		page.WaitForAssertion(() => Assert.Single(page.FindAll("[data-testid=override-row]")));
		Assert.Empty(page.FindAll("[data-testid=override-save], [data-testid=override-cancel]"));
	}

	[Fact]
	public void AResponder_HandsOverOnlyTheirOwnShifts()
	{
		IRenderedComponent<SchedulePage> page = OpenForm(OpsRotaPlusApiPolicyNames.RESPOND);

		Assert.Equal([AliceId.ToString()], page.FindAll("[data-testid=override-replaced] option").Select(static option => option.GetAttribute("value")));
		Fill(page, BobId, "2026-03-02T09:00", "2026-03-02T17:00");
		page.Find("[data-testid=override-reason]").Change("holiday");
		page.Find("[data-testid=override-save]").Click();

		page.WaitForAssertion(() => Assert.Single(Api.Calls, static call => call.Name == CREATE));
		CreateOverrideRequest sent = Sent();
		Assert.Equal(GroupId, sent.AssignmentGroupId);
		Assert.Equal(AliceId, sent.ReplacedUserId);
		Assert.Equal(BobId, sent.UserId);
		Assert.Equal(new DateTimeOffset(2026, 3, 2, 9, 0, 0, TimeSpan.Zero), sent.StartTime);
		Assert.Equal(new DateTimeOffset(2026, 3, 2, 17, 0, 0, TimeSpan.Zero), sent.EndTime);
		Assert.Equal("holiday", sent.Reason);
	}

	[Fact]
	public void AResponderWhoIsNoUserOfTheRota_IsOfferedNoForm()
	{
		Api.Returns(nameof(IOpsRotaPlusApiClient.GetMeAsync), FakeApi.Answer(new MeResponse { UserId = null, Policies = [] }));
		Grant(OpsRotaPlusApiPolicyNames.READ, OpsRotaPlusApiPolicyNames.RESPOND);
		Returns([]);

		IRenderedComponent<SchedulePage> page = Render<SchedulePage>();

		page.WaitForAssertion(() => Assert.Contains("not a user of the rota", page.Markup, StringComparison.Ordinal));
		Assert.Empty(page.FindAll("[data-testid=override-save]"));
	}

	[Fact]
	public void AManager_MayTakeOverForTheWholeGroup()
	{
		IRenderedComponent<SchedulePage> page = OpenForm(OpsRotaPlusApiPolicyNames.RESPOND, OpsRotaPlusApiPolicyNames.MANAGE);

		page.Find("[data-testid=override-replaced]").Change(string.Empty);
		Fill(page, BobId, "2026-03-02T09:00", "2026-03-02T17:00");
		page.Find("[data-testid=override-save]").Click();

		page.WaitForAssertion(() => Assert.Single(Api.Calls, static call => call.Name == CREATE));
		Assert.Null(Sent().ReplacedUserId);
	}

	[Fact]
	public void ATimeThatDoesNotExist_IsRefused()
	{
		IRenderedComponent<SchedulePage> page = OpenForm(Berlin(), OpsRotaPlusApiPolicyNames.RESPOND);

		// Clocks in Berlin jump from 02:00 to 03:00 on 29 March 2026.
		Fill(page, BobId, "2026-03-29T02:30", "2026-03-29T05:00");
		page.Find("[data-testid=override-save]").Click();

		page.WaitForAssertion(() => Assert.Contains("does not exist", page.Find("[data-testid=notice]").TextContent, StringComparison.Ordinal));
		Assert.DoesNotContain(Api.Calls, static call => call.Name == CREATE);
	}

	[Fact]
	public void ATimeThatExistsTwice_StartsAtTheEarlierAndEndsAtTheLater_AndSaysTheOffset()
	{
		IRenderedComponent<SchedulePage> page = OpenForm(Berlin(), OpsRotaPlusApiPolicyNames.RESPOND);

		// Clocks in Berlin fall from 03:00 back to 02:00 on 25 October 2026.
		Fill(page, BobId, "2026-10-25T02:30", "2026-10-25T02:30");

		Assert.Contains("+02:00", page.Find("[data-testid=override-from-hint]").TextContent, StringComparison.Ordinal);
		Assert.Contains("+01:00", page.Find("[data-testid=override-to-hint]").TextContent, StringComparison.Ordinal);
		page.Find("[data-testid=override-save]").Click();
		page.WaitForAssertion(() => Assert.Single(Api.Calls, static call => call.Name == CREATE));
		Assert.Equal(new DateTimeOffset(2026, 10, 25, 0, 30, 0, TimeSpan.Zero), Sent().StartTime);
		Assert.Equal(new DateTimeOffset(2026, 10, 25, 1, 30, 0, TimeSpan.Zero), Sent().EndTime);
	}

	[Theory]
	[InlineData("2026-03-02T17:00", "2026-03-02T09:00", "after the start")]
	[InlineData("", "2026-03-02T09:00", "start and an end")]
	public void APeriodThatIsNone_IsRefused(string from, string to, string words)
	{
		IRenderedComponent<SchedulePage> page = OpenForm(OpsRotaPlusApiPolicyNames.RESPOND);

		Fill(page, BobId, from, to);
		page.Find("[data-testid=override-save]").Click();

		page.WaitForAssertion(() => Assert.Contains(words, page.Find("[data-testid=notice]").TextContent, StringComparison.Ordinal));
		Assert.DoesNotContain(Api.Calls, static call => call.Name == CREATE);
	}

	[Theory]
	[InlineData(HttpStatusCode.BadRequest, """{"title":"One or more validation errors occurred.","errors":{"userId":["The new user has no address for e-mail, SMS or push."]}}""", "no address for e-mail")]
	[InlineData(HttpStatusCode.Conflict, """{"title":"One person would be replaced and replacing at the same time."}""", "replaced and replacing")]
	public void ARefusal_ShowsTheReasonOfTheApi(HttpStatusCode status, string problem, string words)
	{
		Api.Returns(CREATE, FakeApi.Refused<CreatedResponse>(status, problem));
		IRenderedComponent<SchedulePage> page = OpenForm(OpsRotaPlusApiPolicyNames.RESPOND);

		Fill(page, BobId, "2026-03-02T09:00", "2026-03-02T17:00");
		page.Find("[data-testid=override-save]").Click();

		page.WaitForAssertion(() => Assert.Contains(words, page.Find("[data-testid=notice]").TextContent, StringComparison.Ordinal));
	}

	[Theory]
	[InlineData(false, 1)]
	[InlineData(true, 2)]
	public void Cancelling_IsOfferedForOwnOverrides_AndToAManagerForAll(bool manager, int offered)
	{
		Grant(manager
			? [OpsRotaPlusApiPolicyNames.READ, OpsRotaPlusApiPolicyNames.RESPOND, OpsRotaPlusApiPolicyNames.MANAGE]
			: [OpsRotaPlusApiPolicyNames.READ, OpsRotaPlusApiPolicyNames.RESPOND]);
		Returns([], Override(), Override() with { Id = Guid.NewGuid(), ReplacedUserId = BobId, UserId = AliceId });

		IRenderedComponent<SchedulePage> page = Render<SchedulePage>();

		page.WaitForAssertion(() => Assert.Equal(offered, page.FindAll("[data-testid=override-cancel]").Count));
	}

	[Fact]
	public void Cancelling_AsksFirst_ThenTakesTheShiftBack()
	{
		Grant(OpsRotaPlusApiPolicyNames.READ, OpsRotaPlusApiPolicyNames.RESPOND);
		Returns([], Override());
		IRenderedComponent<SchedulePage> page = Render<SchedulePage>();
		page.WaitForAssertion(() => page.Find("[data-testid=override-cancel]"));

		page.Find("[data-testid=override-cancel]").Click();
		Assert.DoesNotContain(Api.Calls, static call => call.Name == nameof(IOpsRotaPlusApiClient.CancelOverrideAsync));
		page.Find("[data-testid=override-cancel-confirm]").Click();

		page.WaitForAssertion(() => Assert.Single(Api.Calls, static call => call.Name == nameof(IOpsRotaPlusApiClient.CancelOverrideAsync)));
		Assert.Equal(_overrideId, Api.Calls.Single(static call => call.Name == nameof(IOpsRotaPlusApiClient.CancelOverrideAsync)).Arguments[0]);
		page.WaitForAssertion(() => Assert.Equal(2, Api.Calls.Count(static call => call.Name == nameof(IOpsRotaPlusApiClient.GetScheduleAsync))));
	}

	[Fact]
	public void TheNextPeriod_IsAskedForOnRequest()
	{
		Returns([]);
		IRenderedComponent<SchedulePage> page = Render<SchedulePage>();
		page.WaitForAssertion(() => page.Find("[data-testid=schedule-later]"));

		page.Find("[data-testid=schedule-later]").Click();

		page.WaitForAssertion(() => Assert.Equal(new DateTimeOffset(Now.AddDays(14)),
			Api.Calls.Last(static call => call.Name == nameof(IOpsRotaPlusApiClient.GetScheduleAsync)).Arguments[1]));
	}

	[Fact]
	public void WhenTheScheduleCannotBeRead_SaysSo()
	{
		Api.Returns(nameof(IOpsRotaPlusApiClient.GetScheduleAsync), FakeApi.Answer<ListResponse<ScheduleSegmentResponse>>(null, HttpStatusCode.ServiceUnavailable));

		IRenderedComponent<SchedulePage> page = Render<SchedulePage>();

		page.WaitForAssertion(() => Assert.Contains("could not be reached", page.Find("[data-testid=ui-state]").TextContent, StringComparison.Ordinal));
	}

	private static TimeZoneInfo Berlin() => TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");

	private static ScheduleSegmentResponse Segment(Guid userId, Guid? overrideId = null, Guid? replaced = null)
		=> new() { AssignmentGroupId = GroupId, UserId = userId, OverrideId = overrideId, ReplacedUserId = replaced, StartTime = Now, EndTime = Now.AddHours(8) };

	private static OverrideResponse Override(string createdBy = "Alice Doe")
		=> new()
		{
			Id = _overrideId,
			AssignmentGroupId = GroupId,
			ReplacedUserId = AliceId,
			UserId = BobId,
			StartTime = Now,
			EndTime = Now.AddHours(8),
			CreatedAt = Now,
			CreatedBy = createdBy
		};

	private static void Fill(IRenderedComponent<SchedulePage> page, Guid userId, string from, string to)
	{
		page.Find("[data-testid=override-user]").Change(userId.ToString());
		page.Find("[data-testid=override-from]").Change(from);
		page.Find("[data-testid=override-to]").Change(to);
	}

	private void Returns(ScheduleSegmentResponse[] segments, params OverrideResponse[] overrides)
		=> Api.Returns(nameof(IOpsRotaPlusApiClient.GetScheduleAsync), FakeApi.Items(segments))
			.Returns(nameof(IOpsRotaPlusApiClient.ListOverridesAsync), FakeApi.Items(overrides));

	private IRenderedComponent<SchedulePage> OpenForm(params string[] policies) => OpenForm(TimeZoneInfo.Utc, policies);

	private IRenderedComponent<SchedulePage> OpenForm(TimeZoneInfo zone, params string[] policies)
	{
		Grant([OpsRotaPlusApiPolicyNames.READ, .. policies]);
		Returns([]);
		IRenderedComponent<SchedulePage> page = Render<SchedulePage>(parameters => parameters.AddCascadingValue(BrowserTimeZone.CASCADE_NAME, zone));
		page.WaitForAssertion(() => page.Find("[data-testid=override-save]"));
		return page;
	}

	private CreateOverrideRequest Sent() => (CreateOverrideRequest)Api.Calls.Single(static call => call.Name == CREATE).Arguments[0]!;
}
