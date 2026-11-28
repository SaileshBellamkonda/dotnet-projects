// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Globalization;

namespace GoldBull.Apps.Workflow.Server.Selenium;

/// <summary>
/// A real browser runs the Server render mode through a proxy that strips the path prefix: the circuit connects over a
/// WebSocket through the proxy, the screens work, and every address stays below the prefix.
/// </summary>
/// <remarks>
/// <para>
/// The transport is read from the console of the browser, where the SignalR client says what it connected over, because a
/// circuit that fell back to long polling would work too and prove nothing about the upgrade. That is why only the browsers
/// with a console log, those made on Chromium, are driven.
/// </para>
/// <para>
/// Not proven here: sticky sessions of WebSockets over several replicas, the HTTPS redirect of a proxy that ends TLS (the
/// proxy of the test speaks plain HTTP and only says <c>https</c>), and the preference cookie behind a proxy.
/// </para>
/// </remarks>
[Collection(nameof(SeleniumWorkflowCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class ProxyBrowserTests
{
	private const string PREFIX = "/app001";
	private const string INSTANCES = PREFIX + "/hubs/default/instances";
	private const string INSTANCE_ID = "order-42";

	[Theory]
	[InlineData(BrowserKind.Chrome)]
	[InlineData(BrowserKind.Edge)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void TheCircuit_ConnectsOverAWebSocketThroughTheStrippingProxy_AndStaysBelowThePrefix(BrowserKind browser)
	{
		WorkflowSnapshot snapshot = RunFixtures.Snapshot(WorkflowStatus.Running, INSTANCE_ID);
		FakeWorkflowStore store = new()
		{
			QueryResult = new WorkflowQueryResult { Instances = [] },
			Snapshot = snapshot,
			History = RunFixtures.History(ending: null),
		};
		using WorkflowHost host = WorkflowHost.Start(store, new FakeWorkflowClient(), stripPrefix: PREFIX);
		using WorkflowBrowser page = new(host.BaseAddress, browser);
		List<string> console = [];
		string below = new Uri(host.BaseAddress, PREFIX + "/").AbsoluteUri;
		string socket = $"WebSocket connected to ws://{host.BaseAddress.Authority}{PREFIX}/_blazor";

		page.Open(INSTANCES);
		page.WaitForHeading("Workflows");
		page.WaitForText("No workflow instances found.");
		page.WaitUntilInteractive();
		WaitForSocket(page, console, socket, 1);

		// Only a live circuit reads again on Refresh: the button is not a link or a form of the prerendered page.
		store.QueryResult = new WorkflowQueryResult { Instances = [snapshot] };
		page.ClickUntil(WorkflowBrowser.Button("Refresh"), () => page.MainText.Contains(INSTANCE_ID, StringComparison.Ordinal), "the list that Refresh reads again");

		// A link of the menu, and a link of the list, each within the circuit.
		page.ClickUntil(WorkflowBrowser.NavigationLinkTo("hubs/default"), () => page.IsAt(PREFIX + "/hubs/default"), "the dashboard of the menu");
		page.ClickUntil(WorkflowBrowser.NavigationLinkTo("hubs/default/instances"), () => page.IsAt(INSTANCES), "the instances of the menu");
		page.ClickUntil(WorkflowBrowser.LinkTo($"hubs/default/instances/{INSTANCE_ID}"), () => page.IsAt($"{INSTANCES}/{INSTANCE_ID}"), "the page of the instance");
		page.WaitForHeading(RunFixtures.WORKFLOW_NAME);
		AssertBelowThePrefix(page, below);

		// A deep link loaded anew: the host serves it through the proxy, and the circuit connects once more.
		page.Reload();
		page.WaitForHeading(RunFixtures.WORKFLOW_NAME);
		page.WaitUntilInteractive();
		WaitForSocket(page, console, socket, 2);
		Assert.True(page.IsAt($"{INSTANCES}/{INSTANCE_ID}"), $"The reload ended at {page.AbsolutePath}.");
		AssertBelowThePrefix(page, below);

		console.AddRange(page.TakeConsole());
		Assert.DoesNotContain(console, static line => line.StartsWith("[Severe]", StringComparison.Ordinal));
		// The transports a circuit falls back to when the upgrade fails.
		Assert.DoesNotContain(console, static line => line.Contains("LongPolling", StringComparison.OrdinalIgnoreCase) || line.Contains("ServerSentEvents", StringComparison.OrdinalIgnoreCase));
	}

	// What the page wrote is taken piece by piece, so it is kept; the message of the connection can come after the page answers.
	private static void WaitForSocket(WorkflowBrowser page, List<string> console, string socket, int times)
	{
		try
		{
			page.WaitUntil(
				() =>
				{
					console.AddRange(page.TakeConsole());

					return console.Count(line => line.Contains(socket, StringComparison.Ordinal)) >= times;
				},
				string.Create(CultureInfo.InvariantCulture, $"'{socket}' in the console {times} times"));
		}
		catch (InvalidOperationException exception)
		{
			// The lines were taken from the browser, so the report of the wait has none of them.
			throw new InvalidOperationException($"{exception.Message}{Environment.NewLine}Taken before:{Environment.NewLine}{string.Join(Environment.NewLine, console)}", exception);
		}
	}

	// The address, the base address of the document and every file or call of the document are below the prefix.
	private static void AssertBelowThePrefix(WorkflowBrowser page, string below)
	{
		Assert.Equal(below, (string)page.Script("return document.baseURI;")!);

		ReadOnlyCollection<object> loaded = (ReadOnlyCollection<object>)page.Script("return performance.getEntriesByType('resource').map(entry => entry.name);")!;

		Assert.NotEmpty(loaded);
		Assert.All(loaded.Cast<string>(), name => Assert.StartsWith(below, name, StringComparison.Ordinal));
		Assert.StartsWith(PREFIX + "/", page.AbsolutePath, StringComparison.Ordinal);
	}
}
