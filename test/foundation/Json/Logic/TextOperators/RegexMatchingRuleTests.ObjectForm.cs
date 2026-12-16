// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.Logic.TextOperators;

public sealed partial class RegexMatchingRuleTests
{
	#region Object-form JSON input — parse path

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RegexRule_ShouldReturnTrue_WhenParsedFromObjectFormWithInputAndPattern_UsingParsedRule()
	{
		// Object-form: the operator value is {"input": ..., "pattern": ...} — no array wrapper
		JsonLogicRule rule = JsonLogic.Parse(JsonNode.Parse(
					"""
					{ "~=": { "input": { "var": "input" }, "pattern": "^a.*e$" } }
					"""));
		JsonNode? data = JsonNode.Parse(
					"""
					{ "input": "apple" }
					""");

		Assert.NotNull(rule);
		Assert.Contains("~=", rule.Operators);

		JsonNode? result = rule.Evaluate(data);

		// result: true — "apple" matches "^a.*e$" with the default IgnoreCase
		Assert.IsType<JsonValue>(result, false);
		Assert.True(result.GetValue<bool>());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RegexRule_ShouldReturnTrue_WhenParsedFromObjectFormWithIgnoreCaseOptions_UsingParsedRule()
	{
		JsonLogicRule rule = JsonLogic.Parse(JsonNode.Parse(
					"""
					{ "~=": { "input": { "var": "input" }, "pattern": "^a.*e$", "options": "IgnoreCase" } }
					"""));
		JsonNode? data = JsonNode.Parse(
					"""
					{ "input": "APPLE" }
					""");

		Assert.NotNull(rule);
		Assert.Contains("~=", rule.Operators);

		JsonNode? result = rule.Evaluate(data);

		// result: true — "APPLE" matches "^a.*e$" with explicit IgnoreCase
		Assert.IsType<JsonValue>(result, false);
		Assert.True(result.GetValue<bool>());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RegexRule_ShouldReturnFalse_WhenParsedFromObjectFormWithCaseSensitiveOptions_UsingParsedRule()
	{
		JsonLogicRule rule = JsonLogic.Parse(JsonNode.Parse(
					"""
					{ "~=": { "input": { "var": "input" }, "pattern": "^a.*e$", "options": "None" } }
					"""));
		JsonNode? data = JsonNode.Parse(
					"""
					{ "input": "APPLE" }
					""");

		Assert.NotNull(rule);
		Assert.Contains("~=", rule.Operators);

		JsonNode? result = rule.Evaluate(data);

		// result: false — case-sensitive match does not match uppercase input
		Assert.IsType<JsonValue>(result, false);
		Assert.False(result.GetValue<bool>());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RegexRule_ShouldThrowJsonLogicException_WhenParsedObjectFormIsMissingInputProperty()
	{
		Assert.Throws<JsonLogicException>(() =>
			JsonLogic.Parse(JsonNode.Parse("""{ "~=": { "pattern": "^a.*e$" } }""")));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RegexRule_ShouldThrowJsonLogicException_WhenParsedObjectFormIsMissingPatternProperty()
	{
		Assert.Throws<JsonLogicException>(() =>
			JsonLogic.Parse(JsonNode.Parse("""{ "~=": { "input": { "var": "value" } } }""")));
	}

	#endregion

	#region Object-form via JsonLogic.Apply — static entry point

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RegexRule_ShouldReturnTrue_WhenObjectFormInputMatchesPattern_UsingJsonLogicApply()
	{
		// The static entry point takes the same object form.
		JsonNode? rule = JsonNode.Parse(
					"""
					{ "~=": { "input": { "var": "input" }, "pattern": "^a.*e$" } }
					""");
		JsonNode? data = JsonNode.Parse(
					"""
					{ "input": "apple" }
					""");

		JsonNode? result = JsonLogic.Apply(rule, data);

		// result: true — "apple" matches "^a.*e$" (default IgnoreCase)
		Assert.NotNull(result);
		Assert.IsType<JsonValue>(result, false);
		Assert.True(result.GetValue<bool>());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RegexRule_ShouldReturnFalse_WhenObjectFormCaseSensitivePatternDoesNotMatch_UsingJsonLogicApply()
	{
		JsonNode? rule = JsonNode.Parse(
					"""
					{ "~=": { "input": { "var": "input" }, "pattern": "^a.*e$", "options": "None" } }
					""");
		JsonNode? data = JsonNode.Parse(
					"""
					{ "input": "APPLE" }
					""");

		JsonNode? result = JsonLogic.Apply(rule, data);

		// result: false — case-sensitive match fails for uppercase input
		Assert.NotNull(result);
		Assert.IsType<JsonValue>(result, false);
		Assert.False(result.GetValue<bool>());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RegexRule_ShouldThrowJsonLogicException_WhenObjectFormMissingInputProperty_UsingJsonLogicApply()
	{
		JsonNode? rule = JsonNode.Parse("""{ "~=": { "pattern": "^a.*e$" } }""");

		Assert.Throws<JsonLogicException>(() => JsonLogic.Apply(rule, (JsonNode?)null));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RegexRule_ShouldThrowJsonLogicException_WhenObjectFormMissingPatternProperty_UsingJsonLogicApply()
	{
		JsonNode? rule = JsonNode.Parse("""{ "~=": { "input": "apple" } }""");

		Assert.Throws<JsonLogicException>(() => JsonLogic.Apply(rule, (JsonNode?)null));
	}

	#endregion

	#region "regex" operator alias

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RegexRule_ShouldReturnTrue_WhenUsingRegexAliasOperator_UsingParsedRule()
	{
		// "regex" is registered as an alias for "~=" and must deserialize to the same rule type
		JsonLogicRule rule = JsonLogic.Parse(JsonNode.Parse(
					"""
					{ "regex": [{ "var": "input" }, "^a.*e$"] }
					"""));
		JsonNode? data = JsonNode.Parse(
					"""
					{ "input": "apple" }
					""");

		Assert.NotNull(rule);
		Assert.Contains("~=", rule.Operators);

		JsonNode? result = rule.Evaluate(data);

		// result: true — "apple" matches "^a.*e$" via the "regex" alias
		Assert.IsType<JsonValue>(result, false);
		Assert.True(result.GetValue<bool>());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RegexRule_ShouldReturnTrue_WhenUsingRegexAliasOperator_UsingJsonLogicApply()
	{
		// The engine must resolve the "regex" alias and apply the same IgnoreCase default
		JsonNode? rule = JsonNode.Parse(
					"""
					{ "regex": [{ "var": "input" }, "^a.*e$"] }
					""");
		JsonNode? data = JsonNode.Parse(
					"""
					{ "input": "APPLE" }
					""");

		JsonNode? result = JsonLogic.Apply(rule, data);

		// result: true — "APPLE" matches "^a.*e$" with default IgnoreCase via "regex" alias
		Assert.NotNull(result);
		Assert.IsType<JsonValue>(result, false);
		Assert.True(result.GetValue<bool>());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RegexRule_ShouldReturnFalse_WhenUsingRegexAliasWithNoneOption_UsingJsonLogicApply()
	{
		JsonNode? rule = JsonNode.Parse(
					"""
					{ "regex": [{ "var": "input" }, "^apple$", "None"] }
					""");
		JsonNode? data = JsonNode.Parse(
					"""
					{ "input": "APPLE" }
					""");

		JsonNode? result = JsonLogic.Apply(rule, data);

		// result: false — case-sensitive match via "regex" alias fails for different case
		Assert.NotNull(result);
		Assert.IsType<JsonValue>(result, false);
		Assert.False(result.GetValue<bool>());
	}

	#endregion
}
