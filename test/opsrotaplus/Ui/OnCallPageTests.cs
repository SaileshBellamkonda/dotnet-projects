// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

using GoldBull.OpsRotaPlus.Ui.Pages;

namespace GoldBull.OpsRotaPlus.Ui;

/// <summary>The screen that shows who is on call now.</summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class OnCallPageTests : OpsRotaPlusUiTestContext
{
	private static readonly Guid _empty = Guid.Parse("22222222-2222-3333-4444-555555555555");

	[Fact]
	public void OnCall_ShowsEachActiveGroupWithWhoIsOnCallAndUntilWhen()
	{
		Api.Returns(nameof(IOpsRotaPlusApiClient.ListAssignmentGroupsAsync),
				FakeApi.Items(Group(GroupId, "network"), Group(_empty, "storage"), Group(Guid.NewGuid(), "retired", active: false)))
			.Returns(nameof(IOpsRotaPlusApiClient.ListOnCallAsync), FakeApi.Items(OnCall(AliceId)));

		IRenderedComponent<OnCallPage> page = Render<OnCallPage>();

		page.WaitForAssertion(() => Assert.Equal(2, page.FindAll("[data-testid=oncall-group]").Count));
		IReadOnlyList<AngleSharp.Dom.IElement> groups = page.FindAll("[data-testid=oncall-group]");
		Assert.Contains("network", groups[0].TextContent, StringComparison.Ordinal);
		Assert.Contains("Alice Doe", groups[0].QuerySelector("[data-testid=oncall-person]")!.TextContent, StringComparison.Ordinal);
		Assert.Contains("2026-03-01 16:00", groups[0].TextContent, StringComparison.Ordinal);
		Assert.NotNull(groups[1].QuerySelector("[data-testid=oncall-nobody]"));
		Assert.DoesNotContain("retired", page.Markup, StringComparison.Ordinal);
	}

	[Fact]
	public void OnCall_AHandOver_SaysWhosePlaceIsTaken()
	{
		Api.Returns(nameof(IOpsRotaPlusApiClient.ListOnCallAsync), FakeApi.Items(OnCall(BobId) with { OverrideId = Guid.NewGuid(), ReplacedUserId = AliceId }));

		IRenderedComponent<OnCallPage> page = Render<OnCallPage>();

		page.WaitForAssertion(() => Assert.Contains("Alice Doe", page.Find("[data-testid=oncall-override]").TextContent, StringComparison.Ordinal));
		Assert.Contains("Bob Roe", page.Find("[data-testid=oncall-person]").TextContent, StringComparison.Ordinal);
	}

	[Fact]
	public void OnCall_ReadsEveryPageOfTheLists()
	{
		AssignmentGroupResponse[] first = [.. Enumerable.Range(0, 500).Select(static index => Group(Guid.NewGuid(), $"group-{index:D3}"))];
		Api.Returns(nameof(IOpsRotaPlusApiClient.ListAssignmentGroupsAsync),
			arguments => (int?)arguments[0] is null or 0 ? FakeApi.Items(first) : FakeApi.Items(Group(GroupId, "last")));

		IRenderedComponent<OnCallPage> page = Render<OnCallPage>();

		page.WaitForAssertion(() => Assert.Equal(501, page.FindAll("[data-testid=oncall-group]").Count));
	}

	[Theory]
	[InlineData(HttpStatusCode.InternalServerError, "could not be reached")]
	[InlineData(HttpStatusCode.Forbidden, "permission")]
	public void OnCall_WhenTheApiRefuses_SaysSo(HttpStatusCode status, string words)
	{
		Api.Returns(nameof(IOpsRotaPlusApiClient.ListOnCallAsync), FakeApi.Answer<ListResponse<OnCallResponse>>(null, status));

		IRenderedComponent<OnCallPage> page = Render<OnCallPage>();

		page.WaitForAssertion(() => Assert.Contains(words, page.Find("[data-testid=ui-state]").TextContent, StringComparison.Ordinal));
	}

	[Fact]
	public void OnCall_WhenTheCallFails_SaysTheApiCannotBeReachedAndTriesAgain()
	{
		int calls = 0;
		Api.Waits(nameof(IOpsRotaPlusApiClient.ListOnCallAsync), _ => ++calls == 1
			? Task.FromException<object>(new HttpRequestException("no route to host 10.0.0.1"))
			: Task.FromResult<object>(FakeApi.Items(OnCall(AliceId))));

		IRenderedComponent<OnCallPage> page = Render<OnCallPage>();

		page.WaitForAssertion(() => Assert.Contains("could not be reached", page.Markup, StringComparison.Ordinal));
		Assert.DoesNotContain("10.0.0.1", page.Markup, StringComparison.Ordinal);
		page.Find("[data-testid=ui-state-retry]").Click();
		page.WaitForAssertion(() => Assert.Contains("Alice Doe", page.Markup, StringComparison.Ordinal));
	}

	private static OnCallResponse OnCall(Guid userId)
		=> new() { AssignmentGroupId = GroupId, UserId = userId, ShiftId = Guid.NewGuid(), Priority = 1, StartTime = Now, EndTime = Now.AddHours(8), IsVirtual = false };
}
