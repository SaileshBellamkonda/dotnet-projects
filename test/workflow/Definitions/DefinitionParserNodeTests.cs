// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Definitions;

/// <summary>Reading of the document header and of every node kind.</summary>
public sealed class DefinitionParserNodeTests
{
	[Fact]
	public void Parse_ShouldReadTheDocumentMembers()
	{
		DefinitionDocument document = Read("""
			{
				"format": 1,
				"name": "team/order",
				"description": "Takes an order.",
				"input": { "type": "object", "properties": { "id": { "type": "string" } } },
				"body": [],
				"output": "steps.a.output",
				"depth": 2
			}
			""");

		Assert.Equal(1, document.Format);
		Assert.Equal("team/order", document.Name);
		Assert.Equal("Takes an order.", document.Description);
		Assert.Equal("object", (string?)document.Input?["type"]);
		Assert.Empty(document.Body);
		Assert.Equal("steps.a.output", document.Output);
		Assert.Equal(2, document.Depth);
	}

	[Fact]
	public void Parse_ShouldReadAStepNode()
	{
		DefinitionStepNode node = ReadNode<DefinitionStepNode>("""
			{
				"id": "a", "kind": "step", "name": "Demo/Run", "version": "V1",
				"args": { "literal": { "k": 1 }, "computed": { "expr": "input.id" }, "nothing": null },
				"retry": { "maxAttempts": 3, "firstRetryInterval": "PT5S", "backoffCoefficient": 2, "maxRetryInterval": "PT1M", "retryTimeout": "PT1H" },
				"timeout": "PT30S",
				"catch": [ { "id": "b", "kind": "fail", "message": "no" } ],
				"parameters": [ "literal", "computed" ],
				"connectionPaths": [ "/0/connection" ],
				"secretPaths": [ "/1/*/token" ]
			}
			""");

		Assert.Equal("a", node.Id);
		Assert.Equal("Demo/Run", node.Name);
		Assert.Equal("V1", node.Version);
		Assert.Equal(1, (int?)node.Args["literal"].Literal?["k"]);
		Assert.Null(node.Args["literal"].Expression);
		Assert.Equal("input.id", node.Args["computed"].Expression);
		Assert.Null(node.Args["computed"].Literal);
		Assert.Null(node.Args["nothing"].Literal);
		Assert.Null(node.Args["nothing"].Expression);
		Assert.Equal(3, node.Retry?.MaxAttempts);
		Assert.Equal(TimeSpan.FromSeconds(5), node.Retry?.FirstRetryInterval);
		Assert.Equal(2d, node.Retry?.BackoffCoefficient);
		Assert.Equal(TimeSpan.FromMinutes(1), node.Retry?.MaxRetryInterval);
		Assert.Equal(TimeSpan.FromHours(1), node.Retry?.RetryTimeout);
		Assert.Equal(TimeSpan.FromSeconds(30), node.Timeout);
		Assert.Equal("b", Assert.Single(node.Catch).Id);
		Assert.Equal(["literal", "computed"], node.Parameters);
		Assert.Equal(["/0/connection"], node.ConnectionPaths);
		Assert.Equal(["/1/*/token"], node.SecretPaths);
	}

	// Only an object whose one member is "expr" is an expression.
	[Fact]
	public void Parse_ShouldKeepAnObjectWithMoreThanAnExpressionAsALiteral()
	{
		DefinitionStepNode node = ReadNode<DefinitionStepNode>("""
			{ "id": "a", "kind": "step", "name": "Demo/Run", "version": "V1", "args": { "x": { "expr": "y", "other": 1 } } }
			""");

		Assert.Null(node.Args["x"].Expression);
		Assert.Equal("y", (string?)node.Args["x"].Literal?["expr"]);
	}

	[Fact]
	public void Parse_ShouldReadASequenceNode()
	{
		DefinitionSequenceNode node = ReadNode<DefinitionSequenceNode>(DefinitionJson.Sequence("1", DefinitionJson.Set("b")));

		Assert.Equal("b", Assert.Single(node.Body).Id);
	}

	[Fact]
	public void Parse_ShouldReadASwitchNode()
	{
		DefinitionSwitchNode node = ReadNode<DefinitionSwitchNode>($$"""
			{ "id": "a", "kind": "switch", "cases": [ { "when": "input.x", "body": [ {{DefinitionJson.Set("b")}} ] } ], "default": [ {{DefinitionJson.Set("c")}} ] }
			""");

		DefinitionSwitchCase only = Assert.Single(node.Cases);
		Assert.Equal("input.x", only.When);
		Assert.Equal("b", Assert.Single(only.Body).Id);
		Assert.Equal("c", Assert.Single(node.DefaultBody).Id);
	}

	[Fact]
	public void Parse_ShouldReadAParallelNode()
	{
		DefinitionParallelNode node = ReadNode<DefinitionParallelNode>($$"""
			{ "id": "a", "kind": "parallel", "branches": [ {{DefinitionJson.Set("b")}}, {{DefinitionJson.Set("c")}} ] }
			""");

		Assert.Equal(["b", "c"], node.Branches.Select(static branch => branch.Id));
	}

	[Fact]
	public void Parse_ShouldReadAForEachNode()
	{
		DefinitionForEachNode node = ReadNode<DefinitionForEachNode>($$"""
			{ "id": "a", "kind": "forEach", "items": "input.list", "maxItems": 10, "maxParallel": 2, "body": [ {{DefinitionJson.Set("b")}} ] }
			""");

		Assert.Equal("input.list", node.Items);
		Assert.Equal(10, node.MaxItems);
		Assert.Equal(2, node.MaxParallel);
		Assert.Equal("b", Assert.Single(node.Body).Id);
	}

	[Fact]
	public void Parse_ShouldReadADelayNode()
	{
		DefinitionDelayNode node = ReadNode<DefinitionDelayNode>("""{ "id": "a", "kind": "delay", "duration": "P1DT2H" }""");

		Assert.Equal(new TimeSpan(1, 2, 0, 0), node.Duration);
	}

	[Fact]
	public void Parse_ShouldReadAnEventNode()
	{
		DefinitionEventNode node = ReadNode<DefinitionEventNode>("""{ "id": "a", "kind": "event", "name": "paid", "timeout": "PT10M" }""");

		Assert.Equal("paid", node.Name);
		Assert.Equal(TimeSpan.FromMinutes(10), node.Timeout);
	}

	[Fact]
	public void Parse_ShouldReadAnApprovalNode()
	{
		DefinitionApprovalNode node = ReadNode<DefinitionApprovalNode>("""
			{ "id": "a", "kind": "approval", "group": "finance", "description": { "expr": "input.text" }, "timeout": "P2D" }
			""");

		Assert.Equal("finance", node.Group);
		Assert.Equal("input.text", node.Description?.Expression);
		Assert.Equal(TimeSpan.FromDays(2), node.Timeout);
	}

	[Fact]
	public void Parse_ShouldReadAWorkflowNode()
	{
		DefinitionWorkflowNode node = ReadNode<DefinitionWorkflowNode>("""
			{ "id": "a", "kind": "workflow", "name": "Definition/team/ship", "version": "V2", "input": { "expr": "input" }, "connectionPaths": [ "/c" ], "secretPaths": [] }
			""");

		Assert.Equal("Definition/team/ship", node.Name);
		Assert.Equal("V2", node.Version);
		Assert.Equal("input", node.Input?.Expression);
		Assert.Equal(["/c"], node.ConnectionPaths);
		Assert.Empty(Assert.IsAssignableFrom<IReadOnlyList<string>>(node.SecretPaths));
	}

	[Fact]
	public void Parse_ShouldReadASetNode()
	{
		DefinitionSetNode node = ReadNode<DefinitionSetNode>("""{ "id": "a", "kind": "set", "values": { "total": "input.n", "name": "input.name" } }""");

		Assert.Equal("input.n", node.Values["total"]);
		Assert.Equal("input.name", node.Values["name"]);
	}

	[Fact]
	public void Parse_ShouldReadAFailNode()
	{
		DefinitionFailNode node = ReadNode<DefinitionFailNode>("""{ "id": "a", "kind": "fail", "message": "Not in stock." }""");

		Assert.Equal("Not in stock.", (string?)node.Message.Literal);
	}

	private static DefinitionDocument Read(string source)
	{
		DefinitionParseResult result = DefinitionParser.Parse(source);

		Assert.Empty(result.Problems);
		return Assert.IsType<DefinitionDocument>(result.Document);
	}

	private static T ReadNode<T>(string node)
		where T : DefinitionNode
		=> Assert.IsType<T>(Assert.Single(Read(DefinitionJson.Document(node)).Body));
}
