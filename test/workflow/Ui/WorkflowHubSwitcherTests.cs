// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Claims;

using AngleSharp.Dom;

using GoldBull.Workflow.Ui.Services;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Workflow.Ui;

/// <summary>
/// Covers the hub switcher of the header: when it shows, where choosing a hub leads, and what it does on a page that has no
/// hub in its address.
/// </summary>
/// <remarks>
/// The fake API lists one hub, <c>default</c>, and the test user is signed in, so a test that wants more lists them itself.
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WorkflowHubSwitcherTests : WorkflowUiTestContext
{
	private readonly FakeUiPreferenceStore _preferences = new();

	/// <summary>Gives the switcher the preferences the test can look into.</summary>
	public WorkflowHubSwitcherTests() => Services.AddScoped<IUiPreferenceStore>(_ => _preferences);

	private NavigationManager Navigation => Services.GetRequiredService<NavigationManager>();

	private WorkflowHubSelection Hubs => Services.GetRequiredService<WorkflowHubSelection>();

	[Fact]
	public void ForTwoHubs_TheSwitcherIsShown_WithTheListedHubsOnly()
	{
		ListsHubs("default", "other");

		IRenderedComponent<WorkflowHubSwitcher> cut = RenderSwitcher();

		Assert.Single(cut.FindAll("[data-testid=wf-hub-choice]"));
		cut.Find("[data-testid=wf-hub-choice]").Click();
		Assert.Equal(["default", "other"], cut.FindAll("[data-testid^=wf-hub-option-]").Select(static option => option.TextContent.Trim()));
	}

	[Fact]
	public void TheHubTheListDoesNotHold_IsNotInsertedIntoTheChoice()
	{
		ListsHubs("billing", "orders");
		Assert.Equal("default", Hubs.Current);

		IRenderedComponent<WorkflowHubSwitcher> cut = RenderSwitcher();
		cut.Find("[data-testid=wf-hub-choice]").Click();

		Assert.Equal(["billing", "orders"], cut.FindAll("[data-testid^=wf-hub-option-]").Select(static option => option.TextContent.Trim()));
	}

	[Theory]
	[InlineData("one")]
	[InlineData("none")]
	[InlineData("forbidden")]
	[InlineData("unavailable")]
	[InlineData("admin")]
	[InlineData("signed out")]
	public void ThereIsNothingToChoose_ForOneHub_NoHub_NoList_NoApi_TheTaskHubsPage_OrNoUser(string case_)
	{
		switch (case_)
		{
			case "one":
				ListsHubs("default");
				break;
			case "none":
				ListsHubs();
				break;
			case "forbidden":
				ApiClient.ListHubsResponse = FakeWorkflowApiClient.Failed<HubListResponse>(HttpStatusCode.Forbidden);
				break;
			case "unavailable":
				ApiClient.ListHubsResponse = FakeWorkflowApiClient.Failed<HubListResponse>(HttpStatusCode.ServiceUnavailable);
				break;
			case "admin":
				ListsHubs("default", "other");
				Navigation.NavigateTo("workflow/admin/hubs");
				break;
			default:
				ListsHubs("default", "other");
				Authorization.SetNotAuthorized();
				break;
		}

		IRenderedComponent<WorkflowHubSwitcher> cut = RenderSwitcher();

		Assert.Empty(cut.FindAll("[data-testid=wf-hub-choice]"));
		Assert.Empty(cut.Markup.Trim());
	}

	[Theory]
	[InlineData("workflow/hubs/default/instances/i-1?tab=log", "workflow/hubs/other/instances")]
	[InlineData("workflow/hubs/default/instances?status=Running", "workflow/hubs/other/instances")]
	[InlineData("workflow/hubs/default/instances", "workflow/hubs/other/instances")]
	[InlineData("workflow/hubs/default/start?from=i-1", "workflow/hubs/other/start")]
	[InlineData("workflow/hubs/default", "workflow/hubs/other")]
	[InlineData("workflow/hubs/default/runs", "workflow/hubs/other/runs")]
	[InlineData("workflow/hubs/default/workers", "workflow/hubs/other/workers")]
	[InlineData("workflow/hubs/default/limits", "workflow/hubs/other/limits")]
	[InlineData("workflow/hubs/default/entities/counter/a", "workflow/hubs/other/entities")]
	[InlineData("workflow/hubs/default/entities/cleanup", "workflow/hubs/other/entities/cleanup")]
	[InlineData("workflow/hubs/default/approvals/a-1", "workflow/hubs/other/approvals")]
	[InlineData("workflow/hubs/default/approvals", "workflow/hubs/other/approvals")]
	public async Task OnAHubbedPage_ChoosingAHub_NavigatesToTheMatchingPageOfThatHub_AndSelectsNothing(string from, string to)
	{
		ListsHubs("default", "other");
		Navigation.NavigateTo(from);
		IRenderedComponent<WorkflowHubSwitcher> cut = RenderSwitcher();

		await Choose(cut, "other").ConfigureAwait(true);

		Assert.Equal("http://localhost/" + to, Navigation.Uri);
		Assert.False(Hubs.HasSelection);
		Assert.Equal("default", Hubs.Current);
		Assert.Empty(_preferences.Writes);
	}

	[Fact]
	public async Task AHubThatNeedsEscaping_IsEscapedInTheAddress()
	{
		ListsHubs("default", "my hub#1");
		Navigation.NavigateTo("workflow/hubs/default/instances/i-1");
		IRenderedComponent<WorkflowHubSwitcher> cut = RenderSwitcher();

		await Choose(cut, "my hub#1").ConfigureAwait(true);

		Assert.Equal("http://localhost/workflow/hubs/my%20hub%231/instances", Navigation.Uri);
	}

	[Theory]
	[InlineData("workflow/admin/keys")]
	[InlineData("workflow/admin/maintenance")]
	[InlineData("workflow/somewhere/else")]
	public async Task OnAPageWithoutAHub_ChoosingAHub_OnlySelectsIt_AndRemembersIt(string address)
	{
		ListsHubs("default", "other");
		Navigation.NavigateTo(address);
		string before = Navigation.Uri;
		IRenderedComponent<WorkflowHubSwitcher> cut = RenderSwitcher();

		await Choose(cut, "other").ConfigureAwait(true);

		Assert.Equal(before, Navigation.Uri);
		Assert.Equal("other", Hubs.Current);
		Assert.True(Hubs.HasSelection);
		cut.WaitForAssertion(() => Assert.Single(_preferences.Writes));
		Assert.Equal("other", await LastHubStorage.TryReadAsync(_preferences, await UserAsync(), Xunit.TestContext.Current.CancellationToken));
	}

	[Fact]
	public void TheChoice_ShowsTheHeldHub()
	{
		ListsHubs("default", "other");
		Hubs.Select("other");

		IRenderedComponent<WorkflowHubSwitcher> cut = RenderSwitcher();

		Assert.Equal("other", cut.Find("[data-testid=wf-hub-choice]").TextContent.Trim());
	}

	[Fact]
	public async Task SelectingAnotherHub_ReadsItAndAsksForItsPermissions_ThroughTheSwitcherAndTheRouter()
	{
		ListsHubs("default", "other");
		ApiClient.ListWorkflowsResponse = FakeWorkflowApiClient.Ok(new WorkflowPageResponse
		{
			Instances =
			[
				new WorkflowInstanceResponse { InstanceId = "i-1", Name = "Order", Status = "Completed", CreatedTime = DateTimeOffset.UtcNow, LastUpdatedTime = DateTimeOffset.UtcNow },
			],
		});
		OfferFeatures([WorkflowApiFeatureNames.HUB_LIST, WorkflowApiFeatureNames.WORKFLOW_PURGE]);
		IRenderedComponent<Router> page = this.RenderRoute("workflow/hubs/default/instances");
		page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll("[role=checkbox]")));
		IRenderedComponent<WorkflowHubSwitcher> cut = RenderSwitcher();

		// The other hub lets this user purge nothing.
		OfferFeatures([WorkflowApiFeatureNames.HUB_LIST, WorkflowApiFeatureNames.WORKFLOW_PURGE], WorkflowApiPolicyNames.WORKFLOWS_PURGE);
		await Choose(cut, "other").ConfigureAwait(true);

		page.WaitForAssertion(() => Assert.Contains("list:other", ApiClient.Calls));
		Assert.Contains("entrypoint:other", ApiClient.Calls);
		page.WaitForAssertion(() => Assert.Empty(page.FindAll("[role=checkbox]")));
		Assert.Equal("other", Hubs.Current);
	}

	[Fact]
	public void AfterAReadThatFailed_TheSwitcherAppearsOnTheNextNavigation()
	{
		ApiClient.ListHubsResponse = FakeWorkflowApiClient.Failed<HubListResponse>(HttpStatusCode.ServiceUnavailable);
		IRenderedComponent<WorkflowHubSwitcher> cut = RenderSwitcher();
		Assert.Empty(cut.Markup.Trim());

		ListsHubs("default", "other");
		Navigation.NavigateTo("workflow/hubs/default/instances");

		cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=wf-hub-choice]")));
	}

	[Fact]
	public void ANavigation_DoesNotReadAListThatIsThereAgain()
	{
		ListsHubs("default", "other");
		IRenderedComponent<WorkflowHubSwitcher> cut = RenderSwitcher();

		Navigation.NavigateTo("workflow/hubs/default/instances");
		Navigation.NavigateTo("workflow/hubs/default/runs");

		cut.WaitForAssertion(() => Assert.Single(ApiClient.Calls, static call => call == "hubs"));
		Assert.Single(cut.FindAll("[data-testid=wf-hub-choice]"));
	}

	[Fact]
	public void ASignOut_TakesTheNamesAway_AndTheNextUserIsToldTheirOwn()
	{
		ListsHubs("default", "other");
		IRenderedComponent<WorkflowHubSwitcher> cut = RenderSwitcher();
		Assert.Single(cut.FindAll("[data-testid=wf-hub-choice]"));

		Authorization.SetNotAuthorized();

		cut.WaitForAssertion(() => Assert.Empty(cut.Markup.Trim()));

		ListsHubs("billing", "orders");
		Authorization.SetAuthorized("another");

		cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=wf-hub-choice]")));
		cut.Find("[data-testid=wf-hub-choice]").Click();
		Assert.Equal(["billing", "orders"], cut.FindAll("[data-testid^=wf-hub-option-]").Select(static option => option.TextContent.Trim()));
	}

	[Fact]
	public async Task OnAPageWhoseHubIsRefused_ChoosingTheHubItShows_NavigatesToThatHub()
	{
		ListsHubs("default", "other");
		Navigation.NavigateTo("workflow/hubs/somebody-elses/instances");
		IRenderedComponent<WorkflowHubSwitcher> cut = RenderSwitcher();
		Assert.Equal("default", Hubs.Current);

		await Choose(cut, "default").ConfigureAwait(true);

		Assert.Equal("http://localhost/workflow/hubs/default/instances", Navigation.Uri);
	}

	[Fact]
	public async Task OnAHubbedPage_ChoosingTheHubOfTheAddress_StaysWhereItIs()
	{
		ListsHubs("default", "other");
		Navigation.NavigateTo("workflow/hubs/other/instances/i-1");
		IRenderedComponent<WorkflowHubSwitcher> cut = RenderSwitcher();
		Hubs.Select("default");

		await Choose(cut, "other").ConfigureAwait(true);

		Assert.Equal("http://localhost/workflow/hubs/other/instances/i-1", Navigation.Uri);
	}

	private IRenderedComponent<WorkflowHubSwitcher> RenderSwitcher()
	{
		// The fake answers at once, so what the switcher shows is settled when the render returns.
		return Render<WorkflowHubSwitcher>();
	}

	private static async Task Choose(IRenderedComponent<WorkflowHubSwitcher> cut, string hub)
	{
		await cut.Find("[data-testid=wf-hub-choice]").ClickAsync().ConfigureAwait(true);
		await cut.Find($"[data-testid='wf-hub-option-{hub}']").ClickAsync().ConfigureAwait(true);
	}

	private void ListsHubs(params string[] hubs)
		=> ApiClient.ListHubsResponse = FakeWorkflowApiClient.Ok(new HubListResponse { Hubs = [.. hubs.Select(static name => new HubResponse { Name = name })] });

	private async Task<ClaimsPrincipal> UserAsync()
		=> (await Services.GetRequiredService<AuthenticationStateProvider>().GetAuthenticationStateAsync().ConfigureAwait(true)).User;
}
