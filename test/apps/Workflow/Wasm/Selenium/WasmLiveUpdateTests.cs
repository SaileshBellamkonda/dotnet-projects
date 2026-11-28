// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Workflow.Wasm.Selenium;

/// <summary>
/// A running instance in a real browser, kept up to date by the live service: pushed over the events stream, read on a timer
/// when the stream is down, not offered or not chosen, and left alone while the tab is hidden.
/// </summary>
/// <remarks>
/// <para>
/// The host runs the real API in process over a fake store whose change feed the test signals, so what reaches the page is
/// the real stream: the API's server-sent events through the host's client of the API. What the page asked of the store is
/// counted by the store (<see cref="FakeWorkflowStore.StateReads"/> for every read of the instance,
/// <see cref="FakeWorkflowStore.HistoryPageStarts"/> for where each read of the history began), and a stream that is open
/// is a watch the feed counts, so that no test waits for a time to pass to see that something did happen. Only that
/// something does not happen is shown by waiting a few seconds.
/// </para>
/// </remarks>
[Collection(nameof(WasmSeleniumCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class WasmLiveUpdateTests
{
	private const string RUN_PATH = "/hubs/default/instances/" + RunFixtures.INSTANCE_ID;

	// What the polling falls back to without the stream: five seconds in the browser.
	private const string DEFAULT_CHIP = "Polling 5 s";

	private const string HIDE_THE_TAB = "Object.defineProperty(document, 'visibilityState', { configurable: true, get: () => 'hidden' }); document.dispatchEvent(new Event('visibilitychange'));";
	private const string SHOW_THE_TAB = "Object.defineProperty(document, 'visibilityState', { configurable: true, get: () => 'visible' }); document.dispatchEvent(new Event('visibilitychange'));";

	private static readonly TimeSpan _settle = TimeSpan.FromMilliseconds(1500);
	private static readonly TimeSpan _quiet = TimeSpan.FromSeconds(3);

	private static readonly By _chip = By.CssSelector("[data-testid='wf-live-state']");
	private static readonly By _choiceControl = By.CssSelector("[data-testid='wf-live-choice']");
	private static readonly By _openChoice = By.CssSelector("[role='listbox'] [role='option']");
	private static readonly By _executionPicker = By.CssSelector("[data-testid='wf-detail-execution']");

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void APushedChange_ShowsTheEndOfTheRun_WithoutARefresh_AndTheStreamClosesWithIt()
	{
		FakeChangeFeedWorkflowStore store = RunFixtures.RunningRunWithFeed();
		using WasmWorkflowHost host = WasmWorkflowHost.Start(store, new FakeWorkflowClient());
		using WasmWorkflowBrowser page = new(host.BaseAddress);

		page.Open(RUN_PATH);
		page.WaitForInteractiveGraph();
		page.WaitUntil(() => page.Text(_chip) == "Live", "the page to be live");
		Assert.Equal(1, store.ActiveWatches);
		Assert.True(page.IsShown(WasmWorkflowBrowser.Button("Terminate")));

		// The run ends in the store and the feed says so. Nothing asks the page to read: with the stream open, it reads on a
		// timer for nobody.
		store.Snapshot = RunFixtures.Snapshot(WorkflowStatus.Completed);
		store.History = RunFixtures.History(WorkflowStatus.Completed);
		store.Emit(RunFixtures.Checkpointed());

		page.WaitUntil(() => page.IsShown(WasmWorkflowBrowser.Button("Purge")), "the page to show that the run ended, with nobody asking it to read");
		Assert.False(page.IsShown(WasmWorkflowBrowser.Button("Terminate")));
		Assert.True(page.IsShown(WasmWorkflowBrowser.GraphNode("Step Charge, completed")));

		// The instance has finished, so the page lets go of the stream.
		page.WaitUntil(() => store.ActiveWatches == 0, "the stream to close once the run has ended");
		Assert.False(page.IsShown(_chip));
		Assert.True(page.IsShown(WasmWorkflowBrowser.Button("Refresh")));
	}

	// A rewind is only queued: the store still says Failed when the API has accepted it, and a worker creates the new
	// execution later. The page keeps following, and shows the new execution when the feed says so, without a reload.
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AnAcceptedRewind_ShowsTheNewExecutionWithoutAReload()
	{
		FakeChangeFeedWorkflowStore store = RunFixtures.RunningRunWithFeed();
		store.Snapshot = RunFixtures.Snapshot(WorkflowStatus.Failed);
		store.History = RunFixtures.History(WorkflowStatus.Failed);
		FakeWorkflowClient client = new();
		using WasmWorkflowHost host = WasmWorkflowHost.Start(store, client);
		using WasmWorkflowBrowser page = new(host.BaseAddress);
		page.Open(RUN_PATH);
		page.WaitForInteractiveGraph();
		Assert.Equal(0, store.ActiveWatches);
		page.Script("window.noReload = 1;");

		page.ClickUntil(WasmWorkflowBrowser.Button("Rewind"), () => page.IsShown(WasmWorkflowBrowser.DialogButton("Rewind")), "the confirmation of the rewind");
		page.ClickUntil(WasmWorkflowBrowser.DialogButton("Rewind"), () => client.Calls.Contains($"rewind:{RunFixtures.INSTANCE_ID}:Rewound from the UI."), "the rewind to be requested");

		// The instance still reads as failed, and the page follows it all the same: a stream is open.
		page.WaitUntil(() => store.ActiveWatches == 1, "the page to follow the instance that is to run again");
		Assert.False(page.IsShown(WasmWorkflowBrowser.Button("Terminate")));

		// A worker that is slow: the page waits for it.
		Thread.Sleep(_settle);
		Assert.Equal(1, store.ActiveWatches);

		// The worker starts the new execution and the feed says so.
		store.Snapshot = RunFixtures.Snapshot(WorkflowStatus.Running, executionId: "e-2");
		store.History = RunFixtures.History(ending: null);
		store.Executions = [RunFixtures.Snapshot(WorkflowStatus.Running, executionId: "e-2"), RunFixtures.Snapshot(WorkflowStatus.Failed)];
		store.Emit(RunFixtures.Checkpointed());

		page.WaitUntil(() => page.IsShown(WasmWorkflowBrowser.Button("Terminate")), "the page to show the run that started again");
		page.WaitUntil(() => page.Text(_executionPicker).Contains("e-2", StringComparison.Ordinal), "the new execution to be the one picked");
		Assert.Equal(1L, page.Script("return window.noReload;"));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AfterTheFirstRead_OnlyWhatFollowsInTheHistoryIsRead()
	{
		FakeChangeFeedWorkflowStore store = RunFixtures.RunningRunWithFeed();
		long last = RunFixtures.History(ending: null)[^1].SequenceNumber;
		using WasmWorkflowHost host = WasmWorkflowHost.Start(store, new FakeWorkflowClient());
		using WasmWorkflowBrowser page = new(host.BaseAddress);
		page.Open(RUN_PATH);
		page.WaitForInteractiveGraph();
		page.WaitUntil(() => page.Text(_chip) == "Live", "the page to be live");

		store.Snapshot = RunFixtures.Snapshot(WorkflowStatus.Completed);
		store.History = RunFixtures.History(WorkflowStatus.Completed);
		store.Emit(RunFixtures.Checkpointed());
		page.WaitUntil(() => page.IsShown(WasmWorkflowBrowser.Button("Purge")), "the page to show that the run ended");

		// The history is read whole while the page loads (a page that is rendered ahead reads it a second time), and every read
		// after the first resync began after the last event the page held.
		List<long?> starts = [.. store.HistoryPageStarts];
		int firstDelta = starts.IndexOf(last);
		Assert.True(firstDelta >= 1, $"No read began after the last event ({last}): {string.Join(", ", starts.Select(static start => start?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "start"))}.");
		Assert.All(starts.Take(firstDelta), static start => Assert.Null(start));
		Assert.All(starts.Skip(firstDelta), start => Assert.True(start >= last, "A read began before the last event the page held."));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AfterTheStreamIsCut_ThePageGoesOnByPolling_AndGoesLiveAgainWhenTheStreamIsBack()
	{
		FakeChangeFeedWorkflowStore store = RunFixtures.RunningRunWithFeed();
		using WasmWorkflowHost host = WasmWorkflowHost.Start(store, new FakeWorkflowClient());
		using WasmWorkflowBrowser page = new(host.BaseAddress);
		page.Open(RUN_PATH);
		page.WaitForInteractiveGraph();
		page.WaitUntil(() => page.Text(_chip) == "Live", "the page to be live");

		// The feed is lost and does not come back for now.
		store.WatchFailure = new IOException("The change feed is down.");
		store.End();
		page.WaitUntil(() => page.Text(_chip) == "Reconnecting", "the page to say that it reconnects");

		// The run ends behind the page's back, and no feed says so: only reading on a timer can show it.
		int reads = store.StateReads;
		store.Snapshot = RunFixtures.Snapshot(WorkflowStatus.Completed);
		store.History = RunFixtures.History(WorkflowStatus.Completed);
		page.WaitUntil(() => page.IsShown(WasmWorkflowBrowser.Button("Purge")), "the page to read the end of the run by polling");
		Assert.True(store.StateReads > reads);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AStreamThatComesBack_IsFollowedAgain()
	{
		FakeChangeFeedWorkflowStore store = RunFixtures.RunningRunWithFeed();
		using WasmWorkflowHost host = WasmWorkflowHost.Start(store, new FakeWorkflowClient());
		using WasmWorkflowBrowser page = new(host.BaseAddress);
		page.Open(RUN_PATH);
		page.WaitForInteractiveGraph();
		page.WaitUntil(() => page.Text(_chip) == "Live", "the page to be live");

		store.WatchFailure = new IOException("The change feed is down.");
		store.End();
		page.WaitUntil(() => page.Text(_chip) == "Reconnecting", "the page to say that it reconnects");

		// The page tries again after a pause that doubles from a second, and goes live when the stream answers.
		store.WatchFailure = null;
		page.WaitUntil(() => page.Text(_chip) == "Live", "the page to be live again");
		Assert.Equal(1, store.ActiveWatches);

		// And what the feed says is shown again, as before.
		store.Snapshot = RunFixtures.Snapshot(WorkflowStatus.Completed);
		store.History = RunFixtures.History(WorkflowStatus.Completed);
		store.Emit(RunFixtures.Checkpointed());
		page.WaitUntil(() => page.IsShown(WasmWorkflowBrowser.Button("Purge")), "the page to show the end of the run");
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ChoosingAnInterval_ChangesHowOftenThePageReads_AndIsRemembered()
	{
		FakeChangeFeedWorkflowStore store = RunFixtures.RunningRunWithFeed();
		using WasmWorkflowHost host = WasmWorkflowHost.Start(store, new FakeWorkflowClient());
		using WasmWorkflowBrowser page = new(host.BaseAddress);
		page.Open(RUN_PATH);
		page.WaitForInteractiveGraph();
		page.WaitUntil(() => page.Text(_chip) == "Live", "the page to be live");
		Assert.Equal("Live", Chosen(page));

		// A long interval: the stream is let go, and the page does not read for a good while.
		Choose(page, "30 s");
		page.WaitUntil(() => page.Text(_chip) == "Polling 30 s", "the chip to say what was chosen");
		page.WaitUntil(() => store.ActiveWatches == 0, "the stream to close, as the choice is a timer");
		Thread.Sleep(_settle);
		int reads = store.StateReads;
		Thread.Sleep(_quiet);
		Assert.Equal(reads, store.StateReads);

		// A short one: it reads again and again.
		Choose(page, "1 s");
		page.WaitUntil(() => page.Text(_chip) == "Polling 1 s", "the chip to say what was chosen");
		reads = store.StateReads;
		page.WaitUntil(() => store.StateReads >= reads + 3, "three more reads of the instance");

		// Off: nothing is read by itself.
		Choose(page, "Off");
		page.WaitUntil(() => page.Text(_chip) == "Off", "the chip to say Off");
		Thread.Sleep(_settle);
		reads = store.StateReads;
		Thread.Sleep(_quiet);
		Assert.Equal(reads, store.StateReads);

		// The choice stays with the browser.
		page.Reload();
		page.WaitForInteractiveGraph();
		page.WaitUntil(() => page.Text(_chip) == "Off", "the chip to say Off again after the page was loaded anew");
		Assert.Equal("Off", Chosen(page));
		Assert.Equal(0, store.ActiveWatches);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AHiddenTab_ClosesTheStream_AndOpensItAgainWhenItIsShown()
	{
		FakeChangeFeedWorkflowStore store = RunFixtures.RunningRunWithFeed();
		using WasmWorkflowHost host = WasmWorkflowHost.Start(store, new FakeWorkflowClient());
		using WasmWorkflowBrowser page = new(host.BaseAddress);
		page.Open(RUN_PATH);
		page.WaitForInteractiveGraph();
		page.WaitUntil(() => page.Text(_chip) == "Live", "the page to be live");

		page.Script(HIDE_THE_TAB);

		page.WaitUntil(() => page.Text(_chip) == "Paused", "the chip to say Paused");
		page.WaitUntil(() => store.ActiveWatches == 0, "the stream to close while the tab is hidden");

		page.Script(SHOW_THE_TAB);

		page.WaitUntil(() => page.Text(_chip) == "Live", "the page to be live again");
		Assert.Equal(1, store.ActiveWatches);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AHiddenTab_ReadsNothing_AndReadsOnceWhenItIsShown()
	{
		FakeChangeFeedWorkflowStore store = RunFixtures.RunningRunWithFeed();
		using WasmWorkflowHost host = WasmWorkflowHost.Start(store, new FakeWorkflowClient());
		using WasmWorkflowBrowser page = new(host.BaseAddress);
		page.Open(RUN_PATH);
		page.WaitForInteractiveGraph();
		Choose(page, "1 s");
		page.WaitUntil(() => page.Text(_chip) == "Polling 1 s", "the chip to say what was chosen");

		page.Script(HIDE_THE_TAB);

		page.WaitUntil(() => page.Text(_chip) == "Paused", "the chip to say Paused");
		Thread.Sleep(_settle);
		int reads = store.StateReads;
		Thread.Sleep(_quiet);
		Assert.Equal(reads, store.StateReads);

		page.Script(SHOW_THE_TAB);

		page.WaitUntil(() => page.Text(_chip) == "Polling 1 s", "the page to read on a timer again");
		page.WaitUntil(() => store.StateReads > reads, "a read as the tab is shown");
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void WithoutTheStream_ThePageReadsOnATimerAtTheDefaultInterval_AndLiveIsNotOffered()
	{
		FakeWorkflowStore store = new()
		{
			Snapshot = RunFixtures.Snapshot(WorkflowStatus.Running),
			History = RunFixtures.History(ending: null),
		};
		using WasmWorkflowHost host = WasmWorkflowHost.Start(store, new FakeWorkflowClient());
		using WasmWorkflowBrowser page = new(host.BaseAddress);

		page.Open(RUN_PATH);
		page.WaitForInteractiveGraph();

		page.WaitUntil(() => page.Text(_chip) == DEFAULT_CHIP, "the chip to say what the default is");
		Assert.Equal(DEFAULT_CHIP["Polling ".Length..], Chosen(page));
		int reads = store.StateReads;
		page.WaitUntil(() => store.StateReads >= reads + 2, "two more reads of the instance");

		page.DoUntil(() => page.TryClick(_choiceControl), () => page.IsShown(_openChoice), "the choice to open");
		Assert.DoesNotContain("Live", OfferedChoices(page));
		Assert.Contains("Off", OfferedChoices(page));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AFinishedInstance_OpensNoStream_AndHasOnlyRefresh()
	{
		FakeChangeFeedWorkflowStore store = new()
		{
			Snapshot = RunFixtures.Snapshot(WorkflowStatus.Completed),
			History = RunFixtures.History(WorkflowStatus.Completed),
		};
		using WasmWorkflowHost host = WasmWorkflowHost.Start(store, new FakeWorkflowClient());
		using WasmWorkflowBrowser page = new(host.BaseAddress);

		page.Open(RUN_PATH);
		page.WaitForInteractiveGraph();

		Assert.False(page.IsShown(_chip));
		Assert.False(page.IsShown(_choiceControl));
		Assert.Equal(0, store.ActiveWatches);

		// An explicit refresh still reads.
		int reads = store.StateReads;
		page.Click(WasmWorkflowBrowser.Button("Refresh"));
		page.WaitUntil(() => store.StateReads > reads, "the read that Refresh asks for");
		Assert.Equal(0, store.ActiveWatches);
	}

	private static string Chosen(WasmWorkflowBrowser page)
		=> (string?)page.Script("return document.querySelector('[data-testid=wf-live-choice]')?.textContent.trim() ?? '';") ?? string.Empty;

	private static string[] OfferedChoices(WasmWorkflowBrowser page)
		=> [.. ((IEnumerable<object>)page.Script("return Array.from(document.querySelectorAll('[role=listbox] [role=option]')).map(item => item.textContent.trim());")!).Select(static item => (string)item)];

	// Opens the choice and picks one; the click that opens it is repeated until the page, which may not be interactive yet,
	// takes it.
	private static void Choose(WasmWorkflowBrowser page, string label)
	{
		page.DoUntil(() => page.TryClick(_choiceControl), () => page.IsShown(_openChoice), "the choice of updates to open");
		page.Click(By.XPath($"//*[@role='listbox']//*[@role='option'][normalize-space(.)='{label}']"));
	}
}
