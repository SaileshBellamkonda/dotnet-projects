// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using AngleSharp.Dom;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ui.Components;

/// <summary>
/// Covers the record table, the filter bar and the tabs kept in the address.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ListTests : KitTestContext
{
	private static readonly IReadOnlyList<RecordColumn<Row>> _columns =
	[
		new("Id") { Text = row => row.Id, SortKey = "id" },
		new("Name") { Text = row => row.Name },
	];

	private static readonly IReadOnlyList<Row> _rows = [new("1", "alpha"), new("2", "beta")];

	[Fact]
	public void Table_ShowsLoadingAndEmptyStates()
	{
		IRenderedComponent<RecordTable<Row>> table = RenderTable(parameters => { });
		Assert.Contains("Loading…", table.Find("[data-testid=ui-state]").TextContent, StringComparison.Ordinal);
		Assert.Empty(table.FindAll("table"));

		table.Render(parameters => parameters.Add(component => component.Items, []));

		Assert.Contains("Nothing here yet", table.Markup, StringComparison.Ordinal);
		Assert.Empty(table.FindAll("table"));
	}

	[Fact]
	public void Cards_LabelEveryValueWithItsColumn()
	{
		IRenderedComponent<RecordTable<Row>> table = RenderTable(parameters => parameters.Add(component => component.Items, _rows));

		Assert.Equal(2, table.FindAll("tbody tr").Count);
		Assert.Empty(table.FindAll("ul, dl"));
		IElement row = table.FindAll("tbody tr")[1];
		Assert.Equal(["Id", "Name"], row.QuerySelectorAll("td").Select(cell => cell.GetAttribute("data-label")));
		Assert.Equal(["2", "beta"], row.QuerySelectorAll("td").Select(cell => cell.TextContent.Trim()));
		Assert.Empty(table.FindAll("[role=checkbox]"));
	}

	[Fact]
	public void SelectingACard_SelectsTheSameRecordAsItsRow()
	{
		IReadOnlyCollection<Row> selected = [];
		IRenderedComponent<RecordTable<Row>> table = RenderTable(parameters => parameters
			.Add(component => component.Items, _rows)
			.Add(component => component.Selectable, true)
			.Add(component => component.RowLabel, row => row.Name)
			.Add(component => component.SelectedItemsChanged, (IReadOnlyCollection<Row> value) => selected = value));
		Assert.Equal(["Select alpha", "Select beta"], table.FindAll("tbody tr [role=checkbox]").Select(box => box.GetAttribute("aria-label")));

		table.FindAll("tbody tr [role=checkbox]")[0].Click();

		Assert.Equal("alpha", Assert.Single(selected).Name);
		Assert.Equal("true", table.FindAll("[data-testid=record-select]")[0].GetAttribute("aria-checked"));
		Assert.Contains("1 selected", table.Find("[data-testid=record-bulk-bar]").TextContent, StringComparison.Ordinal);
	}

	[Fact]
	public void AColumnTemplate_IsRenderedOnceForEachRecord()
	{
		IReadOnlyList<RecordColumn<Row>> columns = [new("Name") { Template = row => builder => builder.AddMarkupContent(0, $"<em id=\"name-{row.Id}\">{row.Name}</em>") }];

		IRenderedComponent<RecordTable<Row>> table = Render<RecordTable<Row>>(parameters => parameters
			.Add(component => component.Columns, columns)
			.Add(component => component.Items, _rows));

		Assert.Equal(["name-1", "name-2"], table.FindAll("em").Select(element => element.Id));
	}

	[Fact]
	public void EveryTableElement_NamesItsRole_SoThatTheCardLayoutKeepsThem()
	{
		IRenderedComponent<RecordTable<Row>> table = RenderTable(parameters => parameters
			.Add(component => component.Items, _rows)
			.Add(component => component.Selectable, true));

		Assert.Equal("table", table.Find("table").GetAttribute("role"));
		Assert.All(table.FindAll("thead, tbody"), element => Assert.Equal("rowgroup", element.GetAttribute("role")));
		Assert.All(table.FindAll("tr"), element => Assert.Equal("row", element.GetAttribute("role")));
		Assert.All(table.FindAll("th"), element => Assert.Equal("columnheader", element.GetAttribute("role")));
		Assert.All(table.FindAll("td"), element => Assert.Equal("cell", element.GetAttribute("role")));
		Assert.Equal(3, table.FindAll("thead th").Count);
		Assert.Equal(6, table.FindAll("tbody td").Count);
	}

	[Fact]
	public void OnlyHeadingsWithAControl_AreShownAboveTheCards()
	{
		IRenderedComponent<RecordTable<Row>> table = RenderTable(parameters => parameters
			.Add(component => component.Items, _rows)
			.Add(component => component.Selectable, true)
			.Add(component => component.SortChanged, (RecordSort _) => { }));

		Assert.Equal(
			["ui-record-control", "ui-record-control", "ui-record-title"],
			table.FindAll("thead th").Select(heading => heading.ClassList.Single(name => name.StartsWith("ui-record-", StringComparison.Ordinal))));
		// A click on the text of a label reaches the first control inside it, which has to be the box.
		Assert.Equal("record-select-all", table.Find("thead label").QuerySelector("button, input, select, textarea")?.GetAttribute("data-testid"));
		Assert.Equal("true", table.Find(".ui-record-select-all-text").GetAttribute("aria-hidden"));

		table.Render(parameters => parameters.Add(component => component.SortChanged, default(EventCallback<RecordSort>)));

		Assert.Equal(2, table.FindAll("thead th.ui-record-title").Count);
	}

	[Fact]
	public async Task LoadMore_LoadsOnceWhileALoadRuns()
	{
		int loads = 0;
		TaskCompletionSource load = new();
		IRenderedComponent<RecordTable<Row>> table = RenderTable(parameters => parameters
			.Add(component => component.Items, _rows)
			.Add(component => component.HasMore, true)
			.Add(component => component.OnLoadMore, () =>
			{
				loads++;
				return load.Task;
			}));

		Task first = table.Find("[data-testid=record-load-more]").ClickAsync(new MouseEventArgs());
		await table.Find("[data-testid=record-load-more]").ClickAsync(new MouseEventArgs()).ConfigureAwait(true);

		Assert.Equal(1, loads);
		Assert.True(table.Find("[data-testid=record-load-more]").HasAttribute("disabled"));

		load.SetResult();
		await first.ConfigureAwait(true);

		table.WaitForAssertion(() => Assert.False(table.Find("[data-testid=record-load-more]").HasAttribute("disabled")));
	}

	[Fact]
	public void Table_ShowsTheCallersEmptyContent()
	{
		IRenderedComponent<RecordTable<Row>> table = RenderTable(parameters => parameters
			.Add(component => component.Items, [])
			.Add(component => component.EmptyContent, builder => builder.AddContent(0, "No instance yet")));

		Assert.Contains("No instance yet", table.Markup, StringComparison.Ordinal);
		Assert.Empty(table.FindAll("[data-testid=ui-state]"));
	}

	[Fact]
	public void Table_IsNamedByItsCaption()
	{
		IRenderedComponent<RecordTable<Row>> table = RenderTable(parameters => parameters.Add(component => component.Items, _rows));
		Assert.Equal("Records", table.Find("table").GetAttribute("aria-label"));

		table.Render(parameters => parameters.Add(component => component.Caption, "Instances"));

		Assert.Equal("Instances", table.Find("table").GetAttribute("aria-label"));
		Assert.Equal(["col", "col"], table.FindAll("thead th").Select(heading => heading.GetAttribute("scope")));
	}

	[Fact]
	public void Table_ShowsTheTemplateOfAColumnInPlaceOfItsText()
	{
		IReadOnlyList<RecordColumn<Row>> columns = [new("Name") { Text = row => row.Name, Template = row => builder => builder.AddMarkupContent(0, $"<em>{row.Id}</em>") }];
		IRenderedComponent<RecordTable<Row>> table = Render<RecordTable<Row>>(parameters => parameters
			.Add(component => component.Columns, columns)
			.Add(component => component.Items, _rows));

		Assert.Equal(["1", "2"], table.FindAll("tbody td em").Select(cell => cell.TextContent));
		Assert.DoesNotContain("alpha", table.Markup, StringComparison.Ordinal);
	}

	[Fact]
	public void SelectingRows_ShowsTheBulkBarAndReportsThem()
	{
		IReadOnlyCollection<Row> selected = [];
		IRenderedComponent<RecordTable<Row>> table = RenderTable(parameters => parameters
			.Add(component => component.Items, _rows)
			.Add(component => component.Selectable, true)
			.Add(component => component.ItemKey, row => row.Id)
			.Add(component => component.RowLabel, row => row.Name)
			.Add(component => component.BulkActions, rows => builder => builder.AddMarkupContent(0, $"<b>{rows.Count}</b>"))
			.Add(component => component.SelectedItemsChanged, (IReadOnlyCollection<Row> value) => selected = value));
		Assert.Empty(table.FindAll("[data-testid=record-bulk-bar]"));
		Assert.Equal("Select all rows", table.Find("[data-testid=record-select-all]").GetAttribute("aria-label"));
		Assert.Equal(["Select alpha", "Select beta"], table.FindAll("[data-testid=record-select]").Select(box => box.GetAttribute("aria-label")));

		table.FindAll("tbody [role=checkbox]")[1].Click();

		Assert.Equal("beta", Assert.Single(selected).Name);
		Assert.Contains("1 selected", table.Find("[data-testid=record-bulk-bar]").TextContent, StringComparison.Ordinal);
		Assert.Equal("1", table.Find("[data-testid=record-bulk-bar] b").TextContent);
		Assert.Equal(["false", "true"], table.FindAll("[data-testid=record-select]").Select(box => box.GetAttribute("aria-checked")));

		table.Find("[data-testid=record-select-all]").Click();

		Assert.Equal(2, selected.Count);

		table.Find("[data-testid=record-clear-selection]").Click();

		Assert.Empty(selected);
		Assert.Empty(table.FindAll("[data-testid=record-bulk-bar]"));
	}

	[Fact]
	public void SelectedRows_ThatAreNoLongerListed_AreDropped()
	{
		IReadOnlyCollection<Row> selected = [];
		IRenderedComponent<RecordTable<Row>> table = RenderTable(parameters => parameters
			.Add(component => component.Items, _rows)
			.Add(component => component.Selectable, true)
			.Add(component => component.ItemKey, row => row.Id)
			.Add(component => component.SelectedItemsChanged, (IReadOnlyCollection<Row> value) => selected = value));
		table.Find("[data-testid=record-select-all]").Click();
		IReadOnlyList<Row> reloaded = [new("2", "beta again")];

		table.Render(parameters => parameters.Add(component => component.Items, reloaded));

		Assert.Equal("beta again", Assert.Single(selected).Name);
		Assert.Contains("1 selected", table.Find("[data-testid=record-bulk-bar]").TextContent, StringComparison.Ordinal);
	}

	[Fact]
	public void SortingHeading_AsksForTheNextOrder()
	{
		RecordSort? sort = null;
		IRenderedComponent<RecordTable<Row>> table = RenderTable(parameters => parameters
			.Add(component => component.Items, _rows)
			.Add(component => component.SortChanged, (RecordSort value) => sort = value));
		Assert.Single(table.FindAll("[data-testid=record-sort]"));
		Assert.Equal("none", table.Find("th").GetAttribute("aria-sort"));
		Assert.Null(table.FindAll("th")[1].GetAttribute("aria-sort"));

		table.Find("[data-testid=record-sort]").Click();
		Assert.Equal(new RecordSort("id", Descending: false), sort);

		table.Render(parameters => parameters.Add(component => component.Sort, sort));
		Assert.Equal("ascending", table.Find("th").GetAttribute("aria-sort"));

		table.Find("[data-testid=record-sort]").Click();
		Assert.Equal(new RecordSort("id", Descending: true), sort);
		table.Render(parameters => parameters.Add(component => component.Sort, sort));
		Assert.Equal("descending", table.Find("th").GetAttribute("aria-sort"));
	}

	[Fact]
	public void LoadMore_IsOfferedOnlyWhenThereIsMore()
	{
		int loads = 0;
		IRenderedComponent<RecordTable<Row>> table = RenderTable(parameters => parameters
			.Add(component => component.Items, _rows)
			.Add(component => component.OnLoadMore, () => loads++));
		Assert.Empty(table.FindAll("[data-testid=record-load-more]"));

		table.Render(parameters => parameters.Add(component => component.HasMore, true));
		table.Find("[data-testid=record-load-more]").Click();

		Assert.Equal(1, loads);

		table.Render(parameters => parameters.Add(component => component.LoadingMore, true));

		Assert.True(table.Find("[data-testid=record-load-more]").HasAttribute("disabled"));
		Assert.Equal("Loading…", table.Find("[data-testid=record-load-more]").TextContent.Trim());
	}

	[Fact]
	public void Table_DrawsRecordsThatCountAsOne()
	{
		IRenderedComponent<RecordTable<Row>> table = RenderTable(parameters => parameters
			.Add(component => component.Items, [new("1", "alpha"), new("1", "alpha")]));

		Assert.Equal(2, table.FindAll("tbody tr").Count);
	}

	[Fact]
	public void FilterBar_AppliesOnSubmitAndClears()
	{
		int applied = 0;
		int cleared = 0;
		IRenderedComponent<FilterBar> bar = Render<FilterBar>(parameters => parameters
			.Add(component => component.OnApply, () => applied++)
			.Add(component => component.OnClear, () => cleared++)
			.AddChildContent("<input />"));

		bar.Find("form").Submit();
		bar.Find("[data-testid=filter-clear]").Click();

		Assert.Equal(1, applied);
		Assert.Equal(1, cleared);
		Assert.Equal("search", bar.Find("form").GetAttribute("role"));
		Assert.Equal("submit", bar.Find("[data-testid=filter-apply]").GetAttribute("type"));
		Assert.Equal("button", bar.Find("[data-testid=filter-clear]").GetAttribute("type"));

		bar.Render(parameters => parameters.Add(component => component.Busy, true));

		Assert.True(bar.Find("[data-testid=filter-apply]").HasAttribute("disabled"));
		Assert.True(bar.Find("[data-testid=filter-clear]").HasAttribute("disabled"));
	}

	[Fact]
	public void Tabs_OpenTheOneTheAddressNames()
	{
		NavigationManager navigation = Services.GetRequiredService<NavigationManager>();
		navigation.NavigateTo("instance?tab=history");

		IRenderedComponent<UrlTabs> tabs = RenderTabs();

		tabs.WaitForAssertion(() => Assert.Contains("history panel", tabs.Markup, StringComparison.Ordinal));
		Assert.DoesNotContain("overview panel", tabs.Markup, StringComparison.Ordinal);
		Assert.Equal("true", Tab(tabs, "history").GetAttribute("aria-selected"));
		Assert.Equal("http://localhost/instance?tab=history", navigation.Uri);
	}

	[Fact]
	public void Tabs_WriteTheOpenedTabIntoTheAddress()
	{
		NavigationManager navigation = Services.GetRequiredService<NavigationManager>();
		navigation.NavigateTo("instance?step=3");
		IRenderedComponent<UrlTabs> tabs = RenderTabs();

		Tab(tabs, "history").Click();

		Assert.Equal("http://localhost/instance?step=3&tab=history", navigation.Uri);

		Tab(tabs, "overview").Click();

		Assert.Equal("http://localhost/instance?step=3", navigation.Uri);
	}

	[Fact]
	public void Tabs_FollowTheAddressWhenItChanges()
	{
		NavigationManager navigation = Services.GetRequiredService<NavigationManager>();
		IRenderedComponent<UrlTabs> tabs = RenderTabs();
		Assert.Contains("overview panel", tabs.Markup, StringComparison.Ordinal);

		navigation.NavigateTo("instance?tab=history");

		tabs.WaitForAssertion(() => Assert.Contains("history panel", tabs.Markup, StringComparison.Ordinal));
	}

	[Fact]
	public void Tabs_DrawTheIconOfATabAndReportTheOpenedOne()
	{
		string? opened = null;
		IReadOnlyList<UrlTab> list =
		[
			new("overview", "Overview", builder => builder.AddContent(0, "overview panel")) { Icon = UiIcons.INFO },
			new("history", "History", builder => builder.AddContent(0, "history panel")),
		];
		IRenderedComponent<UrlTabs> tabs = Render<UrlTabs>(parameters => parameters
			.Add(component => component.Tabs, list)
			.Add(component => component.ActiveTabChanged, (string id) => opened = id));
		Assert.NotNull(Tab(tabs, "overview").QuerySelector("svg"));
		Assert.Null(Tab(tabs, "history").QuerySelector("svg"));

		Tab(tabs, "history").Click();

		Assert.Equal("history", opened);
	}

	[Fact]
	public void Tabs_DrawAnIconGivenAsSvgMarkup()
	{
		IReadOnlyList<UrlTab> list = [new("overview", "Overview", builder => builder.AddContent(0, "panel")) { Icon = "<svg viewBox=\"0 0 24 24\"><circle r=\"4\"/></svg>" }];

		IRenderedComponent<UrlTabs> tabs = Render<UrlTabs>(parameters => parameters.Add(component => component.Tabs, list));

		Assert.NotNull(Tab(tabs, "overview").QuerySelector(".ui-svg-icon > svg > circle"));
	}

	private static IElement Tab(IRenderedComponent<UrlTabs> tabs, string id) => tabs.Find($"[data-testid=url-tab-{id}]");

	private IRenderedComponent<RecordTable<Row>> RenderTable(Action<ComponentParameterCollectionBuilder<RecordTable<Row>>> configure)
		=> Render<RecordTable<Row>>(parameters =>
		{
			parameters.Add(component => component.Columns, _columns);
			configure(parameters);
		});

	private IRenderedComponent<UrlTabs> RenderTabs()
	{
		IReadOnlyList<UrlTab> tabs =
		[
			new("overview", "Overview", builder => builder.AddContent(0, "overview panel")),
			new("history", "History", builder => builder.AddContent(0, "history panel")),
		];

		return Render<UrlTabs>(parameters => parameters.Add(component => component.Tabs, tabs));
	}

	private sealed record Row(string Id, string Name);
}
