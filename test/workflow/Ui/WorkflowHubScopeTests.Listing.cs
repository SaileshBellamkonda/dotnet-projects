// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Claims;

using GoldBull.Workflow.Ui.Services;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Workflow.Ui;

public sealed partial class WorkflowHubScopeTests
{
	[Fact]
	public void TheScope_ListsTheHubsOnce_AndHasNoHubChoiceOfItsOwn()
	{
		ListsHubs("default", "orders");

		IRenderedComponent<WorkflowHubScope> withHub = RenderScope("orders");
		IRenderedComponent<WorkflowHubScope> withoutHub = RenderScope(hub: null);

		Assert.Empty(withHub.FindAll("[data-testid=wf-hub-choice]"));
		Assert.Empty(withoutHub.FindAll("[data-testid=wf-hub-choice]"));
		Assert.Single(ApiClient.Calls, static call => call == "hubs");
	}

	[Fact]
	public void AUserWithNoHub_IsToldSo_OnEveryPage_AndNothingIsAskedButTheList()
	{
		ListsHubs();

		IRenderedComponent<WorkflowHubScope> withHub = RenderScope("orders");
		Assert.Equal(["hubs"], ApiClient.Calls);
		IRenderedComponent<WorkflowHubScope> withoutHub = RenderScope(hub: null);

		foreach (IRenderedComponent<WorkflowHubScope> cut in new[] { withHub, withoutHub })
		{
			Assert.Equal("No access to task hubs", Assert.Single(cut.FindAll("h1")).TextContent.Trim());
			Assert.Contains("You are signed in as operator, but no task hub is available to you. Ask an administrator for access.", cut.Markup, StringComparison.Ordinal);
		}

		Assert.Empty(_seen);
	}

	[Fact]
	public void AHubTheListDoesNotHold_IsNotAllowed_NotSelected_AndNothingCarriesIt()
	{
		ListsHubs("billing", "default");

		IRenderedComponent<WorkflowHubScope> cut = RenderScope("orders");

		Assert.Equal("Task hub not available", Assert.Single(cut.FindAll("h1")).TextContent.Trim());
		Assert.Contains("Task hub 'orders' does not exist, or you do not have access to it.", cut.Markup, StringComparison.Ordinal);
		Assert.Equal(["workflow/hubs/billing", "workflow/hubs/default"], cut.FindAll("[data-testid=ui-state] a").Select(static link => link.GetAttribute("href")).Order(StringComparer.Ordinal));
		Assert.Empty(_seen);
		Assert.NotEqual("orders", Hubs.Current);
		// The refused hub is never selected; the hub of the user is, which the configured one is while the list holds it.
		Assert.Equal("default", Hubs.Current);
		Assert.Equal(["hubs"], ApiClient.Calls);
	}

	[Fact]
	public async Task AHubTheListDoesNotHold_SelectsTheHubOfTheUser_SoTheMenuAsksThatHubAndNeverTheRefusedOne()
	{
		// The configured hub is not the user's either: the first listed one is.
		ListsHubs("billing", "orders");
		ApiClient.GetEntrypointResponse = FakeWorkflowApiClient.Ok(new EntrypointResponse { TaskHub = "billing", Features = new Dictionary<string, bool>(StringComparer.Ordinal), Authorized = WorkflowApiPolicyNames.All.ToDictionary(static policy => policy, static _ => true, StringComparer.Ordinal) });

		IRenderedComponent<WorkflowHubScope> cut = RenderScope("secret");

		Assert.Equal("Task hub not available", Assert.Single(cut.FindAll("h1")).TextContent.Trim());
		Assert.Equal("billing", Hubs.Current);
		Assert.Equal("secret", Hubs.RefusedAddressHub);
		Assert.Empty(_seen);

		// What the menu does: it asks the permissions of the selected hub.
		IUiPermissionProvider menu = Services.GetServices<IUiPermissionProvider>().Single(static provider => provider.ModuleId == WorkflowUiModule.ID);
		Assert.True(await menu.IsGrantedAsync(WorkflowUiPermissions.HUB, Xunit.TestContext.Current.CancellationToken));
		Assert.Contains("entrypoint:billing", ApiClient.Calls);
		Assert.DoesNotContain(ApiClient.Calls, static call => call.Contains("secret", StringComparison.Ordinal) || call.Contains("default", StringComparison.Ordinal));
	}

	[Fact]
	public async Task AHubTheListDoesNotHold_SelectsTheRememberedHub_WhenItIsListed()
	{
		ListsHubs("billing", "orders");
		await LastHubStorage.TryWriteAsync(_preferences, await UserAsync(), "orders", Xunit.TestContext.Current.CancellationToken);

		_ = RenderScope("secret");

		Assert.Equal("orders", Hubs.Current);
		Assert.Empty(_seen);
	}

	[Fact]
	public async Task AHubTheListDoesNotHold_SelectsTheRememberedHubOverTheListedConfiguredOne_WhenTheTabHasNoSelection()
	{
		ListsHubs("default", "orders");
		await LastHubStorage.TryWriteAsync(_preferences, await UserAsync(), "orders", Xunit.TestContext.Current.CancellationToken);
		Assert.False(Hubs.HasSelection);

		_ = RenderScope("secret");

		Assert.Equal("orders", Hubs.Current);
		Assert.Equal("secret", Hubs.RefusedAddressHub);
		Assert.Empty(_seen);
	}

	[Fact]
	public async Task AHubTheListDoesNotHold_IgnoresARememberedHubThatIsNotListed()
	{
		ListsHubs("billing", "orders");
		await LastHubStorage.TryWriteAsync(_preferences, await UserAsync(), "gone", Xunit.TestContext.Current.CancellationToken);

		_ = RenderScope("secret");

		Assert.Equal("billing", Hubs.Current);
	}

	[Fact]
	public void AHubTheListDoesNotHold_KeepsASelectionOfTheTabThatTheListHolds()
	{
		ListsHubs("billing", "orders");
		Hubs.Select("orders");

		_ = RenderScope("secret");

		Assert.Equal("orders", Hubs.Current);
	}

	[Fact]
	public void AHubTheListDoesNotHold_ReplacesASelectionThatTheListDoesNotHold()
	{
		ListsHubs("billing", "orders");
		Hubs.Select("stale");

		_ = RenderScope("secret");

		Assert.Equal("billing", Hubs.Current);
	}

	[Fact]
	public void AHubTheListHolds_IsNotMarkedRefused()
	{
		ListsHubs("billing", "secret");

		_ = RenderScope("secret");

		Assert.Null(Hubs.RefusedAddressHub);
		Assert.Equal("secret", Hubs.Current);
	}

	[Fact]
	public void AnEmptyList_SelectsNothing()
	{
		ListsHubs();

		_ = RenderScope("secret");

		Assert.False(Hubs.HasSelection);
		Assert.Equal("default", Hubs.Current);
	}

	[Theory]
	[InlineData(HttpStatusCode.Forbidden)]
	[InlineData(HttpStatusCode.NotFound)]
	public void AHubThatRefusesItsDiscovery_IsNotAllowed_AndNoPageRequestIsSent(HttpStatusCode status)
	{
		ListsHubs();
		ApiClient.ListHubsResponse = FakeWorkflowApiClient.Failed<HubListResponse>(HttpStatusCode.Forbidden);
		ApiClient.GetEntrypointResponse = FakeWorkflowApiClient.Failed<EntrypointResponse>(status);

		IRenderedComponent<WorkflowHubScope> cut = RenderScope("orders");

		Assert.Equal("Task hub not available", Assert.Single(cut.FindAll("h1")).TextContent.Trim());
		Assert.Empty(_seen);
		Assert.Equal(["hubs", "entrypoint:orders"], ApiClient.Calls);
	}

	[Theory]
	[InlineData(HttpStatusCode.Forbidden)]
	[InlineData(HttpStatusCode.NotFound)]
	public void AListedHubThatRefusesItsDiscovery_MeansTheScopesAreMissing_SoNoHub(HttpStatusCode status)
	{
		ListsHubs("orders");
		ApiClient.GetEntrypointResponse = FakeWorkflowApiClient.Failed<EntrypointResponse>(status);

		IRenderedComponent<WorkflowHubScope> cut = RenderScope("orders");

		Assert.Equal("No access to task hubs", Assert.Single(cut.FindAll("h1")).TextContent.Trim());
		Assert.Empty(_seen);
		Assert.Equal(["hubs", "entrypoint:orders"], ApiClient.Calls);
	}

	[Fact]
	public void WithoutAList_TheDiscoveryOfTheAddressHubDecides_AndAnyHubThatAnswersIsShown()
	{
		ApiClient.ListHubsResponse = FakeWorkflowApiClient.Failed<HubListResponse>(HttpStatusCode.Forbidden);

		RenderScope("elsewhere");

		Assert.Equal(["elsewhere"], _seen);
		Assert.Contains("entrypoint:elsewhere", ApiClient.Calls);
	}

	[Theory]
	[InlineData(HttpStatusCode.Unauthorized)]
	[InlineData(HttpStatusCode.ServiceUnavailable)]
	public void ADiscoveryThatCannotBeRead_IsNeverShownAsUnauthorized_ThePageSaysIt(HttpStatusCode status)
	{
		ApiClient.GetEntrypointResponse = FakeWorkflowApiClient.Failed<EntrypointResponse>(status);

		IRenderedComponent<WorkflowHubScope> cut = RenderScope("orders");

		Assert.Equal(["orders"], _seen);
		Assert.DoesNotContain("Task hub not available", cut.Markup, StringComparison.Ordinal);
		Assert.DoesNotContain("No access to task hubs", cut.Markup, StringComparison.Ordinal);
	}

	[Fact]
	public void AConnectionThatFails_IsNeverShownAsUnauthorized()
	{
		ApiClient.GetEntrypointPending = Task.FromException<ApiResponse<EntrypointResponse>>(new HttpRequestException("The API is down."));

		IRenderedComponent<WorkflowHubScope> cut = RenderScope("orders");

		Assert.Equal(["orders"], _seen);
		Assert.DoesNotContain("Task hub not available", cut.Markup, StringComparison.Ordinal);
	}
}
