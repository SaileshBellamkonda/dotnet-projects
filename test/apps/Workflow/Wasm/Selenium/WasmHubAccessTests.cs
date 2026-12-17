// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Workflow.Wasm.Selenium;

/// <summary>
/// What a signed-in user sees in a real browser, in the WebAssembly render mode, when no task hub, only one, no list of hubs or not
/// the right to a page is theirs, and that nothing was asked of what is refused.
/// </summary>
/// <remarks>
/// <para>
/// The WebAssembly client receives only the name and role claims of the user, and its calls go through the host's forwarder,
/// which adds the user's token: every decision shown here is therefore the API's answer, not something read from the browser's
/// claims. Every case signs in at a local identity provider whose tokens carry the claim and the scope of the case, against a secured
/// API with the hubs <c>default</c> and <c>other</c>. The page's words and its one heading are asserted as the product renders
/// them. That nothing was asked is proved twice: the store of the refused hub recorded no read, and the API received no request
/// below the hub's address (the discovery document at the address itself is the one thing a menu may ask). The control cases show
/// that both records do fill when the user does have access, so an empty record is not a recording that never works.
/// </para>
/// </remarks>
[Collection(nameof(WasmSeleniumCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WasmHubAccessTests
{
	private const string DEFAULT_INSTANCE = "default-order-1";
	private const string OTHER_INSTANCE = "other-order-1";

	[Fact]
	public async Task AUserWithNoHub_IsToldSo_AndNothingIsAskedOfAnyHub()
	{
		FakeWorkflowStore defaultStore = Store(DEFAULT_INSTANCE);
		FakeWorkflowStore otherStore = Store(OTHER_INSTANCE);
		await using WasmWorkflowOidcHost host = WasmWorkflowOidcHost.Start(defaultStore, new FakeWorkflowClient(), [Extra(otherStore)], hubClaim: "elsewhere");
		using WasmWorkflowBrowser page = new(host.BaseAddress);

		page.Open("/hubs/default/instances");

		string text = page.WaitForUnauthorizedView("No access to task hubs");
		Assert.Equal(["No access to task hubs"], page.Headings);
		Assert.Contains("no task hub is available to you. Ask an administrator for access.", text, StringComparison.Ordinal);
		page.WaitUntilInteractive();
		Assert.False(page.IsShown(WasmWorkflowBrowser.HubSwitcher));
		Assert.True(page.IsAt("/hubs/default/instances"));
		Assert.Null(defaultStore.LastQuery);
		Assert.Null(otherStore.LastQuery);
		Assert.Contains("GET /v1/api/hubs", host.ApiRequests);
		Assert.Empty(HubDataRequests(host, "default"));
		Assert.Empty(HubDataRequests(host, "other"));
	}

	[Fact]
	public async Task AUserWithOneHub_IsLedToIt_ToldTheOtherIsNotAvailable_AndNothingIsAskedOfIt()
	{
		FakeWorkflowStore defaultStore = Store(DEFAULT_INSTANCE);
		FakeWorkflowStore otherStore = Store(OTHER_INSTANCE);
		await using WasmWorkflowOidcHost host = WasmWorkflowOidcHost.Start(defaultStore, new FakeWorkflowClient(), [Extra(otherStore)], hubClaim: "other");
		using WasmWorkflowBrowser page = new(host.BaseAddress);

		// The start page: the configured hub is not the user's, so the user is led to the one that is, not to a failed page.
		page.Open("/");
		page.WaitForHeading("Dashboard");
		page.WaitUntil(() => page.IsAt("/hubs/other"), "the dashboard of the hub of the user");
		Assert.Equal(["Dashboard"], page.Headings);

		page.Open("/hubs/default/instances");

		string text = page.WaitForUnauthorizedView("Task hub not available");
		Assert.Equal(["Task hub not available"], page.Headings);
		Assert.Contains("Task hub 'default' does not exist, or you do not have access to it.", text, StringComparison.Ordinal);
		// Read once the runtime has taken the page over: the prerendered page is replaced under the reader before that.
		page.WaitUntilInteractive();
		By allowed = By.CssSelector("[data-testid='allowed-hub']");
		page.WaitUntil(() => page.IsShown(allowed), "the link to the hub of the user");
		Assert.Equal("hubs/other", page.WaitForAttribute(allowed, "href"));
		Assert.Equal("other", page.WaitForTextOf(allowed, static text => text.Trim().Length > 0, "the name of the hub of the user").Trim());
		Assert.False(page.IsShown(WasmWorkflowBrowser.HubSwitcher));

		Assert.Null(defaultStore.LastQuery);
		Assert.Empty(HubDataRequests(host, "default"));
	}

	// The view says the hub is not available and links to the user's own; the menu beside it must lead there too, not be empty.
	[Fact]
	public async Task AUserWithOneHub_OnTheAddressOfAnotherHub_HasTheMenuOfTheirOwnHub()
	{
		await using WasmWorkflowOidcHost host = WasmWorkflowOidcHost.Start(Store(DEFAULT_INSTANCE), new FakeWorkflowClient(), [Extra(Store(OTHER_INSTANCE))], hubClaim: "other");
		using WasmWorkflowBrowser page = new(host.BaseAddress);

		page.Open("/hubs/default/instances");

		page.WaitForUnauthorizedView("Task hub not available");
		page.WaitUntilInteractive();
		page.WaitUntil(() => page.IsShown(WasmWorkflowBrowser.NavigationLinkTo("hubs/other/instances")), "the menu on the hub of the user");
		Assert.False(page.IsShown(WasmWorkflowBrowser.NavigationLinkTo("hubs/default/instances")));
	}

	[Fact]
	public async Task ControlOfTheCasesAbove_TheHubOfTheUser_IsReadWhenItsListIsOpened()
	{
		FakeWorkflowStore defaultStore = Store(DEFAULT_INSTANCE);
		FakeWorkflowStore otherStore = Store(OTHER_INSTANCE);
		await using WasmWorkflowOidcHost host = WasmWorkflowOidcHost.Start(defaultStore, new FakeWorkflowClient(), [Extra(otherStore)], hubClaim: "other");
		using WasmWorkflowBrowser page = new(host.BaseAddress);

		page.Open("/hubs/other/instances");

		page.WaitForHeading("Workflows");
		page.WaitForText(OTHER_INSTANCE);
		// The records the cases above found empty do fill when the user has access.
		Assert.NotNull(otherStore.LastQuery);
		Assert.Contains("GET /v1/api/other/workflows", host.ApiRequests);
		Assert.Null(defaultStore.LastQuery);
		Assert.Empty(HubDataRequests(host, "default"));
	}

	[Fact]
	public async Task WithoutTheListOfHubs_TheUserReachesTheDefaultHub_AndHasNoChoice()
	{
		FakeWorkflowStore defaultStore = Store(DEFAULT_INSTANCE);
		await using WasmWorkflowOidcHost host = WasmWorkflowOidcHost.Start(
			defaultStore,
			new FakeWorkflowClient(),
			[Extra(Store(OTHER_INSTANCE))],
			hubClaim: null,
			scope: WasmWorkflowOidcHost.BASE_SCOPE);
		using WasmWorkflowBrowser page = new(host.BaseAddress);

		page.Open("/hubs/default/instances");

		page.WaitForHeading("Workflows");
		page.WaitForText(DEFAULT_INSTANCE);
		page.WaitUntilInteractive();
		page.WaitUntil(() => page.IsShown(WasmWorkflowBrowser.NavigationLinkTo("hubs/default/instances")), "the menu");
		Assert.True(page.HoldsWithin(() => !page.IsShown(WasmWorkflowBrowser.HubSwitcher), TimeSpan.FromSeconds(5)), "The drop-down of the hubs is shown without the list.");
		Assert.False(page.IsShown(WasmWorkflowBrowser.HubSwitcher));
		// The list of hubs was asked, and refused, which is what hides the choice.
		Assert.Contains("GET /v1/api/hubs", host.ApiRequests);
	}

	[Fact]
	public async Task ControlOfTheCaseAbove_WithTheScopeOfTheList_TheSameUserHasTheChoice()
	{
		await using WasmWorkflowOidcHost host = WasmWorkflowOidcHost.Start(Store(DEFAULT_INSTANCE), new FakeWorkflowClient(), [Extra(Store(OTHER_INSTANCE))], hubClaim: null);
		using WasmWorkflowBrowser page = new(host.BaseAddress);

		page.Open("/hubs/default/instances");

		page.WaitForText(DEFAULT_INSTANCE);
		page.WaitUntil(() => page.IsShown(WasmWorkflowBrowser.HubSwitcher), "the drop-down of the hubs");
		_ = page.WaitForTextOf(WasmWorkflowBrowser.HubSwitcher, static text => text.Trim() == "default", "the drop-down to show the hub default");
	}

	[Fact]
	public async Task WithoutTheRightToTheList_ThePageIsDenied_AndTheListIsNotRead()
	{
		FakeWorkflowStore defaultStore = Store(DEFAULT_INSTANCE);
		await using WasmWorkflowOidcHost host = WasmWorkflowOidcHost.Start(
			defaultStore,
			new FakeWorkflowClient(),
			[Extra(Store(OTHER_INSTANCE))],
			hubClaim: null,
			scope: "openid profile workflow.discovery.read workflow.workflows.read workflow.logs.read workflow.hubs.list");
		using WasmWorkflowBrowser page = new(host.BaseAddress);

		page.Open("/hubs/default/instances");

		// Read once the runtime has taken the page over: the prerendered page is replaced under the reader before that, and a
		// heading or text read from it can be gone, or empty for a moment, when it is asserted.
		page.WaitForHeading("Access denied");
		page.WaitUntilInteractive();
		string text = page.WaitForUnauthorizedView("Access denied");
		Assert.Equal(["Access denied"], page.Headings);
		Assert.Contains("You do not have permission to open this page.", text, StringComparison.Ordinal);
		By back = By.CssSelector("[data-testid='back-link']");
		page.WaitUntil(() => page.IsShown(back), "the way back to the dashboard");
		Assert.Equal("hubs/default", page.WaitForAttribute(back, "href"));
		Assert.True(page.IsAt("/hubs/default/instances"));

		Assert.Null(defaultStore.LastQuery);
		Assert.DoesNotContain("GET /v1/api/default/workflows", host.ApiRequests);
		// The record works: the discovery that told the page its rights is in it.
		Assert.Contains("GET /v1/api/default", host.ApiRequests);
	}

	// What was asked of a hub below its own address: a read or a write, as against its discovery document at the address itself.
	private static string[] HubDataRequests(WasmWorkflowOidcHost host, string hub)
		=> [.. host.ApiRequests.Where(request => request.Contains($"/v1/api/{hub}/", StringComparison.Ordinal))];

	private static WorkflowApiExtraHub Extra(FakeWorkflowStore store) => new("other", store, new FakeWorkflowClient());

	// A hub whose list holds one instance.
	private static FakeWorkflowStore Store(string instanceId)
	{
		WorkflowSnapshot snapshot = new()
		{
			Instance = new WorkflowInstanceId { InstanceId = instanceId, ExecutionId = "e-1" },
			Name = "Order",
			Status = WorkflowStatus.Completed,
			CreatedTime = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc),
			LastUpdatedTime = new DateTime(2026, 1, 2, 3, 4, 6, DateTimeKind.Utc),
		};

		return new FakeWorkflowStore
		{
			QueryResult = new WorkflowQueryResult { Instances = [snapshot] },
			Snapshot = snapshot,
		};
	}
}
