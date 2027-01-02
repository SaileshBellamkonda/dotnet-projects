// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.Workflow.Definitions;

/// <summary>
/// The limits of a document: 256 KiB of UTF-8, 500 nodes and a nesting depth of 16. A document over a limit gets that one
/// problem, which shows that reading stopped before the rest of it: what follows the excess is wrong too.
/// </summary>
public sealed class DefinitionParserLimitTests
{
	private const int MAX_BYTES = 256 * 1024;

	private const int MAX_NODES = 500;

	private const int MAX_DEPTH = 16;

	private const string BROKEN_NODE = """{ "id": "broken", "kind": "nothing" }""";

	[Fact]
	public void Parse_ShouldAcceptADocumentOfTheLargestSize()
		=> Assert.Empty(DefinitionParser.Parse(Padded(MAX_BYTES)).Problems);

	// The text is not JSON, so reporting only the size shows that it was not parsed.
	[Fact]
	public void Parse_ShouldRefuseALargerDocumentBeforeParsingIt()
		=> AssertOnly(DefinitionProblemCodes.DOCUMENT_TOO_LARGE, new string('{', MAX_BYTES + 1));

	[Fact]
	public void Parse_ShouldCountTheSizeInBytes()
	{
		string description = new('é', (MAX_BYTES / 2) + 1);

		AssertOnly(DefinitionProblemCodes.DOCUMENT_TOO_LARGE, $$"""{ "format": 1, "name": "a", "description": "{{description}}", "body": [] }""");
	}

	[Fact]
	public void Parse_ShouldAcceptTheLargestNumberOfNodes()
		=> Assert.Empty(DefinitionParser.Parse(DefinitionJson.Document(DefinitionJson.Sets(MAX_NODES))).Problems);

	[Fact]
	public void Parse_ShouldStopAtOneNodeTooMany()
		=> AssertOnly(DefinitionProblemCodes.TOO_MANY_NODES, DefinitionJson.Document(DefinitionJson.Sets(MAX_NODES + 1) + "," + BROKEN_NODE));

	[Fact]
	public void Parse_ShouldCountNestedAndCatchNodes()
	{
		// One step, its catch nodes and the sets beside it make 501 nodes.
		string nodes = DefinitionJson.Catch("1", DefinitionJson.Sets(MAX_NODES));

		AssertOnly(DefinitionProblemCodes.TOO_MANY_NODES, DefinitionJson.Document(nodes));
	}

	[Fact]
	public void Parse_ShouldAcceptTheDeepestSequences()
		=> Assert.Empty(DefinitionParser.Parse(DefinitionJson.Document(DefinitionJson.Nested(MAX_DEPTH, DefinitionJson.Sequence))).Problems);

	// A switch takes the most levels of JSON for one level of nodes, so this is the deepest JSON that nodes alone make.
	[Fact]
	public void Parse_ShouldAcceptTheDeepestSwitches()
		=> Assert.Empty(DefinitionParser.Parse(DefinitionJson.Document(DefinitionJson.Nested(MAX_DEPTH, DefinitionJson.Switch))).Problems);

	[Fact]
	public void Parse_ShouldStopAtNodesNestedTooDeep()
		=> AssertOnly(
			DefinitionProblemCodes.DOCUMENT_TOO_DEEP,
			DefinitionJson.Document(DefinitionJson.Nested(MAX_DEPTH + 1, DefinitionJson.Sequence) + "," + BROKEN_NODE));

	[Fact]
	public void Parse_ShouldCountCatchNodesInTheDepth()
		=> AssertOnly(
			DefinitionProblemCodes.DOCUMENT_TOO_DEEP,
			DefinitionJson.Document(DefinitionJson.Nested(MAX_DEPTH + 1, DefinitionJson.Catch)));

	// A literal can nest without any node, so its depth is bounded too.
	[Fact]
	public void Parse_ShouldRefuseALiteralNestedTooDeep()
	{
		StringBuilder literal = new StringBuilder().Append('[', 10_000).Append(']', 10_000);

		AssertOnly(
			DefinitionProblemCodes.DOCUMENT_TOO_DEEP,
			DefinitionJson.Document($$"""{ "id": "a", "kind": "step", "name": "Demo/Run", "args": { "x": {{literal}} } }"""));
	}

	private static string Padded(int bytes)
	{
		const string START = """{ "format": 1, "name": "a", "body": [] }""";

		return START + new string(' ', bytes - START.Length);
	}

	private static void AssertOnly(string code, string source)
	{
		DefinitionParseResult result = DefinitionParser.Parse(source);

		Assert.Null(result.Document);
		Assert.Equal(code, Assert.Single(result.Problems).Code);
	}
}
