// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using AngleSharp.Dom;

namespace GoldBull.Ui.Components;

/// <summary>
/// Covers <see cref="JsonViewer"/>: the table of an array of objects, the schema view, the shapes that only the tree
/// shows, the bounds of a large document and that nothing in a document becomes markup.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class JsonViewerTests : KitTestContext
{
	private const string ORDERS = """[{"id":1,"name":"a"},{"id":2,"name":null,"tags":["x"],"extra":{"a":1,"b":2}}]""";

	[Fact]
	public void AnArrayOfObjects_CanBeSeenAsATable()
	{
		IRenderedComponent<JsonViewer> viewer = RenderViewer(ORDERS);
		Assert.Equal(["Tree", "Table", "Schema"], Choices(viewer));
		Assert.Single(viewer.FindAll("[data-testid=json-tree]"));

		Choose(viewer, "Table");

		Assert.Empty(viewer.FindAll("[data-testid=json-tree]"));
		Assert.Equal(["#", "id", "name", "tags", "extra"], viewer.FindAll("thead th").Select(static cell => cell.TextContent));
		IReadOnlyList<IElement> rows = viewer.FindAll("tbody tr");
		Assert.Equal(2, rows.Count);
		Assert.Equal(["1", "a"], rows[0].QuerySelectorAll("td").Take(2).Select(static cell => cell.TextContent.Trim()));
		Assert.Contains("not present", rows[0].QuerySelectorAll("td")[2].TextContent, StringComparison.Ordinal);
		Assert.Equal(
			["2", "null", "[1 item]", "{2 properties}"],
			rows[1].QuerySelectorAll("td").Select(static cell => cell.TextContent.Trim()));
		Assert.Equal("true", viewer.Find("[data-testid=json-view-table]").GetAttribute("aria-selected"));
		Assert.Equal("View of JSON document", viewer.Find("[role=tablist]").GetAttribute("aria-label"));
	}

	[Fact]
	public void TheSchemaView_ListsThePropertiesAndTheirTypes()
	{
		IRenderedComponent<JsonViewer> viewer = RenderViewer("""{"id":1,"price":2.5,"lines":[{"sku":"a","qty":1},{"sku":null}],"codes":[1,"b",2.5],"note":null,"done":true}""");
		Assert.Equal(["Tree", "Schema"], Choices(viewer));

		Choose(viewer, "Schema");

		Assert.Equal(
			[
				("id", "integer"),
				("price", "number"),
				("lines", "array of object"),
				("lines[].sku", "string | null"),
				("lines[].qty", "integer (in 1 of 2)"),
				("codes", "array of (string | number)"),
				("note", "null"),
				("done", "boolean"),
			],
			SchemaRows(viewer));
	}

	[Fact]
	public void TheSchemaOfAnArray_ReadsItsObjectsTogether()
	{
		IRenderedComponent<JsonViewer> viewer = RenderViewer("""[{"a":1},{"a":2.5,"b":{"c":"d"}}]""");

		Choose(viewer, "Schema");

		Assert.Contains("An array of 2 objects.", viewer.Markup, StringComparison.Ordinal);
		Assert.Equal([("[].a", "number"), ("[].b", "object (in 1 of 2)"), ("[].b.c", "string")], SchemaRows(viewer));
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("not json")]
	[InlineData("[1,2,3]")]
	[InlineData("""[{"a":1},2]""")]
	[InlineData("[]")]
	[InlineData("{}")]
	[InlineData("5")]
	[InlineData("\"text\"")]
	public void AnyOtherShape_IsShownByTheTreeAlone(string? value)
	{
		IRenderedComponent<JsonViewer> viewer = RenderViewer(value);

		Assert.Empty(Choices(viewer));
		Assert.Single(viewer.FindComponents<JsonTree>());
	}

	[Fact]
	public void ADocumentInAJsonString_HasTheViewsOfWhatItHolds()
	{
		IRenderedComponent<JsonViewer> viewer = RenderViewer("""
			"[{\"id\":7}]"
			""");

		Choose(viewer, "Table");

		Assert.Equal("7", viewer.Find("tbody td").TextContent.Trim());
	}

	[Fact]
	public void ALargeDocument_StaysBounded()
	{
		string properties = string.Join(',', Enumerable.Range(0, 80).Select(static column => string.Create(CultureInfo.InvariantCulture, $"\"p{column}\":{column}")));
		string document = $"[{string.Join(',', Enumerable.Repeat($"{{{properties},\"long\":\"{new string('x', 1000)}\"}}", 500))}]";
		IRenderedComponent<JsonViewer> viewer = RenderViewer(document);

		Choose(viewer, "Table");

		Assert.Equal(100, viewer.FindAll("tbody tr").Count);
		Assert.Equal(51, viewer.FindAll("thead th").Count);
		Assert.Contains("31 more properties are not shown", viewer.Markup, StringComparison.Ordinal);

		viewer.Find(".ui-json-more-rows").Click();

		Assert.Equal(200, viewer.FindAll("tbody tr").Count);
		Assert.Equal("Show more rows (300 left)", viewer.Find(".ui-json-more-rows").TextContent.Trim());

		Choose(viewer, "Schema");

		Assert.Equal(81, viewer.FindAll("tbody tr").Count);
		Assert.Contains("the schema was read from a part of it", viewer.Markup, StringComparison.Ordinal);
	}

	[Fact]
	public void ALongTextInACell_IsCut()
	{
		IRenderedComponent<JsonViewer> viewer = RenderViewer($$"""[{"long":"{{new string('x', 1000)}}"}]""");

		Choose(viewer, "Table");

		Assert.Equal(new string('x', 200) + "…", viewer.Find("tbody td").TextContent.Trim());
	}

	[Theory]
	[InlineData("Table")]
	[InlineData("Schema")]
	public void MarkupInADocument_IsShownAsText(string view)
	{
		IRenderedComponent<JsonViewer> viewer = RenderViewer("""[{"<img src=x>":"<img src=y onerror=alert(1)>"}]""");

		Choose(viewer, view);

		Assert.Empty(viewer.FindAll("img"));
		Assert.Contains("<img src=x>", viewer.Find("table").TextContent, StringComparison.Ordinal);
	}

	[Fact]
	public void ANewDocumentWithoutTheChosenView_IsShownByTheTree()
	{
		IRenderedComponent<JsonViewer> viewer = RenderViewer(ORDERS);
		Choose(viewer, "Table");

		viewer.Render(parameters => parameters.Add(component => component.Value, """{"a":1}"""));

		Assert.Empty(viewer.FindAll("table"));
		Assert.Single(viewer.FindAll("[data-testid=json-tree]"));
		Assert.Equal("true", viewer.Find("[data-testid=json-view-tree]").GetAttribute("aria-selected"));
	}

	private static IEnumerable<string> Choices(IRenderedComponent<JsonViewer> viewer)
		=> [.. viewer.FindAll("[role=tab]").Select(static tab => tab.TextContent.Trim())];

	private static void Choose(IRenderedComponent<JsonViewer> viewer, string view)
		=> viewer.FindAll("[role=tab]").Single(tab => string.Equals(tab.TextContent.Trim(), view, StringComparison.Ordinal)).Click();

	private static IEnumerable<(string Path, string Type)> SchemaRows(IRenderedComponent<JsonViewer> viewer)
		=> [.. viewer.FindAll(".ui-json-schema tbody tr").Select(static row => (row.QuerySelector("th")!.TextContent, row.QuerySelector("td")!.TextContent))];

	private IRenderedComponent<JsonViewer> RenderViewer(string? value)
		=> Render<JsonViewer>(parameters => parameters.Add(component => component.Value, value));
}
