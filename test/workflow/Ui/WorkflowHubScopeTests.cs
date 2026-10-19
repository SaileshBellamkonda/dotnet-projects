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

/// <summary>
/// Covers how the scope of the screens finds its task hub: from the address when it has one, else from the selection, the
/// hub the user last used or the configured one, and what it remembers.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WorkflowHubScopeTests : WorkflowUiTestContext
{
	private readonly FakeUiPreferenceStore _preferences = new();
	private readonly List<string> _seen = [];

	/// <summary>Gives the scope the preferences the test can look into.</summary>
	/// <remarks>
	/// The API refuses the list of hubs unless a test lists some, so that the discovery of the hub in the address decides and
	/// the tests that walk other names are not turned away; the tests of the gate list hubs themselves.
	/// </remarks>
	public WorkflowHubScopeTests()
	{
		Services.AddScoped<IUiPreferenceStore>(_ => _preferences);
		ApiClient.ListHubsResponse = FakeWorkflowApiClient.Failed<HubListResponse>(HttpStatusCode.Forbidden);
	}

	private WorkflowHubSelection Hubs => Services.GetRequiredService<WorkflowHubSelection>();

	[Fact]
	public void AHubbedAddress_SelectsItsHubBeforeTheContentExists()
	{
		IRenderedComponent<WorkflowHubScope> cut = RenderScope("orders");

		Assert.Equal(["orders"], _seen);
		Assert.Equal("orders", Hubs.Current);
		Assert.Empty(cut.FindAll("[data-testid=ui-state]"));
	}

	[Fact]
	public void AHubbedAddressWithTheConfiguredHub_ReadsTheConfiguredHub()
	{
		RenderScope("default");

		Assert.Equal(["default"], _seen);
	}

	[Fact]
	public void ASecondParameterSetWithAnotherHub_BuildsTheContentAgain()
	{
		IRenderedComponent<WorkflowHubScope> cut = RenderScope("h2");

		cut.Render(parameters => Parameters(parameters, "h3"));

		Assert.Equal(["h2", "h3"], _seen);
		Assert.Equal("h3", Hubs.Current);
	}

	[Fact]
	public void ASecondParameterSetWithTheSameHub_KeepsTheContent()
	{
		IRenderedComponent<WorkflowHubScope> cut = RenderScope("h2");

		cut.Render(parameters => Parameters(parameters, "h2"));

		Assert.Equal(["h2"], _seen);
	}

	[Theory]
	[InlineData("..")]
	[InlineData(".")]
	[InlineData("a/b")]
	[InlineData("a\\b")]
	[InlineData("a\u0001b")]
	public void AnInvalidHub_ShowsTheMessage_SelectsNothing_AndReachesNoApi(string hub)
	{
		IRenderedComponent<WorkflowHubScope> cut = RenderScope(hub);

		Assert.Contains("Task hub not available", cut.Markup, StringComparison.Ordinal);
		Assert.Contains("does not exist, or you do not have access to it.", cut.Markup, StringComparison.Ordinal);
		Assert.Empty(_seen);
		Assert.False(Hubs.HasSelection);
		Assert.Equal("default", Hubs.Current);
		Assert.Equal(["hubs"], ApiClient.Calls);
		Assert.Empty(_preferences.Writes);
	}

	[Fact]
	public void AHubOf256Characters_IsRefused()
	{
		IRenderedComponent<WorkflowHubScope> cut = RenderScope(new string('h', 256));

		Assert.Contains("Task hub not available", cut.Markup, StringComparison.Ordinal);
		Assert.Empty(_seen);
		Assert.Equal(["hubs"], ApiClient.Calls);
	}

	[Fact]
	public void TheMessage_NamesTheHub()
	{
		IRenderedComponent<WorkflowHubScope> cut = RenderScope("..");

		Assert.Contains("Task hub '..' does not exist, or you do not have access to it.", cut.Find("[data-testid=ui-state]").TextContent, StringComparison.Ordinal);
	}

	[Fact]
	public void AnInvalidHubThatBecomesValid_ShowsTheContent()
	{
		IRenderedComponent<WorkflowHubScope> cut = RenderScope("..");

		cut.Render(parameters => Parameters(parameters, "orders"));

		Assert.Equal(["orders"], _seen);
		Assert.DoesNotContain("Task hub not available", cut.Markup, StringComparison.Ordinal);
	}

	[Fact]
	public async Task WithoutAHub_TheHubTheUserLastUsedIsRead()
	{
		await LastHubStorage.TryWriteAsync(_preferences, await UserAsync(), "orders", Xunit.TestContext.Current.CancellationToken);

		RenderScope(hub: null);

		Assert.Equal(["orders"], _seen);
		Assert.Equal("orders", Hubs.Current);
	}

	[Fact]
	public void WithoutAHubAndWithNothingRemembered_TheConfiguredHubStays()
	{
		RenderScope(hub: null);

		Assert.Equal(["default"], _seen);
		Assert.Empty(_preferences.Writes);
	}

	[Fact]
	public async Task WithoutAHub_ASelectionWinsOverTheRememberedHub()
	{
		await LastHubStorage.TryWriteAsync(_preferences, await UserAsync(), "orders", Xunit.TestContext.Current.CancellationToken);
		Hubs.Select("billing");

		RenderScope(hub: null);

		Assert.Equal(["billing"], _seen);
	}

	[Fact]
	public async Task WithoutAHub_ASelectionOfTheConfiguredHubWinsToo()
	{
		await LastHubStorage.TryWriteAsync(_preferences, await UserAsync(), "orders", Xunit.TestContext.Current.CancellationToken);
		Hubs.Select("default");

		RenderScope(hub: null);

		Assert.Equal(["default"], _seen);
	}

	[Fact]
	public async Task WithoutAHub_ARememberedValueThatIsNoHubIsIgnored()
	{
		UiPreferenceKey<string> key = LastHubStorage.KeyFor(await UserAsync())!;
		_preferences.Values[$"{key.Namespace}.{key.Name}"] = "\"..\"";

		RenderScope(hub: null);

		Assert.Equal(["default"], _seen);
	}

	[Fact]
	public async Task WithoutAHub_AFailingStoreLeavesTheConfiguredHub()
	{
		await LastHubStorage.TryWriteAsync(_preferences, await UserAsync(), "orders", Xunit.TestContext.Current.CancellationToken);
		_preferences.FailReads = true;

		RenderScope(hub: null);

		Assert.Equal(["default"], _seen);
	}

	[Fact]
	public async Task WithoutAHub_AnotherUsersHubIsNotRead()
	{
		await LastHubStorage.TryWriteAsync(
			_preferences,
			new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, "somebody-else")], "test")),
			"orders",
			Xunit.TestContext.Current.CancellationToken);

		RenderScope(hub: null);

		Assert.Equal(["default"], _seen);
	}

	[Fact]
	public async Task AValidHubbedAddress_IsRememberedOnceTheDiscoveryAnswered()
	{
		IRenderedComponent<WorkflowHubScope> cut = RenderScope("orders");

		cut.WaitForAssertion(() => Assert.Single(_preferences.Writes));

		Assert.Contains("entrypoint:orders", ApiClient.Calls);
		Assert.Equal("orders", await LastHubStorage.TryReadAsync(_preferences, await UserAsync(), Xunit.TestContext.Current.CancellationToken));
	}

	[Fact]
	public void AMovedAddress_RemembersTheNewHub()
	{
		IRenderedComponent<WorkflowHubScope> cut = RenderScope("h2");
		cut.WaitForAssertion(() => Assert.Single(_preferences.Writes));

		cut.Render(parameters => Parameters(parameters, "h3"));

		cut.WaitForAssertion(() => Assert.Equal(2, _preferences.Writes.Count));
		Assert.Contains("entrypoint:h3", ApiClient.Calls);
	}

	[Fact]
	public async Task ADiscoveryThatFails_RemembersNothing()
	{
		ApiClient.GetEntrypointResponse = FakeWorkflowApiClient.Failed<EntrypointResponse>(HttpStatusCode.ServiceUnavailable);

		RenderScope("orders");
		await Task.Delay(TimeSpan.FromMilliseconds(250), Xunit.TestContext.Current.CancellationToken);

		Assert.Contains("entrypoint:orders", ApiClient.Calls);
		Assert.Empty(_preferences.Writes);
	}

	[Fact]
	public async Task AnAnonymousUser_RemembersNothingAndAsksNothing()
	{
		Authorization.SetNotAuthorized();

		RenderScope("orders");
		await Task.Delay(TimeSpan.FromMilliseconds(100), Xunit.TestContext.Current.CancellationToken);

		Assert.Empty(_preferences.Writes);
		Assert.DoesNotContain("entrypoint:orders", ApiClient.Calls);
	}

	[Fact]
	public void AFailingStore_DoesNotBreakTheScope()
	{
		_preferences.FailWrites = true;

		IRenderedComponent<WorkflowHubScope> cut = RenderScope("orders");

		cut.WaitForAssertion(() => Assert.Contains("entrypoint:orders", ApiClient.Calls));
		Assert.Equal(["orders"], _seen);
	}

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

	[Fact]
	public void UntilTheDiscoveryAnswered_TheScopeIsLoading_AndTheContentDoesNotExist()
	{
		TaskCompletionSource<ApiResponse<EntrypointResponse>> pending = new(TaskCreationOptions.RunContinuationsAsynchronously);
		ApiClient.GetEntrypointPending = pending.Task;

		IRenderedComponent<WorkflowHubScope> cut = RenderScope("orders");

		Assert.Equal("status", cut.Find("[data-testid=ui-state]").GetAttribute("role"));
		Assert.Empty(_seen);

		ApiClient.GetEntrypointPending = null;
		pending.SetResult(ApiClient.GetEntrypointResponse);

		cut.WaitForAssertion(() => Assert.Equal(["orders"], _seen));
		Assert.Empty(cut.FindAll("[data-testid=ui-state]"));
	}

	[Fact]
	public void ARightThatIsGranted_RendersTheContent()
	{
		IRenderedComponent<WorkflowHubScope> cut = RenderScope("orders", [WorkflowApiPolicyNames.WORKFLOWS_LIST]);

		Assert.Equal(["orders"], _seen);
		Assert.DoesNotContain("Access denied", cut.Markup, StringComparison.Ordinal);
	}

	[Fact]
	public void ARightThatIsMissing_ShowsAccessDenied_BuildsNoContent_AndSendsNoPageRequest()
	{
		OfferFeatures([], WorkflowApiPolicyNames.WORKFLOWS_LIST);

		IRenderedComponent<WorkflowHubScope> cut = RenderScope("orders", [WorkflowApiPolicyNames.WORKFLOWS_LIST]);

		Assert.Equal("Access denied", Assert.Single(cut.FindAll("h1")).TextContent.Trim());
		Assert.Contains("You do not have permission to open this page.", cut.Markup, StringComparison.Ordinal);
		Assert.Equal("workflow/hubs/orders", cut.Find("[data-testid=ui-state] a").GetAttribute("href"));
		Assert.Empty(_seen);
		Assert.Equal(["hubs", "entrypoint:orders"], ApiClient.Calls);
	}

	[Fact]
	public void ARightThatIsMissingOnAPageWithoutAHub_LinksToTheStartPage()
	{
		OfferFeatures([], WorkflowApiPolicyNames.ADMIN);

		IRenderedComponent<WorkflowHubScope> cut = RenderScope(hub: null, [WorkflowApiPolicyNames.ADMIN]);

		Assert.Equal("Access denied", Assert.Single(cut.FindAll("h1")).TextContent.Trim());
		Assert.Equal(".", cut.Find("[data-testid=ui-state] a").GetAttribute("href"));
		Assert.Empty(_seen);
	}

	[Fact]
	public void OfTwoRights_OneMissingIsEnoughToDeny()
	{
		OfferFeatures([], WorkflowApiPolicyNames.WORKFLOWS_READ);

		IRenderedComponent<WorkflowHubScope> cut = RenderScope("orders", [WorkflowApiPolicyNames.WORKFLOWS_LIST, WorkflowApiPolicyNames.WORKFLOWS_READ]);

		Assert.Contains("Access denied", cut.Markup, StringComparison.Ordinal);
		Assert.Empty(_seen);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void WithNoNamedRight_TheContentIsRenderedAsBefore(bool empty)
	{
		OfferFeatures([], [.. WorkflowApiPolicyNames.All]);

		RenderScope("orders", empty ? [] : null);

		Assert.Equal(["orders"], _seen);
	}

	[Fact]
	public void UntilTheRightsAreChecked_TheScopeIsLoading_AndAMissingRightThenDeniesIt()
	{
		TaskCompletionSource<ApiResponse<EntrypointResponse>> pending = new(TaskCreationOptions.RunContinuationsAsynchronously);
		ApiClient.GetEntrypointPending = pending.Task;
		OfferFeatures([], WorkflowApiPolicyNames.WORKFLOWS_LIST);
		ApiResponse<EntrypointResponse> answer = ApiClient.GetEntrypointResponse;

		IRenderedComponent<WorkflowHubScope> cut = RenderScope("orders", [WorkflowApiPolicyNames.WORKFLOWS_LIST]);

		Assert.Equal("status", cut.Find("[data-testid=ui-state]").GetAttribute("role"));
		Assert.Empty(_seen);

		ApiClient.GetEntrypointPending = null;
		pending.SetResult(answer);

		cut.WaitForAssertion(() => Assert.Equal("Access denied", Assert.Single(cut.FindAll("h1")).TextContent.Trim()));
		Assert.Empty(_seen);
	}

	[Fact]
	public void ARightThatCannotBeChecked_IsNotShownAsDenied_ThePageSaysIt()
	{
		ApiClient.GetEntrypointResponse = FakeWorkflowApiClient.Failed<EntrypointResponse>(HttpStatusCode.ServiceUnavailable);

		IRenderedComponent<WorkflowHubScope> cut = RenderScope("orders", [WorkflowApiPolicyNames.WORKFLOWS_LIST]);

		Assert.Equal(["orders"], _seen);
		Assert.DoesNotContain("Access denied", cut.Markup, StringComparison.Ordinal);
	}

	[Fact]
	public void WithoutAHub_AUserAllowedOnlyAnotherHub_GetsThatHub_AndTheConfiguredHubIsNeverAsked()
	{
		ListsHubs("other");

		IRenderedComponent<WorkflowHubScope> cut = RenderScope(hub: null);

		Assert.Equal(["other"], _seen);
		Assert.Equal("other", Hubs.Current);
		Assert.Empty(cut.FindAll("[data-testid=ui-state]"));
		Assert.Equal(["hubs", "entrypoint:other"], ApiClient.Calls);
	}

	[Fact]
	public void WithoutAHub_ASelectionTheListDoesNotHoldIsReplaced()
	{
		ListsHubs("billing", "orders");
		Hubs.Select("stale");

		_ = RenderScope(hub: null);

		Assert.Equal(["billing"], _seen);
		Assert.DoesNotContain(ApiClient.Calls, static call => call.Contains("stale", StringComparison.Ordinal));
	}

	[Fact]
	public async Task WithoutAHub_TheRememberedHubWinsOverTheConfiguredOneWhileBothAreListed()
	{
		ListsHubs("default", "orders");
		await LastHubStorage.TryWriteAsync(_preferences, await UserAsync(), "orders", Xunit.TestContext.Current.CancellationToken);

		_ = RenderScope(hub: null);

		Assert.Equal(["orders"], _seen);
	}

	[Fact]
	public async Task WithoutAHub_ARememberedHubThatIsNotListedIsNotRead()
	{
		ListsHubs("billing", "orders");
		await LastHubStorage.TryWriteAsync(_preferences, await UserAsync(), "gone", Xunit.TestContext.Current.CancellationToken);

		_ = RenderScope(hub: null);

		Assert.Equal(["billing"], _seen);
		Assert.DoesNotContain(ApiClient.Calls, static call => call.Contains("gone", StringComparison.Ordinal));
	}

	[Fact]
	public async Task WithoutAHub_SwitchingToAHubThatGrantsTheRight_ClearsAccessDenied()
	{
		ListsHubs("billing", "orders");
		Hubs.Select("billing");
		OfferFeatures([], WorkflowApiPolicyNames.ADMIN);
		IRenderedComponent<WorkflowHubScope> cut = RenderScope(hub: null, [WorkflowApiPolicyNames.ADMIN]);
		Assert.Contains("Access denied", cut.Markup, StringComparison.Ordinal);

		OfferFeatures([]);
		await cut.InvokeAsync(() => Hubs.Select("orders"));

		cut.WaitForAssertion(() => Assert.Equal(["orders"], _seen));
		Assert.DoesNotContain("Access denied", cut.Markup, StringComparison.Ordinal);
		Assert.Contains("entrypoint:orders", ApiClient.Calls);
	}

	[Fact]
	public async Task WithoutAHub_SwitchingToAHubWithoutTheRight_ShowsAccessDenied_AndBuildsNoContentForIt()
	{
		ListsHubs("billing", "orders");
		Hubs.Select("billing");
		IRenderedComponent<WorkflowHubScope> cut = RenderScope(hub: null, [WorkflowApiPolicyNames.ADMIN]);
		Assert.Equal(["billing"], _seen);

		OfferFeatures([], WorkflowApiPolicyNames.ADMIN);
		await cut.InvokeAsync(() => Hubs.Select("orders"));

		cut.WaitForAssertion(() => Assert.Equal("Access denied", Assert.Single(cut.FindAll("h1")).TextContent.Trim()));
		Assert.Equal(["billing"], _seen);
	}

	[Fact]
	public async Task WithoutAHub_ASwitchIsLoadingUntilTheNewHubAnswered()
	{
		ListsHubs("billing", "orders");
		Hubs.Select("billing");
		IRenderedComponent<WorkflowHubScope> cut = RenderScope(hub: null);
		TaskCompletionSource<ApiResponse<EntrypointResponse>> pending = new(TaskCreationOptions.RunContinuationsAsynchronously);
		ApiClient.GetEntrypointPending = pending.Task;

		await cut.InvokeAsync(() => Hubs.Select("orders"));

		Assert.Equal("status", cut.Find("[data-testid=ui-state]").GetAttribute("role"));
		Assert.Equal(["billing"], _seen);

		ApiClient.GetEntrypointPending = null;
		pending.SetResult(ApiClient.GetEntrypointResponse);

		cut.WaitForAssertion(() => Assert.Equal(["billing", "orders"], _seen));
	}

	[Theory]
	[InlineData(HttpStatusCode.Forbidden)]
	[InlineData(HttpStatusCode.NotFound)]
	public void WithoutAList_ARefusedHubOfTheAddress_LeavesTheSelectionAsItWas(HttpStatusCode status)
	{
		Hubs.Select("orders");
		ApiClient.GetEntrypointResponse = FakeWorkflowApiClient.Failed<EntrypointResponse>(status);

		IRenderedComponent<WorkflowHubScope> cut = RenderScope("nope");

		Assert.Equal("Task hub not available", Assert.Single(cut.FindAll("h1")).TextContent.Trim());
		Assert.Contains("Task hub 'nope' does not exist", cut.Markup, StringComparison.Ordinal);
		Assert.Equal("orders", Hubs.Current);
		Assert.Equal("nope", Hubs.RefusedAddressHub);
		Assert.Empty(_seen);
	}

	[Fact]
	public void WithoutAList_ARefusedHubOfTheAddress_WithNoSelectionBefore_GoesBackToTheConfiguredHub()
	{
		ApiClient.GetEntrypointResponse = FakeWorkflowApiClient.Failed<EntrypointResponse>(HttpStatusCode.NotFound);

		_ = RenderScope("nope");

		Assert.Equal("default", Hubs.Current);
		Assert.False(Hubs.HasSelection);
		Assert.Equal("nope", Hubs.RefusedAddressHub);
	}

	private void ListsHubs(params string[] hubs)
		=> ApiClient.ListHubsResponse = FakeWorkflowApiClient.Ok(new HubListResponse { Hubs = [.. hubs.Select(static name => new HubResponse { Name = name })] });

	private IRenderedComponent<WorkflowHubScope> RenderScope(string? hub, string[]? requires = null)
		=> Render<WorkflowHubScope>(parameters => Parameters(parameters, hub, requires));

	private ComponentParameterCollectionBuilder<WorkflowHubScope> Parameters(ComponentParameterCollectionBuilder<WorkflowHubScope> parameters, string? hub, string[]? requires = null)
		=> parameters
			.Add(scope => scope.Hub, hub)
			.Add(scope => scope.Requires, requires)
			.AddChildContent<HubProbe>(probe => probe.Add(component => component.Seen, _seen));

	private async Task<ClaimsPrincipal> UserAsync()
		=> (await Services.GetRequiredService<AuthenticationStateProvider>().GetAuthenticationStateAsync().ConfigureAwait(true)).User;

	/// <summary>Records the hub that is selected when it is created, as a screen reads it.</summary>
	[SuppressMessage("Performance", "CA1812", Justification = "Instantiated by the renderer.")]
	private sealed class HubProbe : ComponentBase
	{
		[Inject]
		private WorkflowHubSelection Hubs { get; set; } = default!;

		[Parameter]
		public List<string> Seen { get; set; } = [];

		protected override void OnInitialized() => Seen.Add(Hubs.Current);
	}
}
