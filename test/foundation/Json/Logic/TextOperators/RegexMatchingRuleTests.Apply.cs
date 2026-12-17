// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.Logic.TextOperators;

public sealed partial class RegexMatchingRuleTests
{
	#region Exception handling — parsed rule path

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RegexRule_ShouldThrowJsonLogicException_WhenInputEvaluatesToNull_UsingParsedRule()
	{
		// Accessing a null JSON property returns a null reference; the rule must throw instead of crashing
		JsonLogicRule rule = JsonLogic.Parse(JsonNode.Parse(
					"""
					{ "~=": [{ "var": "input" }, "^a.*e$"] }
					"""));
		JsonNode? data = JsonNode.Parse(
					"""
					{ "input": null }
					""");

		Assert.NotNull(rule);

		Assert.Throws<JsonLogicException>(() => rule.Evaluate(data));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RegexRule_ShouldThrowJsonLogicException_WhenPatternEvaluatesToNull_UsingParsedRule()
	{
		// When the pattern rule evaluates to null, the rule must throw instead of crashing
		JsonLogicRule rule = JsonLogic.Parse(JsonNode.Parse(
					"""
					{ "~=": ["apple", { "var": "pattern" }] }
					"""));
		JsonNode? data = JsonNode.Parse(
					"""
					{ "pattern": null }
					""");

		Assert.NotNull(rule);

		Assert.Throws<JsonLogicException>(() => rule.Evaluate(data));
	}

	#endregion

	#region Exception handling — parse path

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RegexRule_ShouldThrowJsonLogicException_WhenParsedWithOneArgument()
	{
		// The converter requires exactly 2 or 3 elements; 1 must be rejected at deserialisation time
		Assert.Throws<JsonLogicException>(() =>
			JsonLogic.Parse(JsonNode.Parse("""{ "~=": ["input_only"] }""")));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RegexRule_ShouldThrowJsonLogicException_WhenParsedWithFourArguments()
	{
		// Four arguments exceed the maximum of 3 and must be rejected at deserialisation time
		Assert.Throws<JsonLogicException>(() =>
			JsonLogic.Parse(JsonNode.Parse("""{ "~=": ["input", "pattern", "None", "extra"] }""")));
	}

	#endregion

	#region Via JsonLogic.Apply — static entry point

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RegexRule_ShouldReturnTrue_WhenInputMatchesPatternWithDefaultIgnoreCase_UsingJsonLogicApply()
	{
		// 2-arg form defaults to IgnoreCase when evaluated through the engine
		JsonNode? rule = JsonNode.Parse(
					"""
					{ "~=": [{ "var": "input" }, "^apple$"] }
					""");
		JsonNode? data = JsonNode.Parse(
					"""
					{ "input": "APPLE" }
					""");

		JsonNode? result = JsonLogic.Apply(rule, data);

		// result: true — default IgnoreCase matches "APPLE" against "^apple$"
		Assert.NotNull(result);
		Assert.IsType<JsonValue>(result, false);
		Assert.True(result.GetValue<bool>());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RegexRule_ShouldReturnFalse_WhenCaseSensitivePatternDoesNotMatchDifferentCaseInput_UsingJsonLogicApply()
	{
		JsonNode? rule = JsonNode.Parse(
					"""
					{ "~=": [{ "var": "input" }, "^apple$", "None"] }
					""");
		JsonNode? data = JsonNode.Parse(
					"""
					{ "input": "APPLE" }
					""");

		JsonNode? result = JsonLogic.Apply(rule, data);

		// result: false — case-sensitive match fails for different case
		Assert.NotNull(result);
		Assert.IsType<JsonValue>(result, false);
		Assert.False(result.GetValue<bool>());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RegexRule_ShouldReturnTrue_WhenInputMatchesPatternWithMultipleOptions_UsingJsonLogicApply()
	{
		JsonNode? rule = JsonNode.Parse(
					"""
					{ "~=": [{ "var": "input" }, "^a.*e$", "IgnoreCase, Multiline"] }
					""");
		JsonNode? data = JsonNode.Parse(
					"""
					{ "input": "line1\nApple\nline3" }
					""");

		JsonNode? result = JsonLogic.Apply(rule, data);

		// result: true — "Apple" matches per-line with IgnoreCase + Multiline
		Assert.NotNull(result);
		Assert.IsType<JsonValue>(result, false);
		Assert.True(result.GetValue<bool>());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RegexRule_ShouldReturnTrue_WhenLiteralValuesMatchWithSinglelineOption_UsingJsonLogicApply()
	{
		JsonNode? rule = JsonNode.Parse(
					"""
					{ "~=": ["line1\nline2", "line1.line2", "Singleline"] }
					""");

		JsonNode? result = JsonLogic.Apply(rule, (JsonNode?)null);

		// result: true — Singleline makes . match \n in the engine path
		Assert.NotNull(result);
		Assert.IsType<JsonValue>(result, false);
		Assert.True(result.GetValue<bool>());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RegexRule_ShouldThrowJsonLogicException_WhenAppliedWithOneArgument_UsingJsonLogicApply()
	{
		// The static entry point validates argument count and throws for fewer than 2 arguments
		JsonNode? rule = JsonNode.Parse("""{ "~=": ["input_only"] }""");

		Assert.Throws<JsonLogicException>(() => JsonLogic.Apply(rule, (JsonNode?)null));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RegexRule_ShouldThrowJsonLogicException_WhenAppliedWithFourArguments_UsingJsonLogicApply()
	{
		// The static entry point validates argument count and throws for more than 3 arguments
		JsonNode? rule = JsonNode.Parse("""{ "~=": ["input", "pattern", "None", "extra"] }""");

		Assert.Throws<JsonLogicException>(() => JsonLogic.Apply(rule, (JsonNode?)null));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RegexRule_ShouldThrowJsonLogicException_WhenInputEvaluatesToNull_UsingJsonLogicApply()
	{
		JsonNode? rule = JsonNode.Parse("""{ "~=": [{ "var": "input" }, "^a.*e$"] }""");
		JsonNode? data = JsonNode.Parse("""{ "input": null }""");

		Assert.Throws<JsonLogicException>(() => JsonLogic.Apply(rule, data));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RegexRule_ShouldThrowJsonLogicException_WhenPatternEvaluatesToNull_UsingJsonLogicApply()
	{
		JsonNode? rule = JsonNode.Parse("""{ "~=": ["apple", { "var": "pattern" }] }""");
		JsonNode? data = JsonNode.Parse("""{ "pattern": null }""");

		Assert.Throws<JsonLogicException>(() => JsonLogic.Apply(rule, data));
	}

	#endregion

	#region Combination with other rules
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RegexRule_ShouldWorkWithNotRule()
	{
		JsonLogicRule rule = JsonLogic.Parse(JsonNode.Parse(
					"""
					{ "!": { "~=": [{ "var": "input" }, "^a.*e$"] } }
					"""));
		JsonNode? data = JsonNode.Parse(
					"""
					{ "input": "banana" }
					""");

		Assert.NotNull(rule);

		JsonNode? result = rule.Evaluate(data);

		// result: true — "banana" does not match "^a.*e$", so Not inverts to true
		Assert.IsType<JsonValue>(result, false);
		Assert.True(result.GetValue<bool>());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RegexRule_ShouldWorkWithAndRule()
	{
		JsonLogicRule rule = JsonLogic.Parse(JsonNode.Parse(
					"""
					{ "and": [
						{ "~=": [{ "var": "input" }, "^a.*e$"] },
						{ "~=": [{ "var": "input" }, ".*n.*"] }
					] }
					"""));
		JsonNode? data = JsonNode.Parse(
					"""
					{ "input": "banana" }
					""");

		Assert.NotNull(rule);

		JsonNode? result = rule.Evaluate(data);

		// result: false — "banana" does not match both "^a.*e$", so And returns false
		Assert.IsType<JsonValue>(result, false);
		Assert.False(result.GetValue<bool>());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RegexRule_ShouldWorkWithOrRule()
	{
		JsonLogicRule rule = JsonLogic.Parse(JsonNode.Parse(
					"""
					{ "or": [
						{ "~=": [{ "var": "input" }, "^a.*e$"] },
						{ "~=": [{ "var": "input" }, "^b.*a$"] }
					] }
					"""));
		JsonNode? data = JsonNode.Parse(
					"""
					{ "input": "banana" }
					""");

		Assert.NotNull(rule);

		JsonNode? result = rule.Evaluate(data);

		// result: true — "banana" matches "^b.*a$", so Or returns true
		Assert.IsType<JsonValue>(result, false);
		Assert.True(result.GetValue<bool>());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RegexRule_ShouldWorkWithNestedData()
	{
		JsonLogicRule rule = JsonLogic.Parse(JsonNode.Parse(
					"""
					{ "~=": [{ "var": "user.name" }, "^A.*e$"] }
					"""));
		JsonNode? data = JsonNode.Parse(
					"""
					{ "user": { "name": "Alice" } }
					""");

		Assert.NotNull(rule);

		JsonNode? result = rule.Evaluate(data);

		// result: true — nested user.name matches "^A.*e$"
		Assert.IsType<JsonValue>(result, false);
		Assert.True(result.GetValue<bool>());
	}
	#endregion
}
