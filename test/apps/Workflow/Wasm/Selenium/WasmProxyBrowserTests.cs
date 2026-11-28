// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.ObjectModel;

namespace GoldBull.Apps.Workflow.Wasm.Selenium;

/// <summary>
/// A real browser runs the WebAssembly render mode through a proxy that strips the path prefix: the app boots below the
/// prefix, calls the API through the forwarder of the host, and a change of a run reaches the page over the events stream.
/// </summary>
/// <remarks>
/// <para>
/// A change is told apart from a poll and a reload: the page says it is <c>Live</c>, a stream is open at the store, the
/// store is not read for longer than the polling interval before the change, the page keeps a mark set before it, and the
/// change shows within a time shorter than the heartbeat of the stream, so that no reconnect has brought it.
/// </para>
/// <para>
/// Not proven here: sticky sessions over several replicas, the HTTPS redirect of a proxy that ends TLS (the proxy of the
/// test speaks plain HTTP and only says <c>https</c>), and the preference cookie behind a proxy. The proxy names a public
/// host that does not exist, so the browser enters by a deep link and no redirect of the host is followed.
/// </para>
/// </remarks>
[Collection(nameof(WasmSeleniumCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class WasmProxyBrowserTests
{
	private const string PREFIX = "/app001";
	private const string INSTANCES = PREFIX + "/hubs/default/instances";
	private const string RUN = INSTANCES + "/" + RunFixtures.INSTANCE_ID;

	// More than the five seconds the page polls at without the stream.
	private static readonly TimeSpan _quiet = TimeSpan.FromSeconds(6);

	// Less than the fifteen seconds between the heartbeats of the stream.
	private static readonly TimeSpan _pushed = TimeSpan.FromSeconds(10);

	private static readonly By _chip = By.CssSelector("[data-testid='wf-live-state']");

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void TheApp_BootsBelowThePrefix_AndAChangeOfARunReachesItOverTheStreamThroughTheStrippingProxy()
	{
		FakeChangeFeedWorkflowStore store = RunFixtures.RunningRunWithFeed();
		store.QueryResult = new WorkflowQueryResult { Instances = [store.Snapshot!] };
		store.Executions = [store.Snapshot!];
		using WasmWorkflowHost host = WasmWorkflowHost.Start(store, new FakeWorkflowClient(), stripPrefix: PREFIX);
		using WasmWorkflowBrowser page = new(host.BaseAddress);
		// The runtime is some hundred files, more than the browser keeps the timing of unless told so.
		page.RunOnEveryNewPage("performance.setResourceTimingBufferSize(5000);");
		string below = new Uri(host.BaseAddress, PREFIX + "/").AbsoluteUri;
		string api = $"{below}{UiHostEndpoints.FORWARDER_PATH}/{WorkflowUiModule.API_NAME}/";

		page.Open(INSTANCES);
		page.WaitForHeading("Workflows");
		page.WaitUntilInteractive();
		page.ClickUntil(WasmWorkflowBrowser.LinkTo($"hubs/default/instances/{RunFixtures.INSTANCE_ID}"), () => page.IsAt(RUN), "the page of the instance");
		page.WaitForInteractiveGraph();
		page.WaitUntil(() => page.Text(_chip) == "Live", "the page to be live");
		Assert.Equal(1, store.ActiveWatches);
		page.Script("window.noReload = 1;");

		// With the stream open the page reads on a timer for nobody.
		int reads = store.StateReads;
		Thread.Sleep(_quiet);
		Assert.Equal(reads, store.StateReads);

		store.Snapshot = RunFixtures.Snapshot(WorkflowStatus.Completed);
		store.History = RunFixtures.History(WorkflowStatus.Completed);
		store.Executions = [store.Snapshot];
		store.Emit(RunFixtures.Checkpointed());

		Assert.True(page.HoldsWithin(() => page.IsShown(WasmWorkflowBrowser.Button("Purge")), _pushed), "The change did not reach the page over the stream.");
		Assert.Equal(1L, page.Script("return window.noReload;"));
		page.WaitUntil(() => store.ActiveWatches == 0, "the stream to close once the run has ended");

		// Every file and call of the page is below the prefix, and the calls of the API go to the forwarder.
		Assert.Equal(below, (string)page.Script("return document.baseURI;")!);
		string[] loaded = [.. ((ReadOnlyCollection<object>)page.Script("return performance.getEntriesByType('resource').map(entry => entry.name);")!).Cast<string>()];
		Assert.All(loaded, name => Assert.StartsWith(below, name, StringComparison.Ordinal));
		Assert.Contains(loaded, name => name.StartsWith($"{below}_framework/", StringComparison.Ordinal));
		Assert.Contains(loaded, name => name.StartsWith(api, StringComparison.Ordinal));

		// The runtime logs each call it makes, the stream among them, which has no timing until it ends.
		IReadOnlyList<string> console = page.TakeConsole();
		Assert.Contains(console, line => line.Contains($"HTTP GET {api}", StringComparison.Ordinal) && line.Contains($"/{RunFixtures.INSTANCE_ID}/events returned 200", StringComparison.Ordinal));
		Assert.All(console.Where(static line => line.Contains("HTTP GET ", StringComparison.Ordinal)), line => Assert.Contains($"HTTP GET {api}", line, StringComparison.Ordinal));
		Assert.DoesNotContain(console, static line => line.StartsWith("[Severe]", StringComparison.Ordinal));
	}
}
