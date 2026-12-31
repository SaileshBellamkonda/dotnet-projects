// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Text.Json.Nodes;

using GoldBull.OpsRotaPlus.Ui.Pages;

namespace GoldBull.OpsRotaPlus.Ui;

/// <summary>The alert list: what it shows first, its filters and how it keeps itself current.</summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AlertListPageTests : OpsRotaPlusUiTestContext
{
	private const string LIST = nameof(IOpsRotaPlusApiClient.ListAlertsAsync);

	private static readonly Guid _first = Guid.Parse("00000000-0000-0000-0000-000000000001");

	[Fact]
	public void Alerts_ShowsTheOpenAndUnacknowledgedOnesWithSeverityAndDeadline()
	{
		Returns(Alert(_first, resolveBy: Now.AddHours(4), origin: "SlaTarget"));

		IRenderedComponent<AlertListPage> page = Render<AlertListPage>();

		page.WaitForAssertion(() => Assert.Single(page.FindAll("[data-testid=alert-card]")));
		Assert.Equal("DiskFull", page.Find("[data-testid=alert-title]").TextContent.Trim());
		Assert.Contains("High", page.Find("[data-testid=alert-severity]").TextContent, StringComparison.Ordinal);
		Assert.Contains("2026-03-01 12:00", page.Find("[data-testid=alert-deadline]").TextContent, StringComparison.Ordinal);
		Assert.Contains("network", page.Find("[data-testid=alert-card]").TextContent, StringComparison.Ordinal);
		Assert.Equal($"opsrotaplus/alerts/{_first}", page.Find("[data-testid=alert-card] a").GetAttribute("href"));
		Assert.Equal(["Open", "Unacknowledged"], (string[])Asked()[0]!);
		Assert.Empty(page.FindAll("table"));
	}

	[Fact]
	public void Alerts_ATitleFromUntrustedLabels_IsText()
	{
		Returns(Alert(_first, data: new JsonObject { ["labels"] = new JsonObject { ["alertname"] = "<img src=x onerror=alert(1)>" } }));

		IRenderedComponent<AlertListPage> page = Render<AlertListPage>();

		page.WaitForAssertion(() => Assert.Contains("<img", page.Find("[data-testid=alert-title]").TextContent, StringComparison.Ordinal));
		Assert.Empty(page.FindAll("img"));
	}

	[Fact]
	public void Alerts_AFilterChange_AsksForItAndKeepsAtLeastNothingStale()
	{
		Returns(Alert(_first));
		IRenderedComponent<AlertListPage> page = Render<AlertListPage>();
		page.WaitForAssertion(() => Assert.Single(page.FindAll("[data-testid=alert-card]")));

		page.Find("[data-testid=filter-status-Resolved]").Change(true);
		page.Find("[data-testid=filter-severity-Critical]").Change(true);
		page.Find("[data-testid=filter-group]").Change(GroupId.ToString());

		page.WaitForAssertion(() =>
		{
			object?[] last = [.. Api.Calls.Last(static call => call.Name == LIST).Arguments];
			Assert.Equal(["Open", "Unacknowledged", "Resolved"], (string[])last[0]!);
			Assert.Equal(["Critical"], (string[])last[1]!);
			Assert.Equal(GroupId, (Guid?)last[2]);
		});
	}

	[Fact]
	public void Alerts_RefreshByThemselves_AndStopWhenThePageIsGone()
	{
		Returns(Alert(_first));
		IRenderedComponent<AlertListPage> page = Render<AlertListPage>();
		page.WaitForAssertion(() => Assert.Single(page.FindAll("[data-testid=alert-card]")));
		Assert.Equal([TimeSpan.FromSeconds(15)], Clock.Timers);

		Returns(Alert(_first), Alert(Guid.NewGuid()));
		Clock.Tick();

		page.WaitForAssertion(() => Assert.Equal(2, page.FindAll("[data-testid=alert-card]").Count));
		page.Instance.Dispose();
		Assert.Empty(Clock.Timers);
	}

	[Fact]
	public void Alerts_ARefreshThatFails_KeepsTheListAndSaysSo()
	{
		Returns(Alert(_first));
		IRenderedComponent<AlertListPage> page = Render<AlertListPage>();
		page.WaitForAssertion(() => Assert.Single(page.FindAll("[data-testid=alert-card]")));

		Api.Returns(LIST, FakeApi.Answer<AlertPageResponse>(null, HttpStatusCode.ServiceUnavailable));
		Clock.Tick();

		page.WaitForAssertion(() => Assert.Contains("could not be reached", page.Find("[data-testid=alerts-stale]").TextContent, StringComparison.Ordinal));
		Assert.Single(page.FindAll("[data-testid=alert-card]"));
	}

	[Fact]
	public void Alerts_WithMoreThanOnePage_ShowsTheNextOnRequestAndKeepsItOnRefresh()
	{
		Api.Returns(LIST, arguments => arguments[7] is null
			? Page("next", Alert(_first))
			: Page(null, Alert(Guid.NewGuid())));
		IRenderedComponent<AlertListPage> page = Render<AlertListPage>();
		page.WaitForAssertion(() => Assert.Single(page.FindAll("[data-testid=alert-card]")));

		page.Find("[data-testid=alerts-more]").Click();

		page.WaitForAssertion(() => Assert.Equal(2, page.FindAll("[data-testid=alert-card]").Count));
		Assert.Empty(page.FindAll("[data-testid=alerts-more]"));
		Clock.Tick();
		page.WaitForAssertion(() => Assert.Equal(4, Api.Calls.Count(static call => call.Name == LIST)));
		Assert.Equal(2, page.FindAll("[data-testid=alert-card]").Count);
	}

	[Fact]
	public void Alerts_WithoutAny_SaysSo()
	{
		Returns();

		IRenderedComponent<AlertListPage> page = Render<AlertListPage>();

		page.WaitForAssertion(() => Assert.Contains("No alerts", page.Find("[data-testid=ui-state]").TextContent, StringComparison.Ordinal));
	}

	private static ApiResponse<AlertPageResponse> Page(string? continuation, params AlertResponse[] alerts)
		=> FakeApi.Answer(new AlertPageResponse { Alerts = alerts, ContinuationToken = continuation });

	private void Returns(params AlertResponse[] alerts) => Api.Returns(LIST, Page(null, alerts));

	private IReadOnlyList<object?> Asked() => Api.Calls.First(static call => call.Name == LIST).Arguments;
}
