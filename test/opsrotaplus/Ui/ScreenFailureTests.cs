// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

using GoldBull.OpsRotaPlus.Ui.Pages;

namespace GoldBull.OpsRotaPlus.Ui;

/// <summary>What a configuration screen says when it cannot read what it shows.</summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ScreenFailureTests : OpsRotaPlusUiTestContext
{
	[Fact]
	public void TheSchedule_WithoutItsGroups_SaysSo()
		=> ShouldSayItCannotBeRead<SchedulePage>(nameof(IOpsRotaPlusApiClient.ListAssignmentGroupsAsync), Failed<AssignmentGroupResponse>());

	[Fact]
	public void TheLevels_WithoutTheirGroupsOrThemselves_SaySo()
	{
		ShouldSayItCannotBeRead<EscalationLevelPage>(nameof(IOpsRotaPlusApiClient.ListEscalationLevelsAsync), Failed<EscalationLevelResponse>());
		ShouldSayItCannotBeRead<EscalationLevelPage>(nameof(IOpsRotaPlusApiClient.ListAssignmentGroupsAsync), Failed<AssignmentGroupResponse>());
	}

	[Fact]
	public void TheTargets_SaySo()
		=> ShouldSayItCannotBeRead<SlaTargetPage>(nameof(IOpsRotaPlusApiClient.ListSlaTargetsAsync), Failed<SlaTargetResponse>());

	[Fact]
	public void TheRules_SaySo()
	{
		Grant(OpsRotaPlusApiPolicyNames.READ, OpsRotaPlusApiPolicyNames.ADMIN);
		ShouldSayItCannotBeRead<AutomationRulePage>(nameof(IOpsRotaPlusApiClient.ListAutomationRulesAsync), Failed<AutomationRuleResponse>());
	}

	[Fact]
	public void TheFeeds_SaySo()
		=> ShouldSayItCannotBeRead<CalendarFeedPage>(nameof(IOpsRotaPlusApiClient.ListCalendarFeedsAsync), Failed<CalendarFeedResponse>());

	private static ApiResponse<ListResponse<T>> Failed<T>() => FakeApi.Answer<ListResponse<T>>(null, HttpStatusCode.ServiceUnavailable);

	private void ShouldSayItCannotBeRead<TPage>(string member, object response)
		where TPage : Microsoft.AspNetCore.Components.IComponent
	{
		Api.Returns(member, response);

		IRenderedComponent<TPage> page = Render<TPage>();

		page.WaitForAssertion(() => Assert.Contains("could not be reached", page.Find("[data-testid=ui-state]").TextContent, StringComparison.Ordinal));
	}
}
