// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Workflow.Wasm.Selenium;

/// <summary>
/// Switches the task hub from the header of the host in the WebAssembly render mode, in a real browser: when the drop-down is
/// there, where a choice leads on each kind of page, and that the links of the menu hold the hub of the page.
/// </summary>
/// <remarks>
/// The hub list is read in the browser through the host's forwarder, so every case waits for the interactive page before it
/// reads the drop-down. One host serves the hubs <c>default</c> and <c>other</c>, each with an instance of its own, so that a page of the wrong hub
/// shows the wrong row. Every case waits for the content of the hub before it reads the address.
/// </remarks>
[Collection(nameof(WasmSeleniumCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WasmHubSwitchTests
{
	private const string DEFAULT_INSTANCE = "default-order-1";
	private const string OTHER_INSTANCE = "other-order-1";

	[Fact]
	public void WithTwoHubs_TheHeaderOffersTheChoice_AndWithOneHubItOffersNone()
	{
		using (WasmWorkflowHost two = StartTwoHubs())
		{
			using WasmWorkflowBrowser page = new(two.BaseAddress);

			page.Open("/hubs/default/instances");

			page.WaitForText(DEFAULT_INSTANCE);
			// The list of hubs is read in the browser, once the runtime has started the app.
			page.WaitUntilInteractive();
			page.WaitUntil(() => page.IsShown(WasmWorkflowBrowser.HubSwitcher), "the drop-down of the hubs");
			_ = page.WaitForTextOf(WasmWorkflowBrowser.HubSwitcher, static text => text.Trim() == "default", "the drop-down to show the hub default");
		}

		using WasmWorkflowHost one = WasmWorkflowHost.Start(Store(DEFAULT_INSTANCE), new FakeWorkflowClient());
		using WasmWorkflowBrowser single = new(one.BaseAddress);

		single.Open("/hubs/default/instances");

		single.WaitForText(DEFAULT_INSTANCE);
		single.WaitUntilInteractive();
		// The menu is read once the page is interactive, as the list of hubs is: with both there, a drop-down would be shown.
		single.WaitUntil(() => single.IsShown(WasmWorkflowBrowser.NavigationLinkTo("hubs/default/instances")), "the menu");
		Assert.True(single.HoldsWithin(() => !single.IsShown(WasmWorkflowBrowser.HubSwitcher), TimeSpan.FromSeconds(5)), "The drop-down of the hubs is shown for one hub.");
		Assert.False(single.IsShown(WasmWorkflowBrowser.HubSwitcher));
	}

	[Fact]
	public void FromAnInstance_ChoosingAnotherHub_EndsAtTheListOfThatHub()
	{
		using WasmWorkflowHost host = StartTwoHubs();
		using WasmWorkflowBrowser page = new(host.BaseAddress);

		page.Open($"/hubs/default/instances/{DEFAULT_INSTANCE}");
		page.WaitForHeading("Order");
		page.WaitForText(DEFAULT_INSTANCE);
		page.WaitUntilInteractive();
		page.ChooseHub("other");

		page.WaitForText(OTHER_INSTANCE);
		page.WaitUntil(() => page.IsAt("/hubs/other/instances"), "the list of the other hub");
		Assert.DoesNotContain(DEFAULT_INSTANCE, page.MainText, StringComparison.Ordinal);
		Assert.Equal("/hubs/other/instances", page.Path);
		_ = page.WaitForTextOf(WasmWorkflowBrowser.HubSwitcher, static text => text.Trim() == "other", "the drop-down to show the hub other");
	}

	[Fact]
	public void FromTheList_ChoosingAnotherHub_StaysOnTheList_WithoutTheFilter()
	{
		using WasmWorkflowHost host = StartTwoHubs();
		using WasmWorkflowBrowser page = new(host.BaseAddress);

		page.Open("/hubs/default/instances?status=Running");
		page.WaitForText(DEFAULT_INSTANCE);
		page.WaitUntilInteractive();
		page.ChooseHub("other");

		page.WaitForText(OTHER_INSTANCE);
		page.WaitUntil(() => page.IsAt("/hubs/other/instances"), "the list of the other hub");
		Assert.DoesNotContain(DEFAULT_INSTANCE, page.MainText, StringComparison.Ordinal);
		Assert.Equal("/hubs/other/instances", page.Path);
	}

	[Fact]
	public void TheMenuLinkHoldsTheHubOfThePage_AndOpensItInANewTab()
	{
		using WasmWorkflowHost host = StartTwoHubs();
		using WasmWorkflowBrowser page = new(host.BaseAddress);

		page.Open("/hubs/default/instances");
		page.WaitForText(DEFAULT_INSTANCE);
		page.WaitUntil(() => page.IsShown(WasmWorkflowBrowser.NavigationLinkTo("hubs/default/instances")), "the menu link of the default hub");
		page.WaitUntilInteractive();
		page.ChooseHub("other");
		page.WaitForText(OTHER_INSTANCE);

		// The link itself holds the hub, so a modified click or a new tab opens it: here the value of the attribute is opened in a fresh tab.
		By link = WasmWorkflowBrowser.NavigationLinkTo("hubs/other/instances");
		page.WaitUntil(() => page.IsShown(link), "the menu link of the other hub");
		string href = page.Attribute(link, "href")!;
		Assert.Equal("hubs/other/instances", href);

		int tabs = page.TabCount;
		page.OpenInNewTab(href);

		Assert.Equal(tabs + 1, page.TabCount);
		page.WaitForText(OTHER_INSTANCE);
		page.WaitUntil(() => page.IsAt("/hubs/other/instances"), "the list of the other hub in the new tab");
		Assert.DoesNotContain(DEFAULT_INSTANCE, page.MainText, StringComparison.Ordinal);
	}

	[Fact]
	public void OnAPageWithoutAHub_ChoosingAnotherHub_KeepsThePage_AndTheNextMenuClickGoesToThatHub()
	{
		using WasmWorkflowHost host = StartTwoHubs();
		using WasmWorkflowBrowser page = new(host.BaseAddress);

		page.Open("/admin/keys");
		page.WaitForHeading("API keys");
		page.WaitUntilInteractive();
		page.ChooseHub("other");

		// The page stays; the menu now leads to the chosen hub.
		page.WaitUntil(() => page.IsShown(WasmWorkflowBrowser.NavigationLinkTo("hubs/other/instances")), "the menu link of the other hub");
		Assert.True(page.IsAt("/admin/keys"), $"The page left {page.AbsolutePath}.");
		page.WaitForHeading("API keys");

		page.Click(WasmWorkflowBrowser.NavigationLinkTo("hubs/other/instances"));

		page.WaitForText(OTHER_INSTANCE);
		page.WaitUntil(() => page.IsAt("/hubs/other/instances"), "the list of the other hub");
		Assert.DoesNotContain(DEFAULT_INSTANCE, page.MainText, StringComparison.Ordinal);
	}

	private static WasmWorkflowHost StartTwoHubs()
		=> WasmWorkflowHost.Start(
			Store(DEFAULT_INSTANCE),
			new FakeWorkflowClient(),
			extraHubs: [new WorkflowApiExtraHub("other", Store(OTHER_INSTANCE), new FakeWorkflowClient())]);

	// A hub whose list holds one instance, and whose instance page shows it.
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
			History = RunFixtures.History(ending: null),
		};
	}
}
