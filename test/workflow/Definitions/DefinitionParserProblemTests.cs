// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Definitions;

/// <summary>Documents whose form is wrong.</summary>
public sealed class DefinitionParserProblemTests
{
	[Theory]
	[InlineData("")]
	[InlineData("{")]
	[InlineData("not json")]
	[InlineData("""{ "format": 1, "name": "a", "body": [] } extra""")]
	public void Parse_ShouldReportTextThatIsNotJson(string source)
		=> Assert.Equal(DefinitionProblemCodes.SYNTAX, Assert.Single(Problems(source)).Code);

	[Theory]
	[InlineData("""{ "format": 1, "name": "a", "body": [], "extra": 1 }""", "/extra", null)]
	[InlineData("""{ "format": 1, "name": "a", "body": [ { "id": "n", "kind": "delay", "duration": "PT1S", "limit": "x" } ] }""", "/body/0/limit", "n")]
	[InlineData("""{ "format": 1, "name": "a", "body": [ { "id": "n", "kind": "step", "name": "s", "priority": 1 } ] }""", "/body/0/priority", "n")]
	[InlineData("""{ "format": 1, "name": "a", "body": [ { "id": "n", "kind": "step", "name": "s", "retry": { "maxAttempts": 2, "firstRetryInterval": "PT1S", "jitter": 1 } } ] }""", "/body/0/retry/jitter", "n")]
	[InlineData("""{ "format": 1, "name": "a", "body": [ { "id": "n", "kind": "switch", "cases": [ { "when": "x", "body": [], "then": 1 } ] } ] }""", "/body/0/cases/0/then", "n")]
	public void Parse_ShouldReportAnUnknownMember(string source, string path, string? nodeId)
	{
		DefinitionProblem problem = Assert.Single(Problems(source));

		Assert.Equal(DefinitionProblemCodes.UNKNOWN_MEMBER, problem.Code);
		Assert.Equal(path, problem.Path);
		Assert.Equal(nodeId, problem.NodeId);
	}

	// A duplicate would let a check read one value and a later reader another.
	[Theory]
	[InlineData("""{ "format": 1, "name": "a", "name": "b", "body": [] }""")]
	[InlineData("""{ "format": 1, "name": "a", "body": [ { "id": "n", "id": "m", "kind": "delay", "duration": "PT1S" } ] }""")]
	[InlineData("""{ "format": 1, "name": "a", "body": [ { "id": "n", "kind": "step", "name": "s", "args": { "x": { "connection": "a", "connection": "b" } } } ] }""")]
	public void Parse_ShouldReportADuplicateProperty(string source)
		=> Assert.Equal(DefinitionProblemCodes.DUPLICATE_PROPERTY, Assert.Single(Problems(source)).Code);

	[Theory]
	[InlineData("script")]
	[InlineData("Step")]
	public void Parse_ShouldReportAnUnknownKind(string kind)
	{
		DefinitionProblem problem = Assert.Single(Problems(DefinitionJson.Document($$"""{ "id": "n", "kind": "{{kind}}" }""")));

		Assert.Equal(DefinitionProblemCodes.UNKNOWN_KIND, problem.Code);
		Assert.Equal("n", problem.NodeId);
	}

	[Theory]
	[InlineData("""{ "name": "a", "body": [] }""")]
	[InlineData("""{ "format": 1, "body": [] }""")]
	[InlineData("""{ "format": 1, "name": "a" }""")]
	[InlineData("""{ "format": 1, "name": "a", "body": [ { "kind": "delay", "duration": "PT1S" } ] }""")]
	[InlineData("""{ "format": 1, "name": "a", "body": [ { "id": "n" } ] }""")]
	[InlineData("""{ "format": 1, "name": "a", "body": [ { "id": "n", "kind": "step" } ] }""")]
	[InlineData("""{ "format": 1, "name": "a", "body": [ { "id": "n", "kind": "forEach", "maxItems": 1, "body": [] } ] }""")]
	[InlineData("""{ "format": 1, "name": "a", "body": [ { "id": "n", "kind": "switch", "cases": [ { "body": [] } ] } ] }""")]
	public void Parse_ShouldReportAMissingMember(string source)
		=> Assert.Equal(DefinitionProblemCodes.MISSING_MEMBER, Assert.Single(Problems(source)).Code);

	// A name or a version is a literal, so an expression object there is a value of the wrong type.
	[Theory]
	[InlineData("""[]""")]
	[InlineData("""{ "format": 1, "name": "a", "body": {} }""")]
	[InlineData("""{ "format": 1, "name": "a", "body": [ 1 ] }""")]
	[InlineData("""{ "format": 1, "name": "a", "body": [ { "id": 5, "kind": "delay", "duration": "PT1S" } ] }""")]
	[InlineData("""{ "format": 1, "name": "a", "body": [ { "id": "n", "kind": "delay", "duration": "soon" } ] }""")]
	[InlineData("""{ "format": 1, "name": "a", "body": [ { "id": "n", "kind": "step", "name": { "expr": "input.step" } } ] }""")]
	[InlineData("""{ "format": 1, "name": "a", "body": [ { "id": "n", "kind": "step", "name": "s", "version": { "expr": "input.v" } } ] }""")]
	[InlineData("""{ "format": 1, "name": "a", "body": [ { "id": "n", "kind": "step", "name": "s", "args": { "x": { "expr": 5 } } } ] }""")]
	public void Parse_ShouldReportAValueOfTheWrongForm(string source)
		=> Assert.Equal(DefinitionProblemCodes.INVALID_VALUE, Assert.Single(Problems(source)).Code);

	[Fact]
	public void Parse_ShouldReportAnotherFormatVersion()
		=> Assert.Equal(
			DefinitionProblemCodes.UNSUPPORTED_FORMAT,
			Assert.Single(Problems("""{ "format": 2, "name": "a", "body": [] }""")).Code);

	[Fact]
	public void Parse_ShouldReportEveryProblem()
	{
		IReadOnlyList<DefinitionProblem> problems = Problems(DefinitionJson.Document("""
			{ "id": "first", "kind": "delay", "duration": "PT1S", "extra": 1 },
			{ "id": "second", "kind": "nothing" },
			{ "id": "third", "kind": "event" }
			"""));

		Assert.Equal(
			[
				(DefinitionProblemCodes.UNKNOWN_MEMBER, "first"),
				(DefinitionProblemCodes.UNKNOWN_KIND, "second"),
				(DefinitionProblemCodes.MISSING_MEMBER, "third"),
			],
			problems.Select(static problem => (problem.Code, problem.NodeId)));
	}

	private static IReadOnlyList<DefinitionProblem> Problems(string source)
	{
		DefinitionParseResult result = DefinitionParser.Parse(source);

		Assert.Null(result.Document);
		return result.Problems;
	}
}
