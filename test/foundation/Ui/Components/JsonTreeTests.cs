// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using AngleSharp.Dom;

namespace GoldBull.Ui.Components;

/// <summary>
/// Covers <see cref="JsonTree"/>: native expanding, rendering on demand, expand and collapse all, copying and what is
/// not JSON.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class JsonTreeTests : KitTestContext
{
	private const string DOCUMENT = """{"name":"alpha","tags":["a","b"],"nested":{"deep":{"value":1}}}""";

	[Fact]
	public void SmallDocument_IsRenderedAheadWithTheRootOpen()
	{
		IRenderedComponent<JsonTree> tree = RenderJsonTree(DOCUMENT);

		Assert.Equal(4, tree.FindAll("details").Count);
		Assert.Single(tree.FindAll("details[open]"));
		Assert.Equal("\"alpha\"", tree.FindAll(".ui-json-value--string")[0].TextContent);
	}

	[Fact]
	public void NodeRenderedAhead_NeedsNoEventToOpen()
	{
		IRenderedComponent<JsonTree> tree = RenderJsonTree(DOCUMENT);

		IElement nested = tree.FindAll("summary")[1];

		// A summary without a handler is opened and closed by the browser alone.
		Assert.Throws<MissingEventHandlerException>(() => nested.Click());
	}

	[Fact]
	public void TogglesAreNativeAndCopyButtonsAreButtons()
	{
		IRenderedComponent<JsonTree> tree = RenderJsonTree(DOCUMENT);

		Assert.All(tree.FindAll("details"), details => Assert.Equal("SUMMARY", details.FirstElementChild?.TagName));
		Assert.NotEmpty(tree.FindAll(".ui-json-copy"));
		Assert.All(tree.FindAll(".ui-json-copy"), copy =>
		{
			Assert.Equal("BUTTON", copy.TagName);
			Assert.False(string.IsNullOrEmpty(copy.GetAttribute("aria-label")));
		});
	}

	[Fact]
	public void LargeDocument_LeavesCollapsedNodesBeyondTheLimitUnrendered()
	{
		string items = string.Join(',', Enumerable.Range(0, 5000).Select(index => string.Create(CultureInfo.InvariantCulture, $$"""{"id":{{index}},"a":1,"b":2,"c":3,"d":4,"e":5,"f":6,"g":7,"h":8,"i":9}""")));

		IRenderedComponent<JsonTree> tree = RenderJsonTree($"[{items}]");

		// The first page of the array, and below it no more than the limit allows.
		Assert.InRange(tree.FindAll("li.ui-json-node").Count, 101, 401);
		Assert.Contains("4,900 left", tree.Markup, StringComparison.Ordinal);
		IElement last = tree.FindAll("details").Last(details => details.ParentElement?.ParentElement?.ParentElement?.TagName == "DETAILS");
		Assert.Null(last.QuerySelector("ul"));
	}

	[Fact]
	public void OpeningANodeBeyondTheLimit_RendersItsChildren()
	{
		IRenderedComponent<JsonTree> tree = RenderJsonTree("""{"outer":{"inner":{"value":1}}}""", preRenderLimit: 0);
		Assert.Equal(2, tree.FindAll("details").Count);
		Assert.DoesNotContain("inner", tree.Markup, StringComparison.Ordinal);

		tree.FindAll("summary")[1].Click();

		Assert.Equal(3, tree.FindAll("details").Count);
		Assert.Contains("inner", tree.Markup, StringComparison.Ordinal);
		Assert.DoesNotContain("value", tree.FindAll("details")[2].InnerHtml, StringComparison.Ordinal);
	}

	[Fact]
	public void ExpandAllAndCollapseAll_OpenAndCloseEveryNode()
	{
		IRenderedComponent<JsonTree> tree = RenderJsonTree(DOCUMENT);

		Button(tree, "Expand all").Click();
		Assert.Equal(4, tree.FindAll("details[open]").Count);

		Button(tree, "Collapse all").Click();
		Assert.Single(tree.FindAll("details[open]"));
		Assert.Equal(4, tree.FindAll("details").Count);
	}

	[Fact]
	public void ExpandAll_StopsAtItsLimitAndSaysSo()
	{
		string items = string.Join(',', Enumerable.Repeat("""{"a":1,"b":2}""", 50));
		IRenderedComponent<JsonTree> tree = Render<JsonTree>(parameters => parameters
			.Add(component => component.Value, $"[{items}]")
			.Add(component => component.ExpandAllLimit, 70));

		Button(tree, "Expand all").Click();

		Assert.Contains("not every node is open", tree.Markup, StringComparison.Ordinal);
		Assert.Equal(11, tree.FindAll("details[open]").Count);
	}

	[Fact]
	public void ShowMore_RendersTheNextPage()
	{
		IRenderedComponent<JsonTree> tree = Render<JsonTree>(parameters => parameters
			.Add(component => component.Value, "[1,2,3,4,5]")
			.Add(component => component.PageSize, 2));
		Assert.Equal(3, tree.FindAll("li.ui-json-node").Count);

		tree.Find(".ui-json-more").Click();

		Assert.Equal(5, tree.FindAll("li.ui-json-node").Count);
		Assert.Contains("1 left", tree.Find(".ui-json-more").TextContent, StringComparison.Ordinal);
	}

	[Fact]
	public void CopyingAText_PutsTheTextItselfOnTheClipboard()
	{
		IRenderedComponent<JsonTree> tree = RenderJsonTree(DOCUMENT);

		tree.Find("button[aria-label='Copy value of name']").Click();

		Assert.Equal("alpha", Assert.Single(JSInterop.Invocations[CLIPBOARD_WRITE]).Arguments[0]);
		Assert.Contains("Copied name.", tree.Markup, StringComparison.Ordinal);
	}

	[Fact]
	public void CopyingAnObject_PutsItsJsonOnTheClipboard()
	{
		IRenderedComponent<JsonTree> tree = RenderJsonTree(DOCUMENT);

		tree.Find("button[aria-label='Copy value of nested']").Click();

		string copied = Assert.IsType<string>(Assert.Single(JSInterop.Invocations[CLIPBOARD_WRITE]).Arguments[0]);
		Assert.True(JsonNode.DeepEquals(JsonNode.Parse(copied), JsonNode.Parse("""{"deep":{"value":1}}""")));
	}

	[Theory]
	[InlineData("plain words")]
	[InlineData("{ not json")]
	[InlineData("<x>1</x>")]
	public void TextThatIsNotJson_IsShownAsItIs(string text)
	{
		IRenderedComponent<JsonTree> tree = RenderJsonTree(text);

		Assert.Equal(text, tree.Find("pre").TextContent);
		Assert.Empty(tree.FindAll("details"));
	}

	[Fact]
	public void JsonStringHoldingAnObject_IsShownDecoded()
	{
		IRenderedComponent<JsonTree> tree = RenderJsonTree("""
			"{\"count\":2}"
			""");

		Assert.Contains("Decoded from a JSON string.", tree.Markup, StringComparison.Ordinal);
		Assert.Contains("count", tree.Find("details").TextContent, StringComparison.Ordinal);
	}

	[Fact]
	public void LongText_IsCutUntilAskedFor()
	{
		string text = new('x', 1000);
		IRenderedComponent<JsonTree> tree = RenderJsonTree($$"""{"long":"{{text}}"}""");
		Assert.DoesNotContain(text, tree.Markup, StringComparison.Ordinal);

		tree.Find(".ui-json-full").Click();

		Assert.Contains(text, tree.Markup, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(null, "No value")]
	[InlineData("", "Empty value")]
	public void MissingValue_IsNamed(string? value, string expected)
	{
		IRenderedComponent<JsonTree> tree = Render<JsonTree>(parameters => parameters.Add(component => component.Value, value));

		Assert.Contains(expected, tree.Markup, StringComparison.Ordinal);
	}

	[Fact]
	public void RenderingTheSameDocumentAgain_KeepsWhatWasRendered()
	{
		IRenderedComponent<JsonTree> tree = RenderJsonTree("""{"outer":{"inner":1}}""", preRenderLimit: 0);
		tree.FindAll("summary")[1].Click();

		tree.Render(parameters => parameters.Add(component => component.Value, """{"outer":{"inner":1}}"""));

		Assert.Contains("inner", tree.Markup, StringComparison.Ordinal);
	}

	private static IElement Button(IRenderedComponent<JsonTree> tree, string text)
		=> tree.FindAll("button").Single(button => button.TextContent.Contains(text, StringComparison.Ordinal));

	private IRenderedComponent<JsonTree> RenderJsonTree(string value, int preRenderLimit = 400)
		=> Render<JsonTree>(parameters => parameters
			.Add(component => component.Value, value)
			.Add(component => component.PreRenderLimit, preRenderLimit));
}
