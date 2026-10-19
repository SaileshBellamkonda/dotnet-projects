// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Claims;

using Bunit.TestDoubles;

using GoldBull.Workflow.Ui.Services;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Workflow.Ui;

/// <summary>
/// Covers the entry page: the base address and <c>&lt;base&gt;/hubs</c> lead to the hub the user last used, else to the
/// configured one, and to nothing else.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WorkflowEntryPageTests : WorkflowUiTestContext
{
	private readonly FakeUiPreferenceStore _preferences = new();

	/// <summary>Gives the page the preferences the test can look into.</summary>
	public WorkflowEntryPageTests() => Services.AddScoped<IUiPreferenceStore>(_ => _preferences);

	private NavigationManager Navigation => Services.GetRequiredService<NavigationManager>();

	[Theory]
	[InlineData("workflow")]
	[InlineData("workflow/hubs")]
	public void TheEntryAddresses_LeadToTheConfiguredHub_WhenNothingIsRemembered(string address)
	{
		IRenderedComponent<Router> cut = this.RenderRoute(address);

		cut.WaitForAssertion(() => Assert.Equal("http://localhost/workflow/hubs/default", Navigation.Uri));
	}

	[Theory]
	[InlineData("workflow")]
	[InlineData("workflow/hubs")]
	public async Task TheEntryAddresses_LeadToTheHubTheUserLastUsed(string address)
	{
		ListsHubs("default", "orders");
		await LastHubStorage.TryWriteAsync(_preferences, await UserAsync(), "orders", Xunit.TestContext.Current.CancellationToken);

		IRenderedComponent<Router> cut = this.RenderRoute(address);

		cut.WaitForAssertion(() => Assert.Equal("http://localhost/workflow/hubs/orders", Navigation.Uri));
	}

	[Fact]
	public async Task ARememberedNameThatNeedsEscaping_IsEscapedInTheAddress()
	{
		ListsHubs("default", "my hub#1");
		await LastHubStorage.TryWriteAsync(_preferences, await UserAsync(), "my hub#1", Xunit.TestContext.Current.CancellationToken);

		IRenderedComponent<Router> cut = this.RenderRoute("workflow");

		cut.WaitForAssertion(() => Assert.Equal("http://localhost/workflow/hubs/my%20hub%231", Navigation.Uri));
	}

	[Fact]
	public async Task ARememberedValueThatIsNoHub_IsIgnored()
	{
		UiPreferenceKey<string> key = LastHubStorage.KeyFor(await UserAsync())!;
		_preferences.Values[$"{key.Namespace}.{key.Name}"] = "\"..\"";

		IRenderedComponent<Router> cut = this.RenderRoute("workflow");

		cut.WaitForAssertion(() => Assert.Equal("http://localhost/workflow/hubs/default", Navigation.Uri));
	}

	[Fact]
	public void AnAnonymousUser_GoesToTheConfiguredHub()
	{
		Authorization.SetNotAuthorized();

		IRenderedComponent<Router> cut = this.RenderRoute("workflow");

		cut.WaitForAssertion(() => Assert.Equal("http://localhost/workflow/hubs/default", Navigation.Uri));
		Assert.Empty(_preferences.Reads);
	}

	[Fact]
	public async Task AFailingStore_GoesToTheConfiguredHub()
	{
		await LastHubStorage.TryWriteAsync(_preferences, await UserAsync(), "orders", Xunit.TestContext.Current.CancellationToken);
		_preferences.FailReads = true;

		IRenderedComponent<Router> cut = this.RenderRoute("workflow");

		cut.WaitForAssertion(() => Assert.Equal("http://localhost/workflow/hubs/default", Navigation.Uri));
	}

	[Fact]
	public void TheRedirect_ReplacesTheEntryInTheHistory_AndAsksTheApiForTheHubListOnly()
	{
		IRenderedComponent<Router> cut = this.RenderRoute("workflow");

		cut.WaitForAssertion(() => Assert.Equal("http://localhost/workflow/hubs/default", Navigation.Uri));
		BunitNavigationManager fake = Assert.IsType<BunitNavigationManager>(Navigation);
		Assert.True(fake.History.First().Options.ReplaceHistoryEntry);
		Assert.Equal("hubs", ApiClient.Calls[0]);
		Assert.Single(ApiClient.Calls, static call => call == "hubs");
	}

	[Fact]
	public void AUserAllowedOnlyAnotherHub_IsNotLedToTheConfiguredOne()
	{
		ListsHubs("orders");

		IRenderedComponent<Router> cut = this.RenderRoute("workflow");

		cut.WaitForAssertion(() => Assert.Equal("http://localhost/workflow/hubs/orders", Navigation.Uri));
	}

	[Fact]
	public async Task ARememberedHubTheUserMayNoLongerUse_IsNotFollowed()
	{
		ListsHubs("default", "billing");
		await LastHubStorage.TryWriteAsync(_preferences, await UserAsync(), "orders", Xunit.TestContext.Current.CancellationToken);

		IRenderedComponent<Router> cut = this.RenderRoute("workflow");

		cut.WaitForAssertion(() => Assert.Equal("http://localhost/workflow/hubs/default", Navigation.Uri));
	}

	[Fact]
	public void AUserWithNoHub_SeesTheyHaveNoAccess_AndIsNotRedirected()
	{
		ListsHubs();

		IRenderedComponent<Router> cut = this.RenderRoute("workflow");

		cut.WaitForAssertion(() => Assert.Contains("No access to task hubs", cut.Markup, StringComparison.Ordinal));
		Assert.Equal("http://localhost/workflow", Navigation.Uri);
		Assert.Single(cut.FindAll("[data-testid=ui-state]"));
	}

	[Theory]
	[InlineData(HttpStatusCode.Forbidden)]
	[InlineData(HttpStatusCode.ServiceUnavailable)]
	public async Task WhenTheListIsNotAvailable_TheUserGoesToTheRememberedHub_ElseTheConfiguredOne(HttpStatusCode status)
	{
		ApiClient.ListHubsResponse = FakeWorkflowApiClient.Failed<HubListResponse>(status);
		await LastHubStorage.TryWriteAsync(_preferences, await UserAsync(), "orders", Xunit.TestContext.Current.CancellationToken);

		IRenderedComponent<Router> cut = this.RenderRoute("workflow");

		cut.WaitForAssertion(() => Assert.Equal("http://localhost/workflow/hubs/orders", Navigation.Uri));
	}

	[Fact]
	public void TheOldHubLessAddresses_AnswerNothing()
	{
		Assert.Contains("Not found", this.RenderRoute("workflow/instances").Markup, StringComparison.Ordinal);
		Assert.Contains("Not found", this.RenderRoute("workflow/hubs/default/nope").Markup, StringComparison.Ordinal);
	}

	[Fact]
	public void TheEntryPage_ShowsALoadingStateWhileItRedirects_AndIsOnlyForSignedInUsers()
	{
		Assert.Contains(
			typeof(WorkflowEntryPage).GetCustomAttributes(inherit: false),
			static attribute => attribute is Microsoft.AspNetCore.Authorization.AuthorizeAttribute);

		IRenderedComponent<WorkflowEntryPage> cut = Render<WorkflowEntryPage>();

		Assert.NotEmpty(cut.FindAll("[data-testid=ui-state]"));
	}

	[Fact]
	public async Task APageThatWasLeftWhileThePreferenceWasRead_LeadsNowhere()
	{
		TaskCompletionSource held = new(TaskCreationOptions.RunContinuationsAsynchronously);
		_preferences.HeldReads = held.Task;
		// The list is known by now, as the switcher of the header has read it.
		_ = await Services.GetRequiredService<WorkflowHubAccess>().GetAsync(Xunit.TestContext.Current.CancellationToken);
		IRenderedComponent<WorkflowEntryPage> cut = Render<WorkflowEntryPage>();
		Assert.NotEmpty(_preferences.Reads);

		await DisposeComponentsAsync();
		held.SetResult();
		await Task.Delay(TimeSpan.FromMilliseconds(100), Xunit.TestContext.Current.CancellationToken);

		Assert.Equal("http://localhost/", Navigation.Uri);
	}

	private void ListsHubs(params string[] hubs)
		=> ApiClient.ListHubsResponse = FakeWorkflowApiClient.Ok(new HubListResponse { Hubs = [.. hubs.Select(static hub => new HubResponse { Name = hub })] });

	private async Task<ClaimsPrincipal> UserAsync()
		=> (await Services.GetRequiredService<AuthenticationStateProvider>().GetAuthenticationStateAsync().ConfigureAwait(true)).User;
}
