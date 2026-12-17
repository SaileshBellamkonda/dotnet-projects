// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.Logic.TextOperators;

public sealed partial class RegexMatchingRuleTests
{
	#region Numeric input — auto-stringified before matching

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RegexRule_ShouldReturnTrue_WhenNumericInputIsStringifiedAndMatchesPattern_UsingParsedRule()
	{
		JsonLogicRule rule = JsonLogic.Parse(JsonNode.Parse(
					"""
					{ "~=": [{ "var": "num" }, "^\\d+$"] }
					"""));
		JsonNode? data = JsonNode.Parse(
					"""
					{ "num": 42 }
					""");

		Assert.NotNull(rule);
		Assert.Contains("~=", rule.Operators);

		JsonNode? result = rule.Evaluate(data);

		// result: true — 42 is stringified to "42", which matches ^\d+$
		Assert.IsType<JsonValue>(result, false);
		Assert.True(result.GetValue<bool>());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RegexRule_ShouldReturnFalse_WhenNumericInputStringifiedDoesNotMatchPattern_UsingParsedRule()
	{
		JsonLogicRule rule = JsonLogic.Parse(JsonNode.Parse(
					"""
					{ "~=": [{ "var": "num" }, "^[a-z]+$"] }
					"""));
		JsonNode? data = JsonNode.Parse(
					"""
					{ "num": 123 }
					""");

		Assert.NotNull(rule);
		Assert.Contains("~=", rule.Operators);

		JsonNode? result = rule.Evaluate(data);

		// result: false — "123" does not match ^[a-z]+$
		Assert.IsType<JsonValue>(result, false);
		Assert.False(result.GetValue<bool>());
	}

	#endregion

	#region Edge cases

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RegexRule_ShouldReturnTrue_WhenEmptyInputMatchesEmptyPattern_UsingParsedRule()
	{
		JsonLogicRule rule = JsonLogic.Parse(JsonNode.Parse(
					"""
					{ "~=": [{ "var": "input" }, ""] }
					"""));
		JsonNode? data = JsonNode.Parse(
					"""
					{ "input": "" }
					""");

		Assert.NotNull(rule);
		Assert.Contains("~=", rule.Operators);

		JsonNode? result = rule.Evaluate(data);

		// result: true — empty pattern matches at every position, including start of empty string
		Assert.IsType<JsonValue>(result, false);
		Assert.True(result.GetValue<bool>());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RegexRule_ShouldReturnTrue_WhenEmptyPatternMatchesNonEmptyInput_UsingParsedRule()
	{
		// An empty regex matches any position, so it always succeeds
		JsonLogicRule rule = JsonLogic.Parse(JsonNode.Parse(
					"""
					{ "~=": [{ "var": "input" }, ""] }
					"""));
		JsonNode? data = JsonNode.Parse(
					"""
					{ "input": "anything" }
					""");

		Assert.NotNull(rule);
		Assert.Contains("~=", rule.Operators);

		JsonNode? result = rule.Evaluate(data);

		// result: true — empty pattern matches everywhere
		Assert.IsType<JsonValue>(result, false);
		Assert.True(result.GetValue<bool>());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RegexRule_ShouldReturnFalse_WhenEmptyInputDoesNotMatchNonEmptyPattern_UsingParsedRule()
	{
		JsonLogicRule rule = JsonLogic.Parse(JsonNode.Parse(
					"""
					{ "~=": [{ "var": "input" }, "\\S+"] }
					"""));
		JsonNode? data = JsonNode.Parse(
					"""
					{ "input": "" }
					""");

		Assert.NotNull(rule);
		Assert.Contains("~=", rule.Operators);

		JsonNode? result = rule.Evaluate(data);

		// result: false — empty string has no non-whitespace characters to match \S+
		Assert.IsType<JsonValue>(result, false);
		Assert.False(result.GetValue<bool>());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RegexRule_ShouldReturnTrue_WhenNonAnchoredPatternMatchesSubstringWithinInput_UsingParsedRule()
	{
		// A non-anchored pattern matches anywhere inside the input string
		JsonLogicRule rule = JsonLogic.Parse(JsonNode.Parse(
					"""
					{ "~=": [{ "var": "input" }, "pp"] }
					"""));
		JsonNode? data = JsonNode.Parse(
					"""
					{ "input": "apple" }
					""");

		Assert.NotNull(rule);
		Assert.Contains("~=", rule.Operators);

		JsonNode? result = rule.Evaluate(data);

		// result: true — "pp" is found inside "apple"
		Assert.IsType<JsonValue>(result, false);
		Assert.True(result.GetValue<bool>());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RegexRule_ShouldReturnFalse_WhenFullyAnchoredPatternDoesNotMatchPartialInput_UsingParsedRule()
	{
		// Anchoring with ^ and $ requires the entire string to equal the pattern content
		JsonLogicRule rule = JsonLogic.Parse(JsonNode.Parse(
					"""
					{ "~=": [{ "var": "input" }, "^pp$", "None"] }
					"""));
		JsonNode? data = JsonNode.Parse(
					"""
					{ "input": "apple" }
					""");

		Assert.NotNull(rule);
		Assert.Contains("~=", rule.Operators);

		JsonNode? result = rule.Evaluate(data);

		// result: false — "apple" does not equal "pp"
		Assert.IsType<JsonValue>(result, false);
		Assert.False(result.GetValue<bool>());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RegexRule_ShouldReturnTrue_WhenNestedVarPathMatchesPattern_UsingParsedRule()
	{
		// Demonstrates that var can navigate nested JSON properties
		JsonLogicRule rule = JsonLogic.Parse(JsonNode.Parse(
					"""
					{ "~=": [{ "var": "user.email" }, "^[^@\\s]+@[^@\\s]+$", "None"] }
					"""));
		JsonNode? data = JsonNode.Parse(
					"""
					{ "user": { "email": "alice@example.com" } }
					""");

		Assert.NotNull(rule);
		Assert.Contains("~=", rule.Operators);

		JsonNode? result = rule.Evaluate(data);

		// result: true — nested email field matches basic email pattern
		Assert.IsType<JsonValue>(result, false);
		Assert.True(result.GetValue<bool>());
	}

	#endregion

	#region Complex regex patterns

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RegexRule_ShouldReturnTrue_WhenEmailPatternMatchesValidEmailAddress_UsingParsedRule()
	{
		JsonLogicRule rule = JsonLogic.Parse(JsonNode.Parse(
					"""
					{ "~=": [{ "var": "email" }, "^[^@\\s]+@[^@\\s]+\\.[^@\\s]+$", "None"] }
					"""));
		JsonNode? data = JsonNode.Parse(
					"""
					{ "email": "user@example.com" }
					""");

		Assert.NotNull(rule);
		Assert.Contains("~=", rule.Operators);

		JsonNode? result = rule.Evaluate(data);

		// result: true — valid email format matches
		Assert.IsType<JsonValue>(result, false);
		Assert.True(result.GetValue<bool>());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RegexRule_ShouldReturnFalse_WhenEmailPatternDoesNotMatchInvalidEmailAddress_UsingParsedRule()
	{
		JsonLogicRule rule = JsonLogic.Parse(JsonNode.Parse(
					"""
					{ "~=": [{ "var": "email" }, "^[^@\\s]+@[^@\\s]+\\.[^@\\s]+$", "None"] }
					"""));
		JsonNode? data = JsonNode.Parse(
					"""
					{ "email": "not-an-email" }
					""");

		Assert.NotNull(rule);
		Assert.Contains("~=", rule.Operators);

		JsonNode? result = rule.Evaluate(data);

		// result: false — missing "@" separator
		Assert.IsType<JsonValue>(result, false);
		Assert.False(result.GetValue<bool>());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RegexRule_ShouldReturnTrue_WhenDigitsOnlyPatternMatchesAllDigitsString_UsingParsedRule()
	{
		JsonLogicRule rule = JsonLogic.Parse(JsonNode.Parse(
					"""
					{ "~=": [{ "var": "input" }, "^\\d+$", "None"] }
					"""));
		JsonNode? data = JsonNode.Parse(
					"""
					{ "input": "123456" }
					""");

		Assert.NotNull(rule);
		Assert.Contains("~=", rule.Operators);

		JsonNode? result = rule.Evaluate(data);

		// result: true — all characters are digits
		Assert.IsType<JsonValue>(result, false);
		Assert.True(result.GetValue<bool>());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RegexRule_ShouldReturnFalse_WhenDigitsOnlyPatternDoesNotMatchAlphanumericString_UsingParsedRule()
	{
		JsonLogicRule rule = JsonLogic.Parse(JsonNode.Parse(
					"""
					{ "~=": [{ "var": "input" }, "^\\d+$", "None"] }
					"""));
		JsonNode? data = JsonNode.Parse(
					"""
					{ "input": "123abc" }
					""");

		Assert.NotNull(rule);
		Assert.Contains("~=", rule.Operators);

		JsonNode? result = rule.Evaluate(data);

		// result: false — contains non-digit characters
		Assert.IsType<JsonValue>(result, false);
		Assert.False(result.GetValue<bool>());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RegexRule_ShouldReturnTrue_WhenUuidPatternMatchesValidUuid_UsingParsedRule()
	{
		JsonLogicRule rule = JsonLogic.Parse(JsonNode.Parse(
					"""
					{ "~=": [{ "var": "id" }, "^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$", "IgnoreCase"] }
					"""));
		JsonNode? data = JsonNode.Parse(
					"""
					{ "id": "550e8400-e29b-41d4-a716-446655440000" }
					""");

		Assert.NotNull(rule);
		Assert.Contains("~=", rule.Operators);

		JsonNode? result = rule.Evaluate(data);

		// result: true — valid UUID format matches
		Assert.IsType<JsonValue>(result, false);
		Assert.True(result.GetValue<bool>());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RegexRule_ShouldReturnFalse_WhenUuidPatternDoesNotMatchInvalidUuid_UsingParsedRule()
	{
		JsonLogicRule rule = JsonLogic.Parse(JsonNode.Parse(
					"""
					{ "~=": [{ "var": "id" }, "^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$", "IgnoreCase"] }
					"""));
		JsonNode? data = JsonNode.Parse(
					"""
					{ "id": "not-a-valid-uuid" }
					""");

		Assert.NotNull(rule);
		Assert.Contains("~=", rule.Operators);

		JsonNode? result = rule.Evaluate(data);

		// result: false — malformed UUID
		Assert.IsType<JsonValue>(result, false);
		Assert.False(result.GetValue<bool>());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RegexRule_ShouldReturnTrue_WhenIsoDatePatternMatchesValidDate_UsingParsedRule()
	{
		JsonLogicRule rule = JsonLogic.Parse(JsonNode.Parse(
					"""
					{ "~=": [{ "var": "date" }, "^\\d{4}-\\d{2}-\\d{2}$", "None"] }
					"""));
		JsonNode? data = JsonNode.Parse(
					"""
					{ "date": "2026-03-23" }
					""");

		Assert.NotNull(rule);
		Assert.Contains("~=", rule.Operators);

		JsonNode? result = rule.Evaluate(data);

		// result: true — ISO 8601 date format matches
		Assert.IsType<JsonValue>(result, false);
		Assert.True(result.GetValue<bool>());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RegexRule_ShouldReturnFalse_WhenIsoDatePatternDoesNotMatchInvalidDate_UsingParsedRule()
	{
		JsonLogicRule rule = JsonLogic.Parse(JsonNode.Parse(
					"""
					{ "~=": [{ "var": "date" }, "^\\d{4}-\\d{2}-\\d{2}$", "None"] }
					"""));
		JsonNode? data = JsonNode.Parse(
					"""
					{ "date": "23/03/2026" }
					""");

		Assert.NotNull(rule);
		Assert.Contains("~=", rule.Operators);

		JsonNode? result = rule.Evaluate(data);

		// result: false — slashes instead of dashes, wrong order
		Assert.IsType<JsonValue>(result, false);
		Assert.False(result.GetValue<bool>());
	}

	#endregion
}
