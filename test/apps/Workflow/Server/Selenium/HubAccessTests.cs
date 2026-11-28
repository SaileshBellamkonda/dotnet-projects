// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Workflow.Server.Selenium;

/// <summary>
/// What a signed-in user sees in a real browser, in the Server render mode, when no task hub, only one, no list of hubs or not
/// the right to a page is theirs, and that nothing was asked of what is refused.
/// </summary>
/// <remarks>
/// <para>
/// Every case signs in at a local identity provider whose tokens carry the claim and the scope of the case, against a secured
/// API with the hubs <c>default</c> and <c>other</c>. The page's words and its one heading are asserted as the product renders
/// them. That nothing was asked is proved twice: the store of the refused hub recorded no read, and the API received no request
/// below the hub's address (the discovery document at the address itself is the one thing a menu may ask). The control cases show
/// that both records do fill when the user does have access, so an empty record is not a recording that never works.
/// </para>
/// </remarks>
[Collection(nameof(SeleniumWorkflowCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class HubAccessTests
{
	// Longer than usual: three hosts start and a sign-in crosses between two of them first.
	private static readonly TimeSpan _signInTimeout = TimeSpan.FromSeconds(60);

	private const string DEFAULT_INSTANCE = "default-order-1";
	private const string OTHER_INSTANCE = "other-order-1";

	[Fact]
	public async Task AUserWithNoHub_IsToldSo_AndNothingIsAskedOfAnyHub()
	{
		FakeWorkflowStore defaultStore = Store(DEFAULT_INSTANCE);
		FakeWorkflowStore otherStore = Store(OTHER_INSTANCE);
		await using WorkflowOidcHost host = WorkflowOidcHost.Start(defaultStore, new FakeWorkflowClient(), [Extra(otherStore)], hubClaim: "elsewhere");
		using WorkflowBrowser page = new(host.BaseAddress);

		page.Open("/hubs/default/instances");

		string text = page.WaitForUnauthorizedView("No access to task hubs", _signInTimeout);
		Assert.Equal(["No access to task hubs"], page.Headings);
		Assert.Contains("no task hub is available to you. Ask an administrator for access.", text, StringComparison.Ordinal);
		page.WaitUntilInteractive();
		Assert.False(page.IsShown(WorkflowBrowser.HubSwitcher));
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
		await using WorkflowOidcHost host = WorkflowOidcHost.Start(defaultStore, new FakeWorkflowClient(), [Extra(otherStore)], hubClaim: "other");
		using WorkflowBrowser page = new(host.BaseAddress);

		// The start page: the configured hub is not the user's, so the user is led to the one that is, not to a failed page.
		page.Open("/");
		page.WaitForHeading("Dashboard", _signInTimeout);
		page.WaitUntil(() => page.IsAt("/hubs/other"), "the dashboard of the hub of the user");
		Assert.Equal(["Dashboard"], page.Headings);

		page.Open("/hubs/default/instances");

		string text = page.WaitForUnauthorizedView("Task hub not available", _signInTimeout);
		Assert.Equal(["Task hub not available"], page.Headings);
		Assert.Contains("Task hub 'default' does not exist, or you do not have access to it.", text, StringComparison.Ordinal);
		By allowed = By.CssSelector("[data-testid='allowed-hub']");
		page.WaitUntil(() => page.IsShown(allowed), "the link to the hub of the user");
		Assert.Equal("other", page.Text(allowed).Trim());
		Assert.Equal("hubs/other", page.Attribute(allowed, "href"));
		page.WaitUntilInteractive();
		Assert.False(page.IsShown(WorkflowBrowser.HubSwitcher));

		Assert.Null(defaultStore.LastQuery);
		Assert.Empty(HubDataRequests(host, "default"));
	}

	// The view says the hub is not available and links to the user's own; the menu beside it must lead there too, not be empty.
	[Fact]
	public async Task AUserWithOneHub_OnTheAddressOfAnotherHub_HasTheMenuOfTheirOwnHub()
	{
		await using WorkflowOidcHost host = WorkflowOidcHost.Start(Store(DEFAULT_INSTANCE), new FakeWorkflowClient(), [Extra(Store(OTHER_INSTANCE))], hubClaim: "other");
		using WorkflowBrowser page = new(host.BaseAddress);

		page.Open("/hubs/default/instances");

		page.WaitForUnauthorizedView("Task hub not available", _signInTimeout);
		page.WaitUntilInteractive();
		page.WaitUntil(() => page.IsShown(WorkflowBrowser.NavigationLinkTo("hubs/other/instances")), "the menu on the hub of the user");
		Assert.False(page.IsShown(WorkflowBrowser.NavigationLinkTo("hubs/default/instances")));
	}

	[Fact]
	public async Task ControlOfTheCasesAbove_TheHubOfTheUser_IsReadWhenItsListIsOpened()
	{
		FakeWorkflowStore defaultStore = Store(DEFAULT_INSTANCE);
		FakeWorkflowStore otherStore = Store(OTHER_INSTANCE);
		await using WorkflowOidcHost host = WorkflowOidcHost.Start(defaultStore, new FakeWorkflowClient(), [Extra(otherStore)], hubClaim: "other");
		using WorkflowBrowser page = new(host.BaseAddress);

		page.Open("/hubs/other/instances");

		page.WaitForHeading("Workflows", _signInTimeout);
		page.WaitForText(OTHER_INSTANCE, _signInTimeout);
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
		await using WorkflowOidcHost host = WorkflowOidcHost.Start(
			defaultStore,
			new FakeWorkflowClient(),
			[Extra(Store(OTHER_INSTANCE))],
			hubClaim: null,
			scope: WorkflowOidcHost.BASE_SCOPE);
		using WorkflowBrowser page = new(host.BaseAddress);

		page.Open("/hubs/default/instances");

		page.WaitForHeading("Workflows", _signInTimeout);
		page.WaitForText(DEFAULT_INSTANCE, _signInTimeout);
		page.WaitUntilInteractive();
		page.WaitUntil(() => page.IsShown(WorkflowBrowser.NavigationLinkTo("hubs/default/instances")), "the menu");
		page.WaitUntil(() => !page.IsShown(WorkflowBrowser.HubSwitcher), "no drop-down of the hubs", TimeSpan.FromSeconds(5));
		Assert.False(page.IsShown(WorkflowBrowser.HubSwitcher));
		// The list of hubs was asked, and refused, which is what hides the choice.
		Assert.Contains("GET /v1/api/hubs", host.ApiRequests);
	}

	[Fact]
	public async Task ControlOfTheCaseAbove_WithTheScopeOfTheList_TheSameUserHasTheChoice()
	{
		await using WorkflowOidcHost host = WorkflowOidcHost.Start(Store(DEFAULT_INSTANCE), new FakeWorkflowClient(), [Extra(Store(OTHER_INSTANCE))], hubClaim: null);
		using WorkflowBrowser page = new(host.BaseAddress);

		page.Open("/hubs/default/instances");

		page.WaitForText(DEFAULT_INSTANCE, _signInTimeout);
		page.WaitUntil(() => page.IsShown(WorkflowBrowser.HubSwitcher), "the drop-down of the hubs", _signInTimeout);
		Assert.Equal("default", page.Text(WorkflowBrowser.HubSwitcher).Trim());
	}

	[Fact]
	public async Task WithoutTheRightToTheList_ThePageIsDenied_AndTheListIsNotRead()
	{
		FakeWorkflowStore defaultStore = Store(DEFAULT_INSTANCE);
		await using WorkflowOidcHost host = WorkflowOidcHost.Start(
			defaultStore,
			new FakeWorkflowClient(),
			[Extra(Store(OTHER_INSTANCE))],
			hubClaim: null,
			scope: "openid profile workflow.discovery.read workflow.workflows.read workflow.logs.read workflow.hubs.list");
		using WorkflowBrowser page = new(host.BaseAddress);

		page.Open("/hubs/default/instances");

		string text = page.WaitForUnauthorizedView("Access denied", _signInTimeout);
		Assert.Equal(["Access denied"], page.Headings);
		Assert.Contains("You do not have permission to open this page.", text, StringComparison.Ordinal);
		By back = By.CssSelector("[data-testid='back-link']");
		page.WaitUntil(() => page.IsShown(back), "the way back to the dashboard");
		Assert.Equal("hubs/default", page.Attribute(back, "href"));
		Assert.True(page.IsAt("/hubs/default/instances"));
		page.WaitUntilInteractive();

		Assert.Null(defaultStore.LastQuery);
		Assert.DoesNotContain("GET /v1/api/default/workflows", host.ApiRequests);
		// The record works: the discovery that told the page its rights is in it.
		Assert.Contains("GET /v1/api/default", host.ApiRequests);
	}

	// What was asked of a hub below its own address: a read or a write, as against its discovery document at the address itself.
	private static string[] HubDataRequests(WorkflowOidcHost host, string hub)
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
