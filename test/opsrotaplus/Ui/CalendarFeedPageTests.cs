// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

using GoldBull.OpsRotaPlus.Ui.Pages;

namespace GoldBull.OpsRotaPlus.Ui;

/// <summary>The screen of calendar feeds: creating one, its address once, and revoking.</summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CalendarFeedPageTests : OpsRotaPlusUiTestContext
{
	private const string CREATE = nameof(IOpsRotaPlusApiClient.CreateCalendarFeedAsync);

	private const string ADDRESS = "https://rota.example.com/opsrotaplus/calendar/secret-token.ics";

	[Fact]
	public void Feeds_AreListed_AndThePageSaysWhatAnAddressMeans()
	{
		Returns(Feed("user", AliceId), Feed("group", GroupId) with { RevokedAt = Now });

		IRenderedComponent<CalendarFeedPage> page = Render<CalendarFeedPage>();

		page.WaitForAssertion(() => Assert.Equal(2, page.FindAll("[data-testid=feed-row]").Count));
		string[] rows = [.. page.FindAll("[data-testid=feed-row]").Select(static row => row.TextContent)];
		Assert.Contains("Alice Doe", rows[0], StringComparison.Ordinal);
		Assert.Contains("network", rows[1], StringComparison.Ordinal);
		Assert.Contains("Revoked", rows[1], StringComparison.Ordinal);
		Assert.Single(page.FindAll("[data-testid=feed-revoke]"));
		string about = page.Find("[data-testid=feed-about]").TextContent;
		Assert.Contains("shown once", about, StringComparison.Ordinal);
		Assert.Contains("Anyone who has the address can read the schedule", about, StringComparison.Ordinal);
		Assert.Contains("refresh slowly", about, StringComparison.Ordinal);
	}

	[Fact]
	public void WithoutTheManagePolicy_OnlyAnOwnFeedIsOffered_AndTheAddressIsShownOnce()
	{
		IRenderedComponent<CalendarFeedPage> page = Open(OpsRotaPlusApiPolicyNames.READ);

		Assert.Empty(page.FindAll("[data-testid=feed-kind], [data-testid=feed-subject]"));
		page.Find("[data-testid=feed-create]").Click();

		page.WaitForAssertion(() => Assert.Equal(ADDRESS, page.Find("[data-testid=feed-address]").GetAttribute("value")));
		CreateCalendarFeedRequest sent = Sent();
		Assert.Equal(("user", AliceId), (sent.SubjectKind, sent.SubjectId));

		page.Find("[data-testid=feed-hide]").Click();
		Assert.Empty(page.FindAll("[data-testid=feed-address]"));
		Assert.DoesNotContain("secret-token", page.Markup, StringComparison.Ordinal);
	}

	[Fact]
	public void TheAddress_IsGoneWithThePage()
	{
		IRenderedComponent<CalendarFeedPage> page = Open(OpsRotaPlusApiPolicyNames.READ);
		page.Find("[data-testid=feed-create]").Click();
		page.WaitForAssertion(() => Assert.NotNull(page.Instance.Address));
		CalendarFeedPage left = page.Instance;

		left.Dispose();

		Assert.Null(left.Address);
		IRenderedComponent<CalendarFeedPage> again = Render<CalendarFeedPage>();
		again.WaitForAssertion(() => again.Find("[data-testid=feed-create]"));
		Assert.DoesNotContain("secret-token", again.Markup, StringComparison.Ordinal);
	}

	[Fact]
	public void AManager_CreatesAFeedOfAnAssignmentGroup()
	{
		IRenderedComponent<CalendarFeedPage> page = Open(OpsRotaPlusApiPolicyNames.READ, OpsRotaPlusApiPolicyNames.MANAGE);

		page.Find("[data-testid=feed-kind]").Change("group");
		page.Find("[data-testid=feed-subject]").Change(GroupId.ToString());
		page.Find("[data-testid=feed-create]").Click();

		page.WaitForAssertion(() => Assert.Single(Api.Calls, static call => call.Name == CREATE));
		Assert.Equal(("group", GroupId), (Sent().SubjectKind, Sent().SubjectId));
	}

	[Fact]
	public void SomeoneWhoIsNoUserOfTheRota_IsOfferedNoFeed()
	{
		Api.Returns(nameof(IOpsRotaPlusApiClient.GetMeAsync), FakeApi.Answer(new MeResponse { UserId = null, Policies = [] }));
		Returns();

		IRenderedComponent<CalendarFeedPage> page = Render<CalendarFeedPage>();

		page.WaitForAssertion(() => Assert.Contains("not a user of the rota", page.Markup, StringComparison.Ordinal));
		Assert.Empty(page.FindAll("[data-testid=feed-create]"));
	}

	[Fact]
	public void Revoking_AsksFirst()
	{
		CalendarFeedResponse feed = Feed("user", AliceId);
		Returns(feed);
		IRenderedComponent<CalendarFeedPage> page = Render<CalendarFeedPage>();
		page.WaitForAssertion(() => page.Find("[data-testid=feed-revoke]"));

		page.Find("[data-testid=feed-revoke]").Click();
		Assert.DoesNotContain(Api.Calls, static call => call.Name == nameof(IOpsRotaPlusApiClient.RevokeCalendarFeedAsync));
		page.Find("[data-testid=feed-revoke-confirm]").Click();

		page.WaitForAssertion(() => Assert.Single(Api.Calls, static call => call.Name == nameof(IOpsRotaPlusApiClient.RevokeCalendarFeedAsync)));
		Assert.Equal(feed.Id, Api.Calls.Single(static call => call.Name == nameof(IOpsRotaPlusApiClient.RevokeCalendarFeedAsync)).Arguments[0]);
	}

	[Fact]
	public void AHostWithoutAPublicAddress_IsSaidSo()
	{
		Api.Returns(CREATE, FakeApi.Refused<CreatedCalendarFeedResponse>(
			HttpStatusCode.ServiceUnavailable, """{"title":"This host has no public address for calendar feeds."}"""));
		Returns();
		IRenderedComponent<CalendarFeedPage> page = Render<CalendarFeedPage>();
		page.WaitForAssertion(() => page.Find("[data-testid=feed-create]"));

		page.Find("[data-testid=feed-create]").Click();

		page.WaitForAssertion(() => Assert.Contains("no public address", page.Find("[data-testid=notice]").TextContent, StringComparison.Ordinal));
		Assert.Empty(page.FindAll("[data-testid=feed-address]"));
	}

	private static CalendarFeedResponse Feed(string kind, Guid subject)
		=> new() { Id = Guid.NewGuid(), SubjectKind = kind, SubjectId = subject, CreatedBy = "alice", CreatedAt = Now };

	private void Returns(params CalendarFeedResponse[] feeds)
		=> Api.Returns(nameof(IOpsRotaPlusApiClient.ListCalendarFeedsAsync), FakeApi.Items(feeds));

	private IRenderedComponent<CalendarFeedPage> Open(params string[] policies)
	{
		Grant(policies);
		Returns();
		Api.Returns(CREATE, FakeApi.Answer(new CreatedCalendarFeedResponse { Id = Guid.NewGuid(), Address = new Uri(ADDRESS) }));
		IRenderedComponent<CalendarFeedPage> page = Render<CalendarFeedPage>();
		page.WaitForAssertion(() => page.Find("[data-testid=feed-create]"));
		return page;
	}

	private CreateCalendarFeedRequest Sent() => (CreateCalendarFeedRequest)Api.Calls.Single(static call => call.Name == CREATE).Arguments[0]!;
}
