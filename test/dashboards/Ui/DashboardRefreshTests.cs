// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;

using GoldBull.Dashboards.Ui.Pages;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Dashboards.Ui.Tests;

[System.Diagnostics.CodeAnalysis.SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DashboardRefreshTests : DashboardsUiTestContext
{
	[Fact]
	[Trait("Case", "TC-VIEW-008")]
	public async Task Prerender_ShouldReadNothing()
	{
		HtmlRenderer renderer = new(Services, NullLoggerFactory.Instance);
		await using ConfiguredAsyncDisposable disposal = renderer.ConfigureAwait(true);

		string html = await renderer.Dispatcher.InvokeAsync(async () => (await renderer.RenderComponentAsync<DashboardView>(
			ParameterView.FromDictionary(new Dictionary<string, object?>(StringComparer.Ordinal) { ["Id"] = FakeDashboardCatalog.Id })).ConfigureAwait(true)).ToHtmlString()).ConfigureAwait(true);

		Assert.Contains("Loading", html, StringComparison.Ordinal);
		Assert.Equal(0, Catalog.Reads);
		Assert.Empty(Source.Queries);
	}

	[Fact]
	[Trait("Case", "TC-VIEW-009")]
	public async Task TimeRangeAndScope_ShouldDriveTheQueries()
	{
		Source.Scopes.AddRange([new DataScope("east", "East"), new DataScope("west", "West")]);
		IRenderedComponent<DashboardView> cut = await OpenRunningAsync().ConfigureAwait(true);

		await cut.Find("select[data-testid=dash-range]").ChangeAsync(new ChangeEventArgs { Value = "P7D" }).ConfigureAwait(true);
		await Clock.NextTimerAsync().ConfigureAwait(true);
		await cut.Find("select[data-testid=dash-scope]").ChangeAsync(new ChangeEventArgs { Value = "west" }).ConfigureAwait(true);
		await Clock.NextTimerAsync().ConfigureAwait(true);

		DataQuery last = Source.Queries[^1];
		Assert.Equal("west", last.Scope);
		Assert.Equal(TimeSpan.FromDays(7), last.TimeRange!.To - last.TimeRange.From);
		Assert.Equal(3, Source.Queries.Count);
	}

	[Fact]
	[Trait("Case", "TC-VIEW-009")]
	public async Task RefreshNow_ShouldAskAgainAndSayWhen()
	{
		IRenderedComponent<DashboardView> cut = await OpenRunningAsync().ConfigureAwait(true);

		await cut.Find("[data-testid=dash-refresh-now]").ClickAsync(new MouseEventArgs()).ConfigureAwait(true);
		await Clock.NextTimerAsync().ConfigureAwait(true);

		Assert.Equal(2, Source.Queries.Count);
		cut.WaitForAssertion(() => Assert.Contains("Last updated", cut.Markup, StringComparison.Ordinal));
	}

	[Fact]
	[Trait("Case", "TC-VIEW-012")]
	public async Task RefreshChoices_ShouldStartAtTheLowestIntervalOfTheDatasets()
	{
		Source.Floor = TimeSpan.FromSeconds(60);

		IRenderedComponent<DashboardView> cut = await OpenRunningAsync().ConfigureAwait(true);

		cut.WaitForAssertion(() => Assert.Equal(["0", "60", "300", "900"], cut.FindAll("select[data-testid=dash-refresh] option").Select(static option => option.GetAttribute("value"))));
	}

	[Fact]
	[Trait("Case", "TC-VIEW-009")]
	public async Task HiddenTab_ShouldPauseAndShownTabContinue()
	{
		IRenderedComponent<DashboardView> cut = await OpenRunningAsync().ConfigureAwait(true);

		await cut.InvokeAsync(() => cut.Instance.SetVisibilityAsync(visible: false)).ConfigureAwait(true);
		await Clock.AdvanceAsync(TimeSpan.FromMinutes(2)).ConfigureAwait(true);
		await Task.Delay(200, Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.Single(Source.Queries);

		await cut.InvokeAsync(() => cut.Instance.SetVisibilityAsync(visible: true)).ConfigureAwait(true);
		cut.WaitForAssertion(() => Assert.Equal(2, Source.Queries.Count));
	}

	[Fact]
	[Trait("Case", "TC-VIEW-009")]
	public async Task LeavingThePage_ShouldStopRefreshing()
	{
		await OpenRunningAsync().ConfigureAwait(true);

		await DisposeComponentsAsync().ConfigureAwait(true);
		await Clock.AdvanceAsync(TimeSpan.FromMinutes(2)).ConfigureAwait(true);
		await Task.Delay(200, Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Single(Source.Queries);
	}

	// Opens a dashboard that refreshes every minute and returns once the first wait has begun.
	private async Task<IRenderedComponent<DashboardView>> OpenRunningAsync()
	{
		Catalog.Definition = Catalog.Definition with { RefreshSeconds = 60 };
		IRenderedComponent<DashboardView> cut = Open(Fixtures.Widget("s", DashboardWidgetKinds.Stat));
		await Clock.NextTimerAsync().ConfigureAwait(true);
		Assert.Single(Source.Queries);

		return cut;
	}
}
