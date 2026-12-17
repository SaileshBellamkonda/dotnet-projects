// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.Logic.TextOperators;

public sealed partial class RegexMatchingRuleTests
{
	#region Parsing and rule metadata

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RegexRule_ShouldGiveTheSameResult_WhenATwoArgumentRuleIsParsedFromTextAndFromNodes()
	{
		const string json = """{ "~=": [{ "var": "input" }, "^apple$"] }""";
		JsonNode? data = JsonNode.Parse("""{ "input": "apple" }""");

		JsonLogicRule fromText = JsonLogic.Parse(json);
		JsonLogicRule fromNodes = JsonLogic.Parse(JsonNode.Parse(json));

		Assert.Equal("true", fromText.Evaluate(data)!.ToJsonString());
		Assert.Equal("true", fromNodes.Evaluate(data)!.ToJsonString());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RegexRule_ShouldGiveTheSameResult_WhenAThreeArgumentRuleIsParsedFromTextAndFromNodes()
	{
		const string json = """{ "~=": [{ "var": "input" }, "^apple$", "None"] }""";
		JsonNode? data = JsonNode.Parse("""{ "input": "apple" }""");

		JsonLogicRule fromText = JsonLogic.Parse(json);
		JsonLogicRule fromNodes = JsonLogic.Parse(JsonNode.Parse(json));

		Assert.Equal("true", fromText.Evaluate(data)!.ToJsonString());
		Assert.Equal("true", fromNodes.Evaluate(data)!.ToJsonString());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RegexRule_ShouldGiveTheSameResult_WhenTheObjectFormIsParsedFromTextAndFromNodes()
	{
		const string json = """{ "~=": { "input": { "var": "input" }, "pattern": "^apple$" } }""";
		JsonNode? data = JsonNode.Parse("""{ "input": "apple" }""");

		JsonLogicRule fromText = JsonLogic.Parse(json);
		JsonLogicRule fromNodes = JsonLogic.Parse(JsonNode.Parse(json));

		Assert.Equal("true", fromText.Evaluate(data)!.ToJsonString());
		Assert.Equal("true", fromNodes.Evaluate(data)!.ToJsonString());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RegexRule_ShouldGiveTheSameResult_WhenTheObjectFormWithOptionsIsParsedFromTextAndFromNodes()
	{
		const string json = """{ "~=": { "input": { "var": "input" }, "pattern": "^apple$", "options": "None" } }""";
		JsonNode? data = JsonNode.Parse("""{ "input": "apple" }""");

		JsonLogicRule fromText = JsonLogic.Parse(json);
		JsonLogicRule fromNodes = JsonLogic.Parse(JsonNode.Parse(json));

		Assert.Equal("true", fromText.Evaluate(data)!.ToJsonString());
		Assert.Equal("true", fromNodes.Evaluate(data)!.ToJsonString());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RegexRule_ShouldReportTildeEqualsAsItsOperator()
	{
		JsonLogicRule rule = JsonLogic.Parse(JsonNode.Parse("""{ "~=": [{ "var": "input" }, "^apple$"] }"""));

		Assert.Contains("~=", rule.Operators);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RegexRule_ShouldReportVarBesideItsOwnOperator()
	{
		JsonLogicRule rule = JsonLogic.Parse(JsonNode.Parse("""{ "~=": [{ "var": "input" }, "^apple$"] }"""));

		Assert.Equal(["var", "~="], rule.Operators.Order(StringComparer.Ordinal));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RegexRule_ShouldReadOneVariable_WithTwoArguments()
	{
		JsonLogicRule rule = JsonLogic.Parse(JsonNode.Parse("""{ "~=": [{ "var": "input" }, "^apple$"] }"""));

		Assert.Single(rule.Variables);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RegexRule_ShouldReadOneVariable_WithThreeArguments()
	{
		JsonLogicRule rule = JsonLogic.Parse(JsonNode.Parse("""{ "~=": [{ "var": "input" }, "^apple$", "None"] }"""));

		Assert.Single(rule.Variables);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RegexRule_ShouldReportTheInputVariable()
	{
		JsonLogicRule rule = JsonLogic.Parse(JsonNode.Parse("""{ "~=": [{ "var": "input" }, "^apple$"] }"""));

		Assert.Equal(new JsonLogicVariable("input", false), rule.Variables[0]);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RegexRule_ShouldMatchWithTheLiteralPattern()
	{
		JsonLogicRule rule = JsonLogic.Parse(JsonNode.Parse("""{ "~=": [{ "var": "input" }, "^apple$"] }"""));

		Assert.False(rule.IsMatch(JsonNode.Parse("""{ "input": "banana" }""")));
		Assert.True(rule.IsMatch(JsonNode.Parse("""{ "input": "apple" }""")));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RegexRule_ShouldApplyTheLiteralOptions()
	{
		JsonLogicRule rule = JsonLogic.Parse(JsonNode.Parse("""{ "~=": [{ "var": "input" }, "^apple$", "None"] }"""));

		Assert.False(rule.IsMatch(JsonNode.Parse("""{ "input": "APPLE" }""")));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RegexRule_ShouldParseFromText()
	{
		JsonLogicRule rule = JsonLogic.Parse("""{ "~=": [{ "var": "input" }, "^apple$"] }""");

		Assert.Contains("~=", rule.Operators);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RegexRule_ShouldReportTildeEquals_ForARuleParsedFromTextWithTheAlias()
	{
		JsonLogicRule rule = JsonLogic.Parse("""{ "regex": [{ "var": "input" }, "^apple$"] }""");

		Assert.Contains("~=", rule.Operators);
		Assert.DoesNotContain("regex", rule.Operators);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RegexRule_ShouldGiveTheSameResultOnEveryEvaluation()
	{
		JsonLogicRule rule = JsonLogic.Parse(JsonNode.Parse("""{ "~=": [{ "var": "input" }, "^apple$"] }"""));

		JsonNode? data = JsonNode.Parse("""{ "input": "apple" }""");

		Assert.True(rule.IsMatch(data));
		Assert.True(rule.IsMatch(data));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RegexRule_ShouldKeepTheOptionsOfEachRuleApart()
	{
		JsonNode? data = JsonNode.Parse("""{ "input": "APPLE" }""");

		JsonNode? first = JsonLogic.Apply(JsonNode.Parse("""{ "~=": { "input": { "var": "input" }, "pattern": "^apple$" } }"""), data);
		JsonNode? second = JsonLogic.Apply(JsonNode.Parse("""{ "~=": [{ "var": "input" }, "^apple$"] }"""), data);

		Assert.True(first!.GetValue<bool>());
		Assert.True(second!.GetValue<bool>());
		Assert.False(JsonLogic.Apply(JsonNode.Parse("""{ "~=": [{ "var": "input" }, "^apple$", "None"] }"""), data)!.GetValue<bool>());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RegexRule_ShouldGiveTheSameResult_ForTheArrayAndTheObjectFormWithOptions()
	{
		JsonNode? data = JsonNode.Parse("""{ "input": "APPLE" }""");

		JsonNode? first = JsonLogic.Apply(JsonNode.Parse("""{ "~=": [{ "var": "input" }, "^apple$", "None"] }"""), data);
		JsonNode? second = JsonLogic.Apply(JsonNode.Parse("""{ "~=": { "input": { "var": "input" }, "pattern": "^apple$", "options": "None" } }"""), data);

		Assert.False(first!.GetValue<bool>());
		Assert.False(second!.GetValue<bool>());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RegexRule_ShouldGiveTheSameResult_ForTheArrayAndTheObjectFormWithoutOptions()
	{
		JsonNode? data = JsonNode.Parse("""{ "input": "APPLE" }""");

		JsonNode? first = JsonLogic.Apply(JsonNode.Parse("""{ "~=": [{ "var": "input" }, "^apple$"] }"""), data);
		JsonNode? second = JsonLogic.Apply(JsonNode.Parse("""{ "~=": { "input": { "var": "input" }, "pattern": "^apple$" } }"""), data);

		Assert.True(first!.GetValue<bool>());
		Assert.True(second!.GetValue<bool>());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RegexRule_ShouldReadTheInputVariableOfTheObjectForm()
	{
		JsonLogicRule rule = JsonLogic.Parse(JsonNode.Parse("""{ "~=": { "input": { "var": "input" }, "pattern": "^apple$" } }"""));

		Assert.Equal([new JsonLogicVariable("input", false)], rule.Variables);
	}

	#endregion
}
