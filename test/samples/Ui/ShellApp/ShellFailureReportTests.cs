// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ui.ShellApp.Selenium;

/// <summary>
/// The report that a wait of the browser carries when it gives up: how it is written, and that the host and the browser
/// can be asked for what it holds.
/// </summary>
[Collection(nameof(ShellBrowserCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class ShellFailureReportTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Format_WritesEveryPartOfTheReport()
	{
		const string BODY = "Reports\nRendered by Static.";
		ShellFailureReport report = CreateReport(BODY, [new ShellFailureReport.ConsoleEntry("Severe", "Failed to load resource", TimeSpan.FromSeconds(1.25))]);

		string text = report.Format();

		Assert.Equal(
			string.Join(
				Environment.NewLine,
				[
					ShellFailureReport.HEADING,
					"  running: host 91.5 s (started in 0.8 s), browser 90.2 s, last asked to load an address 89.0 s ago",
					"  reloads after a failed download of a file of the page: 2",
					"  url: https://127.0.0.1:1/reports",
					"  title: Reports",
					"  page: {\"readyState\":\"complete\"}",
					"  host, asked from the test process:",
					"    GET https://127.0.0.1:1/ -> 302 Found to https://127.0.0.1:2/authorize in 12 ms",
					"  console of the browser (1 entries in 1 lines):",
					"    [Severe +1.3 s] Failed to load resource",
					$"  visible text (the first {BODY.Length} of {BODY.Length} characters):",
					"    Reports",
					"    Rendered by Static.",
				]),
			text);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Format_CutsTheLongTextAndTheMiddleOfTheConsole_AndFoldsAnEntryThatRepeats()
	{
		string body = new string('a', ShellFailureReport.MAXIMUM_BODY_LENGTH) + "END";
		ShellFailureReport.ConsoleEntry[] console =
		[
			.. Enumerable.Range(0, 100).Select(static index => new ShellFailureReport.ConsoleEntry("Info", $"entry {index}")),
			.. Enumerable.Repeat(new ShellFailureReport.ConsoleEntry("Warning", "Failed to fetch"), 5),
			new ShellFailureReport.ConsoleEntry("Severe", new string('b', ShellFailureReport.MAXIMUM_CONSOLE_MESSAGE_LENGTH) + "CUT\nsecond line"),
		];

		string text = CreateReport(body, console).Format();

		Assert.DoesNotContain("END", text, StringComparison.Ordinal);
		Assert.Contains($"(the first {ShellFailureReport.MAXIMUM_BODY_LENGTH} of {body.Length} characters)", text, StringComparison.Ordinal);
		// 106 entries make 102 lines, of which the first 15 and the last 25 are shown: the entries 15 to 76 are left out.
		Assert.Contains("(106 entries in 102 lines)", text, StringComparison.Ordinal);
		Assert.Contains("... 62 lines left out ...", text, StringComparison.Ordinal);
		Assert.Contains($"[Info] entry 14{Environment.NewLine}", text, StringComparison.Ordinal);
		Assert.DoesNotContain($"[Info] entry 15{Environment.NewLine}", text, StringComparison.Ordinal);
		Assert.DoesNotContain($"[Info] entry 76{Environment.NewLine}", text, StringComparison.Ordinal);
		Assert.Contains($"[Info] entry 77{Environment.NewLine}", text, StringComparison.Ordinal);
		Assert.Contains("[Warning] Failed to fetch (x5)", text, StringComparison.Ordinal);
		Assert.Contains($"[Severe] {new string('b', ShellFailureReport.MAXIMUM_CONSOLE_MESSAGE_LENGTH)}...", text, StringComparison.Ordinal);
		Assert.DoesNotContain("CUT", text, StringComparison.Ordinal);
		Assert.DoesNotContain("second line", text, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Format_SaysWhenNoAddressWasEverLoaded()
	{
		ShellFailureReport report = CreateReport("text", []) with { SinceNavigation = null };

		string text = report.Format();

		Assert.Contains("never asked to load an address", text, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("https://127.0.0.1:1/_framework/System.Linq.wasm - Failed to load resource: net::ERR_CERT_VERIFIER_CHANGED", true)]
	[InlineData("https://127.0.0.1:1/_framework/dotnet.js - Failed to load resource: net::ERR_FAILED", true)]
	[InlineData("https://127.0.0.1:1/_content/Lumeo/js/components.js - Failed to load resource: net::ERR_FAILED", true)]
	[InlineData("https://127.0.0.1:1/_framework/blazor.web.js - Failed to load resource: net::ERR_ABORTED", false)]
	[InlineData("https://127.0.0.1:1/_api/workflow/v1/api/default - Failed to load resource: net::ERR_FAILED", false)]
	[InlineData("https://127.0.0.1:12/_framework/dotnet.js - Failed to load resource: net::ERR_FAILED", false)]
	[InlineData("https://127.0.0.1:1/_framework/System.Linq.wasm - Failed to load resource: the server responded with a status of 404 ()", false)]
	[InlineData("https://fonts.example/css - Failed to load resource: net::ERR_BLOCKED_BY_CLIENT", false)]
	[InlineData("https://127.0.0.1:1/_framework/dotnet.js 3:4630 Uncaught TypeError: Failed to fetch", false)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void IsFailedDownloadFrom_IsTrueForANetworkErrorOnAFileOfTheSampleOnly(string message, bool expected)
		=> Assert.Equal(expected, new ShellFailureReport.ConsoleEntry("Severe", message).IsFailedDownloadFrom("https://127.0.0.1:1"));

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Probe_AsksTheSampleItsFilesItsForwarderAndTheIdentityProvider()
	{
		ShellAppHost host = ShellAppHost.Start(UiRenderMode.Server);
		await using (host.ConfigureAwait(true))
		{
			IReadOnlyList<ShellFailureReport.HostProbe> probes = host.Probe();

			Assert.Equal(4, probes.Count);
			Assert.Collection(
				probes,
				static root => Assert.StartsWith("302 Found to ", root.Outcome, StringComparison.Ordinal),
				static script => Assert.Equal("200 OK", script.Outcome),
				static forwarder => Assert.Equal("401 Unauthorized", forwarder.Outcome),
				static discovery => Assert.Equal("200 OK", discovery.Outcome));
			Assert.All(probes, static probe => Assert.True(probe.Took < TimeSpan.FromSeconds(5), probe.Format()));
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task DescribeFailure_OfAPageThatIsShown_SaysWhatTheBrowserShowsAndTheHostAnswers()
	{
		ShellAppHost host = ShellAppHost.Start(UiRenderMode.Server);
		await using (host.ConfigureAwait(true))
		{
			using ShellBrowser browser = new(host);
			await browser.OpenAsync("/reports").ConfigureAwait(true);
			browser.WaitForInteractiveReports(UiRenderMode.Server);

			string report = browser.DescribeFailure();

			Assert.StartsWith(ShellFailureReport.HEADING, report, StringComparison.Ordinal);
			Assert.Contains($"url: {new Uri(host.BaseAddress, "reports").AbsoluteUri}", report, StringComparison.Ordinal);
			Assert.Contains("title: Reports", report, StringComparison.Ordinal);
			Assert.Contains("\"marker\":{\"interactive\":\"true\",\"text\":\"Server\"}", report, StringComparison.Ordinal);
			Assert.Contains("\"navigationStatus\":200", report, StringComparison.Ordinal);
			Assert.Contains("-> 200 OK in", report, StringComparison.Ordinal);
			Assert.Contains("Rendered by Server.", report, StringComparison.Ordinal);
			// The console of the browser could be read, whatever it holds, and its entries are placed in the life of the browser.
			Assert.DoesNotContain("[unavailable]", report, StringComparison.Ordinal);
			Assert.Matches(@"\[Info \+\d+\.\d s\] ", report);
			Assert.DoesNotContain("the browser did not answer", report, StringComparison.Ordinal);
		}
	}

	private static ShellFailureReport CreateReport(string bodyText, IReadOnlyList<ShellFailureReport.ConsoleEntry> console)
		=> new()
		{
			HostRunning = TimeSpan.FromSeconds(91.5),
			HostStarted = TimeSpan.FromMilliseconds(800),
			BrowserRunning = TimeSpan.FromSeconds(90.2),
			SinceNavigation = TimeSpan.FromSeconds(89),
			Reloads = 2,
			HostProbes = [new ShellFailureReport.HostProbe("https://127.0.0.1:1/", "302 Found to https://127.0.0.1:2/authorize", TimeSpan.FromMilliseconds(12.4))],
			Url = "https://127.0.0.1:1/reports",
			Title = "Reports",
			PageState = "{\"readyState\":\"complete\"}",
			BodyText = bodyText,
			ConsoleEntries = console,
		};
}
