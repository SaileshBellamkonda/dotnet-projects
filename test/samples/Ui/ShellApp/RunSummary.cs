// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

[assembly: AssemblyFixture(typeof(GoldBull.Ui.ShellApp.Selenium.RunSummary))]

namespace GoldBull.Ui.ShellApp.Selenium;

/// <summary>
/// Counts the browsers of a run and how many of them loaded a page again after a failed download, and writes one line of it to
/// the <see cref="TestReport"/> when the run ends.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit assembly fixture; must be public to be created.")]
public sealed class RunSummary : IDisposable
{
	private static int _browsers;
	private static int _reloads;

	/// <summary>Counts a browser that was started.</summary>
	internal static void CountBrowser() => _ = Interlocked.Increment(ref _browsers);

	/// <summary>Counts a reload after a failed download.</summary>
	internal static void CountReload() => _ = Interlocked.Increment(ref _reloads);

	/// <inheritdoc/>
	public void Dispose()
		=> TestReport.Write($"Browser tests: {Volatile.Read(ref _browsers)} browsers, {Volatile.Read(ref _reloads)} reloads after a failed download.");
}
