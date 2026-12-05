// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.Logic.TextOperators;

public sealed class ToUpperCaseRuleTests
{
	#region Parsed rule behavior

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ToUpperCaseRule_ShouldReturnUpperCaseValue_WhenInputIsLowerCase_UsingParsedRule()
	{
		JsonLogicRule rule = JsonLogic.Parse(JsonNode.Parse(
					"""
					{ "toUpperCase": [{ "var": "input" }] }
					"""));
		JsonNode? data = JsonNode.Parse(
					"""
					{ "input": "apple" }
					""");

		Assert.NotNull(rule);
		Assert.Contains("toUpperCase", rule.Operators);

		JsonNode? result = rule.Evaluate(data);

		Assert.IsType<JsonValue>(result, false);
		Assert.Equal("APPLE", result.GetValue<string>());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ToUpperCaseRule_ShouldReturnSameValue_WhenInputIsAlreadyUpperCase_UsingParsedRule()
	{
		JsonLogicRule rule = JsonLogic.Parse(JsonNode.Parse(
					"""
					{ "toUpperCase": [{ "var": "input" }] }
					"""));
		JsonNode? data = JsonNode.Parse(
					"""
					{ "input": "APPLE" }
					""");

		Assert.NotNull(rule);
		Assert.Contains("toUpperCase", rule.Operators);

		JsonNode? result = rule.Evaluate(data);

		Assert.IsType<JsonValue>(result, false);
		Assert.Equal("APPLE", result.GetValue<string>());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ToUpperCaseRule_ShouldUpperCaseAlphabeticCharactersAndPreserveOthers_UsingParsedRule()
	{
		JsonLogicRule rule = JsonLogic.Parse(JsonNode.Parse(
					"""
					{ "toUpperCase": [{ "var": "input" }] }
					"""));
		JsonNode? data = JsonNode.Parse(
					"""
					{ "input": "order-123 aZ!" }
					""");

		Assert.NotNull(rule);
		Assert.Contains("toUpperCase", rule.Operators);

		JsonNode? result = rule.Evaluate(data);

		Assert.IsType<JsonValue>(result, false);
		Assert.Equal("ORDER-123 AZ!", result.GetValue<string>());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ToUpperCaseRule_ShouldReturnUpperCaseValue_WhenInputIsLiteralString_UsingParsedRule()
	{
		JsonLogicRule rule = JsonLogic.Parse(JsonNode.Parse(
					"""
					{ "toUpperCase": ["hello world"] }
					"""));

		Assert.NotNull(rule);
		Assert.Contains("toUpperCase", rule.Operators);

		JsonNode? result = rule.Evaluate();

		Assert.IsType<JsonValue>(result, false);
		Assert.Equal("HELLO WORLD", result.GetValue<string>());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ToUpperCaseRule_ShouldStringifyAndUpperCaseNumericInput_UsingParsedRule()
	{
		JsonLogicRule rule = JsonLogic.Parse(JsonNode.Parse(
					"""
					{ "toUpperCase": [{ "var": "num" }] }
					"""));
		JsonNode? data = JsonNode.Parse(
					"""
					{ "num": 42 }
					""");

		Assert.NotNull(rule);
		Assert.Contains("toUpperCase", rule.Operators);

		JsonNode? result = rule.Evaluate(data);

		Assert.IsType<JsonValue>(result, false);
		Assert.Equal("42", result.GetValue<string>());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ToUpperCaseRule_ShouldReturnUpperCaseValue_WhenInputComesFromNestedVarPath_UsingParsedRule()
	{
		JsonLogicRule rule = JsonLogic.Parse(JsonNode.Parse(
					"""
					{ "toUpperCase": [{ "var": "user.name" }] }
					"""));
		JsonNode? data = JsonNode.Parse(
					"""
					{ "user": { "name": "alice smith" } }
					""");

		Assert.NotNull(rule);
		Assert.Contains("toUpperCase", rule.Operators);

		JsonNode? result = rule.Evaluate(data);

		Assert.IsType<JsonValue>(result, false);
		Assert.Equal("ALICE SMITH", result.GetValue<string>());
	}

	#endregion

	#region Exception handling - parsed rule path

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ToUpperCaseRule_ShouldThrowJsonLogicException_WhenInputEvaluatesToNull_UsingParsedRule()
	{
		JsonLogicRule rule = JsonLogic.Parse(JsonNode.Parse(
					"""
					{ "toUpperCase": [{ "var": "input" }] }
					"""));
		JsonNode? data = JsonNode.Parse(
					"""
					{ "input": null }
					""");

		Assert.NotNull(rule);

		Assert.Throws<JsonLogicException>(() => rule.Evaluate(data));
	}

	#endregion

	#region Exception handling - parse path

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ToUpperCaseRule_ShouldThrowJsonLogicException_WhenParsedWithNoArguments()
	{
		Assert.Throws<JsonLogicException>(() =>
			JsonLogic.Parse(JsonNode.Parse("""{ "toUpperCase": [] }""")));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ToUpperCaseRule_ShouldThrowJsonLogicException_WhenParsedWithTwoArguments()
	{
		Assert.Throws<JsonLogicException>(() =>
			JsonLogic.Parse(JsonNode.Parse("""{ "toUpperCase": ["apple", "extra"] }""")));
	}

	#endregion

	#region Via JsonLogic.Apply - static entry point

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ToUpperCaseRule_ShouldReturnUpperCaseValue_WhenInputIsLowerCase_UsingJsonLogicApply()
	{
		JsonNode? rule = JsonNode.Parse(
					"""
					{ "toUpperCase": [{ "var": "input" }] }
					""");
		JsonNode? data = JsonNode.Parse(
					"""
					{ "input": "banana" }
					""");

		JsonNode? result = JsonLogic.Apply(rule, data);

		Assert.NotNull(result);
		Assert.IsType<JsonValue>(result, false);
		Assert.Equal("BANANA", result.GetValue<string>());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ToUpperCaseRule_ShouldThrowJsonLogicException_WhenAppliedWithNoArguments_UsingJsonLogicApply()
	{
		JsonNode? rule = JsonNode.Parse("""{ "toUpperCase": [] }""");

		Assert.Throws<JsonLogicException>(() => JsonLogic.Apply(rule, (JsonNode?)null));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ToUpperCaseRule_ShouldThrowJsonLogicException_WhenAppliedWithTwoArguments_UsingJsonLogicApply()
	{
		JsonNode? rule = JsonNode.Parse("""{ "toUpperCase": ["apple", "extra"] }""");

		Assert.Throws<JsonLogicException>(() => JsonLogic.Apply(rule, (JsonNode?)null));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ToUpperCaseRule_ShouldThrowJsonLogicException_WhenInputEvaluatesToNull_UsingJsonLogicApply()
	{
		JsonNode? rule = JsonNode.Parse("""{ "toUpperCase": [{ "var": "input" }] }""");
		JsonNode? data = JsonNode.Parse("""{ "input": null }""");

		Assert.Throws<JsonLogicException>(() => JsonLogic.Apply(rule, data));
	}

	#endregion

	#region Combination with other rules

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ToUpperCaseRule_ShouldWorkWithEqualityRule()
	{
		JsonLogicRule rule = JsonLogic.Parse(JsonNode.Parse(
					"""
					{ "==": [{ "toUpperCase": [{ "var": "input" }] }, "APPLE"] }
					"""));
		JsonNode? data = JsonNode.Parse(
					"""
					{ "input": "apple" }
					""");

		Assert.NotNull(rule);

		JsonNode? result = rule.Evaluate(data);

		Assert.IsType<JsonValue>(result, false);
		Assert.True(result.GetValue<bool>());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ToUpperCaseRule_ShouldWorkWithAndRule()
	{
		JsonLogicRule rule = JsonLogic.Parse(JsonNode.Parse(
					"""
					{ "and": [
						{ "==": [{ "toUpperCase": [{ "var": "first" }] }, "APPLE"] },
						{ "==": [{ "toUpperCase": [{ "var": "second" }] }, "BANANA"] }
					] }
					"""));
		JsonNode? data = JsonNode.Parse(
					"""
					{ "first": "apple", "second": "banana" }
					""");

		Assert.NotNull(rule);

		JsonNode? result = rule.Evaluate(data);

		Assert.IsType<JsonValue>(result, false);
		Assert.True(result.GetValue<bool>());
	}

	#endregion

	#region Object-form JSON input — parse path

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ToUpperCaseRule_ShouldReturnUpperCaseValue_WhenParsedFromObjectFormWithVarInput_UsingParsedRule()
	{
		// Object-form: the operator value is a single rule object, not a 1-element array
		JsonLogicRule rule = JsonLogic.Parse(JsonNode.Parse(
					"""
					{ "toUpperCase": { "var": "input" } }
					"""));
		JsonNode? data = JsonNode.Parse(
					"""
					{ "input": "apple" }
					""");

		Assert.NotNull(rule);
		Assert.Contains("toUpperCase", rule.Operators);

		JsonNode? result = rule.Evaluate(data);

		Assert.IsType<JsonValue>(result, false);
		Assert.Equal("APPLE", result.GetValue<string>());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ToUpperCaseRule_ShouldThrowJsonLogicException_WhenObjectFormInputEvaluatesToNull_UsingParsedRule()
	{
		JsonLogicRule rule = JsonLogic.Parse(JsonNode.Parse(
					"""
					{ "toUpperCase": { "var": "input" } }
					"""));
		JsonNode? data = JsonNode.Parse(
					"""
					{ "input": null }
					""");

		Assert.NotNull(rule);

		Assert.Throws<JsonLogicException>(() => rule.Evaluate(data));
	}

	#endregion

	#region Object-form via JsonLogic.Apply — static entry point

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ToUpperCaseRule_ShouldReturnUpperCaseValue_WhenObjectFormInputIsEvaluated_UsingJsonLogicApply()
	{
		// The static entry point takes the same object form.
		JsonNode? rule = JsonNode.Parse(
					"""
					{ "toUpperCase": { "var": "input" } }
					""");
		JsonNode? data = JsonNode.Parse(
					"""
					{ "input": "banana" }
					""");

		JsonNode? result = JsonLogic.Apply(rule, data);

		Assert.NotNull(result);
		Assert.IsType<JsonValue>(result, false);
		Assert.Equal("BANANA", result.GetValue<string>());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ToUpperCaseRule_ShouldThrowJsonLogicException_WhenObjectFormInputEvaluatesToNull_UsingJsonLogicApply()
	{
		JsonNode? rule = JsonNode.Parse("""{ "toUpperCase": { "var": "input" } }""");
		JsonNode? data = JsonNode.Parse("""{ "input": null }""");

		Assert.Throws<JsonLogicException>(() => JsonLogic.Apply(rule, data));
	}

	#endregion

	#region Parsing and rule metadata

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ToUpperCaseRule_ShouldGiveTheSameResult_WhenParsedFromTextAndFromNodes()
	{
		const string json = """{ "toUpperCase": [{ "var": "input" }] }""";
		JsonNode? data = JsonNode.Parse("""{ "input": "apple" }""");

		JsonLogicRule fromText = JsonLogic.Parse(json);
		JsonLogicRule fromNodes = JsonLogic.Parse(JsonNode.Parse(json));

		Assert.Equal("\"APPLE\"", fromText.Evaluate(data)!.ToJsonString());
		Assert.Equal("\"APPLE\"", fromNodes.Evaluate(data)!.ToJsonString());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ToUpperCaseRule_ShouldGiveTheSameResult_WhenTheObjectFormIsParsedFromTextAndFromNodes()
	{
		const string json = """{ "toUpperCase": { "var": "input" } }""";
		JsonNode? data = JsonNode.Parse("""{ "input": "apple" }""");

		JsonLogicRule fromText = JsonLogic.Parse(json);
		JsonLogicRule fromNodes = JsonLogic.Parse(JsonNode.Parse(json));

		Assert.Equal("\"APPLE\"", fromText.Evaluate(data)!.ToJsonString());
		Assert.Equal("\"APPLE\"", fromNodes.Evaluate(data)!.ToJsonString());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ToUpperCaseRule_ShouldReportToUpperCaseAsItsOperator()
	{
		JsonLogicRule rule = JsonLogic.Parse(JsonNode.Parse("""{ "toUpperCase": [{ "var": "input" }] }"""));

		Assert.Contains("toUpperCase", rule.Operators);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ToUpperCaseRule_ShouldReportVarBesideItsOwnOperator()
	{
		JsonLogicRule rule = JsonLogic.Parse(JsonNode.Parse("""{ "toUpperCase": [{ "var": "input" }] }"""));

		Assert.Equal(["toUpperCase", "var"], rule.Operators.Order(StringComparer.Ordinal));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ToUpperCaseRule_ShouldReadExactlyOneVariable()
	{
		JsonLogicRule rule = JsonLogic.Parse(JsonNode.Parse("""{ "toUpperCase": [{ "var": "input" }] }"""));

		Assert.Single(rule.Variables);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ToUpperCaseRule_ShouldReportTheInputVariable()
	{
		JsonLogicRule rule = JsonLogic.Parse(JsonNode.Parse("""{ "toUpperCase": [{ "var": "input" }] }"""));

		Assert.Equal(new JsonLogicVariable("input", false), rule.Variables[0]);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ToUpperCaseRule_ShouldParseFromText()
	{
		JsonLogicRule rule = JsonLogic.Parse("""{ "toUpperCase": [{ "var": "input" }] }""");

		Assert.Contains("toUpperCase", rule.Operators);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ToUpperCaseRule_ShouldEvaluateWithTheStaticEntryPoint()
	{
		JsonNode? result = JsonLogic.Apply(JsonNode.Parse("""{ "toUpperCase": [{ "var": "input" }] }"""), JsonNode.Parse("""{ "input": "apple" }"""));

		Assert.Equal("APPLE", result!.GetValue<string>());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ToUpperCaseRule_ShouldGiveTheSameResultOnEveryEvaluation()
	{
		JsonLogicRule rule = JsonLogic.Parse(JsonNode.Parse("""{ "toUpperCase": [{ "var": "input" }] }"""));

		JsonNode? data = JsonNode.Parse("""{ "input": "apple" }""");

		Assert.Equal("APPLE", rule.Evaluate(data)!.GetValue<string>());
		Assert.Equal("APPLE", rule.Evaluate(data)!.GetValue<string>());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ToUpperCaseRule_ShouldGiveTheSameResult_ForTheArrayAndTheObjectForm()
	{
		JsonNode? data = JsonNode.Parse("""{ "input": "apple" }""");

		JsonNode? fromArray = JsonLogic.Apply(JsonNode.Parse("""{ "toUpperCase": [{ "var": "input" }] }"""), data);
		JsonNode? fromObject = JsonLogic.Apply(JsonNode.Parse("""{ "toUpperCase": { "var": "input" } }"""), data);

		Assert.True(JsonNode.DeepEquals(fromArray, fromObject));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ToUpperCaseRule_ShouldTakeASingleStringWithoutAnArray()
	{
		JsonNode? result = JsonLogic.Apply(JsonNode.Parse("""{ "toUpperCase": "apple" }"""));

		Assert.Equal("APPLE", result!.GetValue<string>());
	}

	#endregion
}
