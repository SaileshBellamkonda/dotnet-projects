// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Text.Json;

using GoldBull.Workflow.Steps.Jira.Internal;

namespace GoldBull.Workflow.Steps.Jira;

/// <summary>
/// Covers the Atlassian Document Format, as the document structure reference of Atlassian describes it: a <c>doc</c> of version 1 holds blocks,
/// a <c>paragraph</c> holds inline nodes, the text of a <c>text</c> node is not empty, and a mention, a link or a macro is a node or a mark of
/// its own, never something read out of the text.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class JiraDocumentTests
{
	[Fact]
	public void APlainText_IsOneParagraphWithALineBreakForEachNewLine()
		=> Assert.Equal(
			"""{"type":"doc","version":1,"content":[{"type":"paragraph","content":[{"type":"text","text":"first"},{"type":"hardBreak"},{"type":"hardBreak"},{"type":"text","text":"third"}]}]}""",
			Write("first\r\n\nthird"));

	[Fact]
	public void AnEmptyText_IsADocumentWithoutContent()
		=> Assert.Equal("""{"type":"doc","version":1,"content":[]}""", Write(string.Empty));

	// What wiki markup and Markdown would act on stays text: no mark, no mention and no link is made from data.
	[Theory]
	[InlineData("[~accountid:5b10a2844c20165700ede21g] please look")]
	[InlineData("see [the fix|https://example.com] and !https://example.com/a.png!")]
	[InlineData("@Mia **bold** <b>tag</b> {panel}x{panel}")]
	[InlineData("""quote " and \ backslash""")]
	public void Markup_StaysText(string text)
	{
		using JsonDocument document = JsonDocument.Parse(Write(text));

		JsonElement paragraph = Assert.Single(document.RootElement.GetProperty("content").EnumerateArray().ToList());
		JsonElement node = Assert.Single(paragraph.GetProperty("content").EnumerateArray().ToList());
		Assert.Equal(["type", "text"], node.EnumerateObject().Select(static member => member.Name));
		Assert.Equal("text", node.GetProperty("type").GetString());
		Assert.Equal(text, node.GetProperty("text").GetString());
	}

	[Theory]
	[InlineData("one line")]
	[InlineData("first\nsecond\n\nfourth")]
	[InlineData("\nstarts and ends with a break\n")]
	public void APlainText_ComesBackAsItWasWritten(string text)
		=> Assert.Equal(text, Read(Write(text)));

	// A description that was written in Jira, with the nodes that its editor makes.
	[Fact]
	public void ADocumentFromJira_IsReadWithOneLineForEachBlock()
		=> Assert.Equal(
			"Steps\nAsk @Mia 😀 DONE\nfirst\nsecond\nrun it\nhttps://example.com/page",
			Read("""
				{"version":1,"type":"doc","content":[
					{"type":"heading","attrs":{"level":1},"content":[{"type":"text","text":"Steps"}]},
					{"type":"paragraph","content":[
						{"type":"text","text":"Ask ","marks":[{"type":"strong"}]},
						{"type":"mention","attrs":{"id":"abc","text":"@Mia"}},
						{"type":"text","text":" "},
						{"type":"emoji","attrs":{"shortName":":grinning:","text":"😀"}},
						{"type":"text","text":" "},
						{"type":"status","attrs":{"text":"DONE","color":"green"}}]},
					{"type":"paragraph","content":[]},
					{"type":"bulletList","content":[
						{"type":"listItem","content":[{"type":"paragraph","content":[{"type":"text","text":"first"}]}]},
						{"type":"listItem","content":[{"type":"paragraph","content":[{"type":"text","text":"second"}]}]}]},
					{"type":"codeBlock","content":[{"type":"text","text":"run it"}]},
					{"type":"blockCard","attrs":{"url":"https://example.com/page"}}]}
				"""));

	[Theory]
	[InlineData("null")]
	[InlineData("\"a string\"")]
	[InlineData("5")]
	[InlineData("""{"version":1,"type":"doc","content":[]}""")]
	[InlineData("""{"type":"doc","content":"none"}""")]
	[InlineData("""{"content":[{"type":"text","text":"no type on the root"}]}""")]
	public void WhatHoldsNoText_GivesNone(string document)
		=> Assert.Null(Read(document));

	private static string Write(string text) => JsonSerializer.Serialize(JiraDocument.FromPlainText(text), JiraJsonContext.Default.JiraNode);

	private static string? Read(string document)
	{
		using JsonDocument parsed = JsonDocument.Parse(document);
		return JiraDocument.ToPlainText(parsed.RootElement);
	}
}
