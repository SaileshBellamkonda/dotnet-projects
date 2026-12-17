// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;

using OpenQA.Selenium.Chrome;
using OpenQA.Selenium.Interactions;

namespace GoldBull.Ui.ShellApp.Selenium;

internal sealed partial class ShellBrowser
{
	/// <summary>Runs axe on the page and fails on a serious or critical finding.</summary>
	public void AssertNoSeriousOrCriticalViolations()
	{
		AxeResult result = new AxeBuilder(_driver).Analyze();
		AxeResultItem[] severe = [.. result.Violations.Where(static violation => violation.Impact is "serious" or "critical")];

		Assert.True(severe.Length == 0, string.Join(
			Environment.NewLine,
			[
				$"{severe.Length} serious/critical accessibility violation(s) at {_driver.Url}:",
				.. severe.Select(static violation => $"  [{violation.Impact}] {violation.Id}: {violation.Description}"
					+ $" -- {string.Join(", ", violation.Nodes.Select(static node => node.Target.ToString()))} ({violation.HelpUrl})"),
			]));
	}

	/// <summary>
	/// Collects what the browser shows and logs and whether the host answers, as the message of a wait that gave up carries it.
	/// </summary>
	/// <returns>The text of a <see cref="ShellFailureReport"/>.</returns>
	/// <remarks>
	/// The host is asked first: that does not depend on the browser, which may be too busy or hung to answer. Each thing asked
	/// of the browser has a time of its own, and once the browser has not answered, nothing more is asked of it.
	/// </remarks>
	public string DescribeFailure()
	{
		IReadOnlyList<ShellFailureReport.HostProbe> probes = _host.Probe();
		bool answers = true;

		return new ShellFailureReport
		{
			HostRunning = _host.Running,
			HostStarted = _host.StartDuration,
			BrowserRunning = _running.Elapsed,
			SinceNavigation = _navigationStarted is { } started ? Stopwatch.GetElapsedTime(started) : null,
			Reloads = ReloadsAfterFailedDownloads,
			HostProbes = probes,
			Url = Read(() => _driver.Url, static problem => $"({problem})", ref answers),
			Title = Read(() => _driver.Title, static problem => $"({problem})", ref answers),
			PageState = Read(() => (string)Script(PAGE_STATE_SCRIPT)!, static problem => $"({problem})", ref answers),
			BodyText = Read(() => _driver.FindElement(By.TagName("body")).Text, static problem => $"({problem})", ref answers),
			ConsoleEntries = Read<IReadOnlyList<ShellFailureReport.ConsoleEntry>>(
				() => [.. ReadConsole()],
				static problem => [new ShellFailureReport.ConsoleEntry("unavailable", problem)],
				ref answers),
		}.Format();
	}

	// Takes up what the browser has logged since the last time.
	private List<ShellFailureReport.ConsoleEntry> ReadConsole()
	{
		foreach (LogEntry entry in _driver.Manage().Logs.GetLog(LogType.Browser))
		{
			_console.Add(new ShellFailureReport.ConsoleEntry(entry.Level.ToString(), entry.Message, AsUtc(entry.Timestamp) - _startedAt));
		}

		return _console;
	}

	// What the browser logged until now does not tell about the page that is asked for next.
	private void MarkConsoleSeen()
	{
		try
		{
			_consoleChecked = ReadConsole().Count;
		}
		catch (WebDriverException)
		{
			// Only a way to not take an old entry for a new one; with it unread, the next look may be too eager, not too late.
		}
	}

	// The first few files that failed, as the line of the report names them.
	private static string DescribeFiles(string[] files)
	{
		const int MAXIMUM = 5;

		return files.Length <= MAXIMUM
			? string.Join("; ", files)
			: $"{string.Join("; ", files.Take(MAXIMUM))}; and {files.Length - MAXIMUM} more";
	}

	// The time of an entry of the log is a moment since the epoch, which the driver may hand over as local time.
	private static DateTime AsUtc(DateTime time) => time.Kind == DateTimeKind.Local ? time.ToUniversalTime() : DateTime.SpecifyKind(time, DateTimeKind.Utc);
}
