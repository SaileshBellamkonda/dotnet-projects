// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Dashboards.Ui.Pages;

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Dashboards.Ui.Tests;

[System.Diagnostics.CodeAnalysis.SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DashboardListTests : DashboardsUiTestContext
{
	[Fact]
	[Trait("Case", "TC-VIEW-001")]
	public void List_ShouldShowFavouritesOwnAndSharedDashboards()
	{
		Catalog.Summaries.Add(Fixtures.Summary(Guid.NewGuid(), "Mine"));
		Catalog.Summaries.Add(Fixtures.Summary(Guid.NewGuid(), "Theirs", isOwner: false));
		Catalog.Summaries.Add(Fixtures.Summary(Guid.NewGuid(), "Starred", isFavorite: true));

		IRenderedComponent<DashboardList> cut = Render<DashboardList>();

		cut.WaitForAssertion(() =>
		{
			Assert.Contains("Starred", cut.Find("[data-testid=dash-list-favourites]").TextContent, StringComparison.Ordinal);
			Assert.Contains("Mine", cut.Find("[data-testid=dash-list-mine]").TextContent, StringComparison.Ordinal);
			Assert.DoesNotContain("Theirs", cut.Find("[data-testid=dash-list-mine]").TextContent, StringComparison.Ordinal);
			Assert.Contains("Theirs", cut.Find("[data-testid=dash-list-shared]").TextContent, StringComparison.Ordinal);
		});
	}

	[Theory]
	[Trait("Case", "TC-VIEW-001")]
	[InlineData(DashboardStatus.SignInRequired, "Sign in again")]
	[InlineData(DashboardStatus.Failed, "Something went wrong")]
	public void List_ShouldSayWhyItIsMissing(DashboardStatus status, string heading)
	{
		Catalog.Status = status;

		IRenderedComponent<DashboardList> cut = Render<DashboardList>();

		cut.WaitForAssertion(() => Assert.Contains(heading, cut.Markup, StringComparison.Ordinal));
	}

	[Fact]
	[Trait("Case", "TC-VIEW-015")]
	public void Template_ShouldBecomeADashboardAndOpen()
	{
		Source.Templates.Add(new DataTemplate("overview", "Overview", """{"schemaVersion":1,"title":"From template","widgets":[]}"""));
		IRenderedComponent<DashboardList> cut = Render<DashboardList>();
		cut.WaitForAssertion(() => Assert.Contains("Overview", cut.Markup, StringComparison.Ordinal));

		cut.Find("[data-testid=dash-template-overview] button").Click();

		cut.WaitForAssertion(() =>
		{
			Assert.Equal("From template", Assert.Single(Catalog.Created).Title);
			Assert.EndsWith($"dashboards/{FakeDashboardCatalog.Id}", Services.GetRequiredService<NavigationManager>().Uri, StringComparison.Ordinal);
		});
	}
}
