// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Dashboards.Ui.Pages;

namespace GoldBull.Dashboards.Ui.Tests;

[System.Diagnostics.CodeAnalysis.SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WidgetEditorTests : EditTestContext
{
	[Theory]
	[Trait("Case", "TC-EDIT-003")]
	[InlineData("byStatus", "bar,stat,table")]
	[InlineData("trend", "timeSeries,table")]
	[InlineData("list", "table")]
	public async Task Editor_ShouldOfferOnlyVisualizationsThatFitTheShape(string dataset, string kinds)
	{
		ArgumentNullException.ThrowIfNull(kinds);
		IRenderedComponent<DashboardEdit> cut = Edit();
		await ClickAsync(cut, "dash-add-widget");

		await ChangeAsync(cut, "dash-editor-dataset", dataset);

		Assert.Equal(kinds.Split(','), cut.FindAll("[data-testid=dash-editor-kind] option").Select(static option => option.GetAttribute("value")));
	}

	[Fact]
	[Trait("Case", "TC-EDIT-004")]
	public async Task Editor_ShouldOfferAndKeepOnlyDeclaredChoices()
	{
		DashboardWidget widget = Fixtures.Widget("w", DashboardWidgetKinds.Bar) with
		{
			Data = new DashboardWidgetData
			{
				Source = "demo",
				Dataset = "byStatus",
				Filters = [new DashboardFilter { Field = "secret", Operator = "equals", Values = ["x"] }],
			},
		};
		IRenderedComponent<DashboardEdit> cut = Edit(widget);
		await ClickAsync(cut, "configure-w");

		Assert.Equal(["", "Running", "Failed"], cut.FindAll("[data-testid=dash-filter-status] option").Select(static option => option.GetAttribute("value")));
		Assert.Empty(cut.FindAll("[data-testid=dash-filter-secret]"));
		await ChangeAsync(cut, "dash-filter-status", "Failed");
		await ClickAsync(cut, "dash-editor-apply");
		await ClickAsync(cut, "dash-save");

		DashboardFilter filter = Assert.Single(Assert.Single(Assert.Single(Catalog.Updated).Definition.Widgets).Data!.Filters);
		Assert.Equal(("status", "equals", "Failed"), (filter.Field, filter.Operator, Assert.Single(filter.Values)));
	}

	[Fact]
	[Trait("Case", "TC-EDIT-005")]
	public async Task Editor_ShouldPreviewWhatIsChosen()
	{
		Source.Handler = static _ => Fixtures.Result([Fixtures.Dimension("name")], [Fixtures.Text("order-7")]);
		IRenderedComponent<DashboardEdit> cut = Edit();
		await ClickAsync(cut, "dash-add-widget");
		await ChangeAsync(cut, "dash-editor-dataset", "list");
		await ChangeAsync(cut, "dash-filter-op-name", "startsWith");
		await ChangeAsync(cut, "dash-filter-name", "order");

		await ClickAsync(cut, "dash-editor-preview");

		cut.WaitForAssertion(() => Assert.Contains("order-7", cut.Find("[data-testid=dash-preview]").TextContent, StringComparison.Ordinal));
		Assert.Equal(DataFilterOperator.StartsWith, Assert.Single(Assert.Single(Source.Queries).Filters).Operator);
	}

	[Fact]
	[Trait("Case", "TC-EDIT-004")]
	public async Task Editor_ShouldSayWhyAChoiceCannotBeApplied()
	{
		IRenderedComponent<DashboardEdit> cut = Edit();
		await ClickAsync(cut, "dash-add-widget");
		await ChangeAsync(cut, "dash-editor-title", new string('x', 201));

		await ClickAsync(cut, "dash-editor-apply");

		Assert.Contains("too long", cut.Find("[data-testid=dash-editor-problems]").TextContent, StringComparison.Ordinal);
		Assert.Empty(cut.FindAll(".dash-cell"));
	}

	[Fact]
	[Trait("Case", "TC-EDIT-012")]
	public async Task NewDashboard_ShouldBeCreatedOnlyBySaving()
	{
		_ = Overlays;
		Navigation.NavigateTo("dashboards/new");
		IRenderedComponent<DashboardEdit> cut = Render<DashboardEdit>();
		cut.WaitForElement("[data-testid=dash-add-widget]");
		await ChangeAsync(cut, "dash-title", "Mine");
		await ClickAsync(cut, "dash-add-widget");
		await ChangeAsync(cut, "dash-editor-source", "@text");
		await ChangeAsync(cut, "dash-editor-text", "Hello");
		await ChangeAsync(cut, "dash-editor-title", "Note");
		await ClickAsync(cut, "dash-editor-apply");
		Assert.Empty(Catalog.Created);

		await ClickAsync(cut, "dash-save");

		DashboardDefinition created = Assert.Single(Catalog.Created);
		Assert.Equal("Mine", created.Title);
		Assert.Equal("Hello", Assert.Single(created.Widgets).Options["text"].GetString());
		Assert.EndsWith($"dashboards/{FakeDashboardCatalog.Id}", Navigation.Uri, StringComparison.Ordinal);
	}
}
