// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ui.CustomHost.Selenium;

/// <summary>
/// The workflow screens in a host that is not the GoldBull shell, in a real browser.
/// </summary>
[Collection(nameof(CustomHostCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CustomHostTests
{
	// The colours of the sample, as the browser computes them: wwwroot/host.css.
	private const string PRIMARY = "rgb(15, 118, 110)";
	private const string BACKGROUND = "rgb(245, 251, 250)";
	private const string AXIS = "rgb(13, 148, 136)";
	private const string STEP_LANE = "rgb(180, 83, 9)";
	private const string SUB_WORKFLOW_LANE = "rgb(126, 34, 206)";

	private const string START_BUTTON = "main a[href$='workflow/hubs/default/start']";

	private const string PREVIOUS_VALUE = "left-by-another-test";

	private static readonly By _instanceLink = By.LinkText("i-1");
	private static readonly By _entitiesNav = By.CssSelector("header nav a[href='workflow/hubs/default/entities']");

	[Fact]
	public async Task ADisposedSample_GivesTheVariablesBackAsTheyWere()
	{
		Environment.SetEnvironmentVariable("Authentication__Oidc__ClientId", PREVIOUS_VALUE);

		try
		{
			CustomHostApp host = CustomHostApp.Start(new Uri("http://localhost:1/"));
			await host.DisposeAsync().ConfigureAwait(true);

			Assert.Equal(PREVIOUS_VALUE, Environment.GetEnvironmentVariable("Authentication__Oidc__ClientId"));
			Assert.Null(Environment.GetEnvironmentVariable("Authentication__Mode"));
		}
		finally
		{
			Environment.SetEnvironmentVariable("Authentication__Oidc__ClientId", null);
		}
	}

	[Fact]
	public async Task ASampleThatFailsToStart_GivesTheVariablesBack_AndLeavesNothingListening()
	{
		Environment.SetEnvironmentVariable("Authentication__Oidc__ClientId", PREVIOUS_VALUE);
		Environment.SetEnvironmentVariable("WorkflowUi__BasePath", "not-a-path?");

		try
		{
			HashSet<string> before = Listening();

			Assert.ThrowsAny<Exception>(() => CustomHostApp.Start(new Uri("http://localhost:1/")));

			Assert.Equal(PREVIOUS_VALUE, Environment.GetEnvironmentVariable("Authentication__Oidc__ClientId"));
			Assert.Null(Environment.GetEnvironmentVariable("Authentication__Mode"));
			await AssertNothingNewListeningAsync(before).ConfigureAwait(true);
		}
		finally
		{
			Environment.SetEnvironmentVariable("Authentication__Oidc__ClientId", null);
			Environment.SetEnvironmentVariable("WorkflowUi__BasePath", null);
		}
	}

	[Fact]
	public async Task TheScreens_TakeTheColoursFontRadiusAndLaneColoursOfTheHost()
	{
		StubWorkflowApi api = StubWorkflowApi.Start();
		await using (api.ConfigureAwait(true))
		{
			CustomHostApp host = CustomHostApp.Start(api.BaseAddress);
			await using (host.ConfigureAwait(true))
			{
				using CustomHostBrowser browser = new(host.BaseAddress);

				await browser.OpenAsync("/workflow/hubs/default/instances").ConfigureAwait(true);
				browser.WaitForInteractivePage();
				browser.WaitUntil(() => browser.IsShown(_instanceLink), "the instance in the list");

				Assert.Equal(PRIMARY, browser.Computed(START_BUTTON, "background-color"));
				// Lumeo rounds a button 2px less than the radius the host sets, 0.75rem.
				Assert.Equal("10px", browser.Computed(START_BUTTON, "border-top-left-radius"));
				Assert.Equal(BACKGROUND, browser.Computed("body", "background-color"));
				AssertHostFont(browser.Computed("body", "font-family"));
				AssertHostFont(browser.Computed("main h1", "font-family"));
				AssertHostFont(browser.Computed(START_BUTTON, "font-family"));

				browser.Click(_instanceLink);
				browser.WaitForHeading("Order");
				browser.WaitUntil(() => browser.IsShown(By.CssSelector(".wf-graph-node--sub-workflow")), "the run graph");

				Assert.Equal(STEP_LANE, browser.Computed(".wf-graph-node--step .wf-graph-node-face", "border-left-color"));
				Assert.Equal(SUB_WORKFLOW_LANE, browser.Computed(".wf-graph-node--sub-workflow .wf-graph-node-face", "border-left-color"));
				Assert.Equal(AXIS, browser.Computed("[data-testid='wf-graph-viewport'] path[data-flow-edge]", "stroke"));
				Assert.Equal("16px", browser.Computed(".wf-graph-node-face", "border-top-left-radius"));
				Assert.Equal("16px", browser.Computed(".wf-step", "border-top-left-radius"));
				AssertHostFont(browser.Computed(".wf-graph-node-face", "font-family"));
				AssertHostFont(browser.Computed(".wf-step", "font-family"));
			}
		}
	}

	[Fact]
	public async Task EveryScreen_AndItsConfirmations_WorkWithoutAConsoleError()
	{
		StubWorkflowApi api = StubWorkflowApi.Start();
		await using (api.ConfigureAwait(true))
		{
			CustomHostApp host = CustomHostApp.Start(api.BaseAddress);
			await using (host.ConfigureAwait(true))
			{
				using CustomHostBrowser browser = new(host.BaseAddress);

				await browser.OpenAsync("/workflow/hubs/default/instances").ConfigureAwait(true);
				browser.WaitForInteractivePage();
				browser.WaitUntil(() => browser.IsShown(_instanceLink), "the instance in the list");
				// A list that opens over the page: the status filter.
				By running = By.XPath("//*[@role='listbox']//*[@role='option'][normalize-space(.)='Running']");
				browser.Click(By.CssSelector("[data-testid='wf-filter-status']"));
				browser.Click(running);
				browser.WaitUntil(() => !browser.IsShown(running), "the list of statuses to close");

				ShowInstanceAndTerminate(browser);
				StartWorkflow(browser);
				ShowEntityAndForceItsRelease(browser);
				CleanUp(browser);

				Assert.Empty(browser.TakeConsoleErrors());
				Assert.False(browser.IsShown(By.Id("blazor-error-ui")));
				AssertCalled(api, "POST /v1/api/default/workflows/i-1/terminate");
				AssertCalled(api, "POST /v1/api/default/workflows");
				AssertCalled(api, "POST /v1/api/default/entities/counter/forceReleaseLock/a");
				AssertCalled(api, "POST /v1/api/default/entities/cleanup/apply");
				// Sign-in of Ui.Shell.Server: every call carried the user's token.
				Assert.All(api.Calls, static call => Assert.Contains(" Bearer ", call, StringComparison.Ordinal));
			}
		}
	}

	[Fact]
	public async Task ATimeInADialog_IsShownInTheTimeZoneOfTheBrowser()
	{
		StubWorkflowApi api = StubWorkflowApi.Start();
		await using (api.ConfigureAwait(true))
		{
			CustomHostApp host = CustomHostApp.Start(api.BaseAddress);
			await using (host.ConfigureAwait(true))
			{
				using CustomHostBrowser browser = new(host.BaseAddress);
				// A zone that the machine of a test hardly has.
				browser.UseTimeZone("America/St_Johns");

				await browser.OpenAsync("/workflow/hubs/default/instances/i-2").ConfigureAwait(true);
				browser.WaitForInteractivePage();
				browser.Click(By.CssSelector("[aria-label='Step Reserve, completed']"));
				browser.Click(By.CssSelector("[data-testid='wf-step-rerun']"));
				By due = By.CssSelector("[role='dialog'] .wf-rerun-timers time");
				browser.WaitUntil(() => browser.IsShown(due), "the timer the re-run would set");

				browser.WaitUntil(() => browser.PageText.Contains("2026-01-02 00:30:00 -03:30", StringComparison.Ordinal), "the time of the timer in the zone of the browser");
			}
		}
	}

	[Fact]
	public async Task AZoneTheBrowserNamesByItsOlderName_IsUsed()
	{
		StubWorkflowApi api = StubWorkflowApi.Start();
		await using (api.ConfigureAwait(true))
		{
			CustomHostApp host = CustomHostApp.Start(api.BaseAddress);
			await using (host.ConfigureAwait(true))
			{
				using CustomHostBrowser browser = new(host.BaseAddress);
				// Chrome reports this zone under its older name, "Asia/Katmandu".
				browser.UseTimeZone("Asia/Kathmandu");

				await browser.OpenAsync("/workflow/hubs/default/instances/i-2").ConfigureAwait(true);
				browser.WaitForInteractivePage();

				browser.WaitUntil(() => browser.PageText.Contains("2026-01-02 08:45:00 +05:45", StringComparison.Ordinal), "the times of the instance in the zone of the browser");
			}
		}
	}

	[Fact]
	public async Task TheHost_HoldsAndServesNothingOfTheShell()
	{
		// The output of the sample is copied beside the tests. The server half, which it does use, is the control.
		Assert.True(File.Exists(Path.Combine(AppContext.BaseDirectory, "GoldBull.Ui.Shell.Server.dll")));
		Assert.False(File.Exists(Path.Combine(AppContext.BaseDirectory, "GoldBull.Ui.Shell.dll")));

		StubWorkflowApi api = StubWorkflowApi.Start();
		await using (api.ConfigureAwait(true))
		{
			CustomHostApp host = CustomHostApp.Start(api.BaseAddress);
			await using (host.ConfigureAwait(true))
			{
				using CustomHostBrowser browser = new(host.BaseAddress);

				// The root address of the host leads to the dashboard.
				await browser.OpenAsync("/").ConfigureAwait(true);
				browser.WaitForInteractivePage();
				browser.WaitForHeading("Dashboard");
				browser.WaitForText(CustomHostApp.USER_NAME);

				Assert.DoesNotContain(browser.LoadedResources, static resource => resource.Contains("_content/GoldBull.Ui.Shell/", StringComparison.Ordinal));
				Assert.Equal((long)HttpStatusCode.OK, browser.FetchStatus("_content/GoldBull.Ui/ui.css"));
				Assert.Equal((long)HttpStatusCode.NotFound, browser.FetchStatus("_content/GoldBull.Ui.Shell/shell.css"));
				browser.AssertNoSeriousOrCriticalViolations();
			}
		}
	}

	private static void ShowInstanceAndTerminate(CustomHostBrowser browser)
	{
		browser.Click(_instanceLink);
		browser.WaitForHeading("Order");
		By input = By.CssSelector(".wf-step-input");
		browser.Click(By.CssSelector("[aria-label='Step Reserve, completed']"));
		browser.WaitUntil(() => browser.IsShown(input) && browser.PageText.Contains("Reserve input", StringComparison.Ordinal), "the input of the step");

		browser.Click(By.XPath("//main//button[normalize-space(.)='Terminate']"));
		browser.Click(DialogButton("Terminate"));
		browser.WaitForText("Termination requested.");
	}

	private static void StartWorkflow(CustomHostBrowser browser)
	{
		browser.Click(By.CssSelector("header nav a[href='workflow/hubs/default/start']"));
		browser.WaitForHeading("Start workflow");
		browser.Type(By.XPath("//main//input[@id=//main//label[normalize-space(.)='Name']/@for]"), "Order");
		browser.Click(By.XPath("//main//button[normalize-space(.)='Start']"));
		// The page of the started instance.
		browser.WaitForHeading("Order");
	}

	private static void ShowEntityAndForceItsRelease(CustomHostBrowser browser)
	{
		browser.Click(_entitiesNav);
		browser.WaitForHeading("Entities");
		browser.Click(By.LinkText("@counter@a"));
		browser.WaitForHeading("@counter@a");
		browser.Click(By.XPath("//main//button[normalize-space(.)='Force release lock']"));
		browser.Click(DialogButton("Force release"));
		browser.WaitForText("Force-release of the lock held by 'i-1' requested.");
	}

	private static void CleanUp(CustomHostBrowser browser)
	{
		browser.Click(_entitiesNav);
		browser.WaitForHeading("Entities");
		browser.Click(By.XPath("//main//a[normalize-space(.)='Cleanup scan']"));
		browser.WaitForHeading("Cleanup scan");
		browser.Click(By.XPath("//main//label[contains(normalize-space(.), 'Report entities with no state and no pending work')]"));
		browser.Click(By.XPath("//main//button[normalize-space(.)='Scan']"));
		browser.Click(By.XPath("//main//button[normalize-space(.)='Apply cleanup']"));
		browser.Click(DialogButton("Delete"));
		browser.WaitForText("Deleted 1 of 1 reviewed entities.");
	}

	// A button of the confirm dialog, which the overlay provider of the host's layout shows.
	private static By DialogButton(string text) => By.XPath($"//*[@role='dialog']//button[normalize-space(.)='{text}']");

	private static void AssertCalled(StubWorkflowApi api, string request)
		=> Assert.Contains(api.Calls, call => call.StartsWith(request + " ", StringComparison.Ordinal));

	// The serif font of wwwroot/host.css, however the browser quotes the names.
	private static void AssertHostFont(string fontFamily)
		=> Assert.StartsWith("Georgia,", fontFamily.Replace("\"", string.Empty, StringComparison.Ordinal), StringComparison.Ordinal);

	private static HashSet<string> Listening()
		=> [.. System.Net.NetworkInformation.IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Select(static endpoint => endpoint.ToString())];

	// A port that was closed a moment ago may still be listed for a moment.
	private static async Task AssertNothingNewListeningAsync(HashSet<string> before)
	{
		HashSet<string> added = [];

		for (int attempt = 0; attempt < 20; attempt++)
		{
			added = [.. Listening().Except(before)];

			if (added.Count == 0)
			{
				return;
			}

			await Task.Delay(TimeSpan.FromMilliseconds(250), TestContext.Current.CancellationToken).ConfigureAwait(true);
		}

		Assert.Empty(added);
	}
}
