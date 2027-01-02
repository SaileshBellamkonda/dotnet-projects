// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Dashboards.Ui.Pages;

namespace GoldBull.Dashboards.Ui.Tests;

[System.Diagnostics.CodeAnalysis.SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WidgetActionTests : EditTestContext
{
	[Fact]
	[Trait("Case", "TC-VIEW-018")]
	public void Edit_ShouldHaveItsHeadingBeforeTheDashboardArrives()
	{
		Catalog.Gate = new TaskCompletionSource();

		_ = Overlays;
		Catalog.Definition = Fixtures.Definition(Fixtures.Widget("a", DashboardWidgetKinds.STAT));
		IRenderedComponent<DashboardEdit> cut = Render<DashboardEdit>(parameters => parameters.Add(page => page.Id, FakeDashboardCatalog.Id));

		Assert.Equal("Edit dashboard", cut.Find("h1").TextContent.Trim());
		Catalog.Gate.SetResult();
		cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=dash-add-widget]")));
		Assert.Equal("Edit dashboard", cut.Find("h1").TextContent.Trim());
	}

	[Fact]
	[Trait("Case", "TC-EDIT-006")]
	public async Task Buttons_ShouldMoveResizeAndDuplicate()
	{
		IRenderedComponent<DashboardEdit> cut = Three();

		await ClickAsync(cut, "later-a");
		Assert.Equal(["Title b", "Title a", "Title c"], Titles(cut));
		await ClickAsync(cut, "earlier-c");
		Assert.Equal(["Title b", "Title c", "Title a"], Titles(cut));
		await ClickAsync(cut, "narrower-b");
		await ClickAsync(cut, "taller-b");
		Assert.Equal("dash-cell dash-w-11 dash-h-large", cut.Find(".dash-cell").ClassName);
		await ClickAsync(cut, "wider-b");
		await ClickAsync(cut, "shorter-b");
		Assert.Equal("dash-cell dash-w-12 dash-h-medium", cut.Find(".dash-cell").ClassName);
		await ClickAsync(cut, "duplicate-b");
		Assert.Equal(["Title b", "Title b", "Title c", "Title a"], Titles(cut));
		Assert.Empty(Catalog.Updated);
	}

	[Fact]
	[Trait("Case", "TC-EDIT-006")]
	public async Task Buttons_ShouldDoNothingAtALimitEvenWhenClicked()
	{
		IRenderedComponent<DashboardEdit> cut = Three();

		Assert.True(cut.Find("[data-testid=earlier-a]").HasAttribute("disabled"));
		await ClickAsync(cut, "earlier-a");

		Assert.Equal(["Title a", "Title b", "Title c"], Titles(cut));
		Assert.True(cut.Find("[data-testid=dash-save]").HasAttribute("disabled"));
	}

	[Theory]
	[Trait("Case", "TC-EDIT-007")]
	[InlineData("confirm-cancel", 3)]
	[InlineData("confirm-ok", 2)]
	public async Task Remove_ShouldAskFirst(string answer, int left)
	{
		IRenderedComponent<DashboardEdit> cut = Three();

		Task removing = ClickAsync(cut, "remove-b");
		Answer(answer);
		await removing.ConfigureAwait(true);

		cut.WaitForAssertion(() => Assert.Equal(left, cut.FindAll(".dash-cell").Count));
	}

	private IRenderedComponent<DashboardEdit> Three() => Edit(
		Fixtures.Widget("a", DashboardWidgetKinds.TABLE),
		Fixtures.Widget("b", DashboardWidgetKinds.TABLE),
		Fixtures.Widget("c", DashboardWidgetKinds.TABLE));
}
