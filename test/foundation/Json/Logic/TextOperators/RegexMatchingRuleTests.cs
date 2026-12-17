// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.Logic.TextOperators;

public sealed partial class RegexMatchingRuleTests
{
	#region Default behavior — IgnoreCase applied by default (2-arg form)

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RegexRule_ShouldReturnTrue_WhenInputMatchesPattern_UsingParsedRule()
	{
		JsonLogicRule rule = JsonLogic.Parse(JsonNode.Parse(
					"""
					{ "~=": [{ "var": "input" }, "^a.*e$"] }
					"""));
		JsonNode? data = JsonNode.Parse(
					"""
					{ "input": "apple" }
					""");

		Assert.NotNull(rule);
		Assert.Contains("~=", rule.Operators);

		JsonNode? result = rule.Evaluate(data);

		// result: true — "apple" matches "^a.*e$"
		Assert.IsType<JsonValue>(result, false);
		Assert.True(result.GetValue<bool>());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RegexRule_ShouldReturnFalse_WhenInputDoesNotMatchPattern_UsingParsedRule()
	{
		JsonLogicRule rule = JsonLogic.Parse(JsonNode.Parse(
					"""
					{ "~=": [{ "var": "input" }, "^a.*e$"] }
					"""));
		JsonNode? data = JsonNode.Parse(
					"""
					{ "input": "banana" }
					""");

		Assert.NotNull(rule);
		Assert.Contains("~=", rule.Operators);

		JsonNode? result = rule.Evaluate(data);

		// result: false — "banana" does not match "^a.*e$"
		Assert.IsType<JsonValue>(result, false);
		Assert.False(result.GetValue<bool>());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RegexRule_ShouldReturnTrue_WhenUpperCaseInputMatchesLowerCasePatternByDefault_UsingParsedRule()
	{
		// When no options argument is given, RegexOptions.IgnoreCase is used by default
		JsonLogicRule rule = JsonLogic.Parse(JsonNode.Parse(
					"""
					{ "~=": [{ "var": "input" }, "^apple$"] }
					"""));
		JsonNode? data = JsonNode.Parse(
					"""
					{ "input": "APPLE" }
					""");

		Assert.NotNull(rule);
		Assert.Contains("~=", rule.Operators);

		JsonNode? result = rule.Evaluate(data);

		// result: true — default IgnoreCase means "APPLE" matches "^apple$"
		Assert.IsType<JsonValue>(result, false);
		Assert.True(result.GetValue<bool>());
	}

	#endregion

	#region None — case-sensitive matching

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RegexRule_ShouldReturnFalse_WhenCaseSensitivePatternDoesNotMatchDifferentCaseInput_UsingParsedRule()
	{
		JsonLogicRule rule = JsonLogic.Parse(JsonNode.Parse(
					"""
					{ "~=": [{ "var": "input" }, "^a.*e$", "None"] }
					"""));
		JsonNode? data = JsonNode.Parse(
					"""
					{ "input": "Apple" }
					""");

		Assert.NotNull(rule);
		Assert.Contains("~=", rule.Operators);

		JsonNode? result = rule.Evaluate(data);

		// result: false — "Apple" does not match "^a.*e$" case-sensitively
		Assert.IsType<JsonValue>(result, false);
		Assert.False(result.GetValue<bool>());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RegexRule_ShouldReturnTrue_WhenCaseSensitivePatternMatchesSameCaseInput_UsingParsedRule()
	{
		JsonLogicRule rule = JsonLogic.Parse(JsonNode.Parse(
					"""
					{ "~=": [{ "var": "input" }, "^apple$", "None"] }
					"""));
		JsonNode? data = JsonNode.Parse(
					"""
					{ "input": "apple" }
					""");

		Assert.NotNull(rule);
		Assert.Contains("~=", rule.Operators);

		JsonNode? result = rule.Evaluate(data);

		// result: true — "apple" matches "^apple$" exactly (case-sensitive)
		Assert.IsType<JsonValue>(result, false);
		Assert.True(result.GetValue<bool>());
	}

	#endregion

	#region IgnoreCase — explicit

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RegexRule_ShouldReturnTrue_WhenInputMatchesPatternWithIgnoreCaseOption_UsingParsedRule()
	{
		JsonLogicRule rule = JsonLogic.Parse(JsonNode.Parse(
					"""
					{ "~=": [{ "var": "input" }, "^a.*e$", "IgnoreCase"] }
					"""));
		JsonNode? data = JsonNode.Parse(
					"""
					{ "input": "Apple" }
					""");

		Assert.NotNull(rule);
		Assert.Contains("~=", rule.Operators);

		JsonNode? result = rule.Evaluate(data);

		// result: true — case-insensitive match
		Assert.IsType<JsonValue>(result, false);
		Assert.True(result.GetValue<bool>());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RegexRule_ShouldReturnFalse_WhenInputDoesNotMatchPatternWithIgnoreCaseOption_UsingParsedRule()
	{
		JsonLogicRule rule = JsonLogic.Parse(JsonNode.Parse(
					"""
					{ "~=": [{ "var": "input" }, "^apple$", "IgnoreCase"] }
					"""));
		JsonNode? data = JsonNode.Parse(
					"""
					{ "input": "banana" }
					""");

		Assert.NotNull(rule);
		Assert.Contains("~=", rule.Operators);

		JsonNode? result = rule.Evaluate(data);

		// result: false — "banana" does not match "^apple$" even with IgnoreCase
		Assert.IsType<JsonValue>(result, false);
		Assert.False(result.GetValue<bool>());
	}

	#endregion

	#region Multiline — ^ and $ match per line

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RegexRule_ShouldReturnTrue_WhenInputMatchesPatternWithMultilineOption_UsingParsedRule()
	{
		JsonLogicRule rule = JsonLogic.Parse(JsonNode.Parse(
					"""
					{ "~=": [{ "var": "input" }, "^a.*e$", "Multiline"] }
					"""));
		JsonNode? data = JsonNode.Parse(
					"""
					{ "input": "line1\napple\nline3" }
					""");

		Assert.NotNull(rule);
		Assert.Contains("~=", rule.Operators);

		JsonNode? result = rule.Evaluate(data);

		// result: true — "^a.*e$" matches the "apple" line with Multiline
		Assert.IsType<JsonValue>(result, false);
		Assert.True(result.GetValue<bool>());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RegexRule_ShouldReturnFalse_WhenPatternUsesLineAnchorButMultilineOptionIsNotSet_UsingParsedRule()
	{
		// Without Multiline, ^ only matches the very start and $ the very end of the string
		JsonLogicRule rule = JsonLogic.Parse(JsonNode.Parse(
					"""
					{ "~=": [{ "var": "input" }, "^apple$", "None"] }
					"""));
		JsonNode? data = JsonNode.Parse(
					"""
					{ "input": "line1\napple\nline3" }
					""");

		Assert.NotNull(rule);
		Assert.Contains("~=", rule.Operators);

		JsonNode? result = rule.Evaluate(data);

		// result: false — without Multiline, ^ and $ anchor to the whole string, not per-line
		Assert.IsType<JsonValue>(result, false);
		Assert.False(result.GetValue<bool>());
	}

	#endregion

	#region Singleline — dot matches newline

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RegexRule_ShouldReturnTrue_WhenDotMatchesNewlineWithSinglelineOption_UsingParsedRule()
	{
		// With Singleline, . matches \n in addition to every other character
		JsonLogicRule rule = JsonLogic.Parse(JsonNode.Parse(
					"""
					{ "~=": [{ "var": "input" }, "line1.line2", "Singleline"] }
					"""));
		JsonNode? data = JsonNode.Parse(
					"""
					{ "input": "line1\nline2" }
					""");

		Assert.NotNull(rule);
		Assert.Contains("~=", rule.Operators);

		JsonNode? result = rule.Evaluate(data);

		// result: true — . matches \n with Singleline
		Assert.IsType<JsonValue>(result, false);
		Assert.True(result.GetValue<bool>());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RegexRule_ShouldReturnFalse_WhenDotDoesNotMatchNewlineWithoutSinglelineOption_UsingParsedRule()
	{
		// Without Singleline, . does not match \n
		JsonLogicRule rule = JsonLogic.Parse(JsonNode.Parse(
					"""
					{ "~=": [{ "var": "input" }, "line1.line2", "None"] }
					"""));
		JsonNode? data = JsonNode.Parse(
					"""
					{ "input": "line1\nline2" }
					""");

		Assert.NotNull(rule);
		Assert.Contains("~=", rule.Operators);

		JsonNode? result = rule.Evaluate(data);

		// result: false — . does not match \n without Singleline
		Assert.IsType<JsonValue>(result, false);
		Assert.False(result.GetValue<bool>());
	}

	#endregion

	#region Combined options

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RegexRule_ShouldReturnTrue_WhenInputMatchesPatternWithMultipleOptions_UsingParsedRule()
	{
		JsonLogicRule rule = JsonLogic.Parse(JsonNode.Parse(
					"""
					{ "~=": [{ "var": "input" }, "^a.*e$", "IgnoreCase, Multiline"] }
					"""));
		JsonNode? data = JsonNode.Parse(
					"""
					{ "input": "line1\nApple\nline3" }
					""");

		Assert.NotNull(rule);
		Assert.Contains("~=", rule.Operators);

		JsonNode? result = rule.Evaluate(data);

		// result: true — "Apple" matches per-line with IgnoreCase + Multiline
		Assert.IsType<JsonValue>(result, false);
		Assert.True(result.GetValue<bool>());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RegexRule_ShouldReturnTrue_WhenInputMatchesPatternWithIgnoreCaseAndSinglelineOptions_UsingParsedRule()
	{
		// IgnoreCase makes the match case-insensitive; Singleline makes . match \n
		JsonLogicRule rule = JsonLogic.Parse(JsonNode.Parse(
					"""
					{ "~=": [{ "var": "input" }, "LINE1.LINE2", "IgnoreCase, Singleline"] }
					"""));
		JsonNode? data = JsonNode.Parse(
					"""
					{ "input": "line1\nline2" }
					""");

		Assert.NotNull(rule);
		Assert.Contains("~=", rule.Operators);

		JsonNode? result = rule.Evaluate(data);

		// result: true — . matches \n (Singleline) and case is ignored (IgnoreCase)
		Assert.IsType<JsonValue>(result, false);
		Assert.True(result.GetValue<bool>());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RegexRule_ShouldReturnFalse_WhenInputDoesNotMatchPatternWithMultipleOptions_UsingParsedRule()
	{
		JsonLogicRule rule = JsonLogic.Parse(JsonNode.Parse(
					"""
					{ "~=": [{ "var": "input" }, "^z.*z$", "IgnoreCase, Multiline"] }
					"""));
		JsonNode? data = JsonNode.Parse(
					"""
					{ "input": "line1\nApple\nline3" }
					""");

		Assert.NotNull(rule);
		Assert.Contains("~=", rule.Operators);

		JsonNode? result = rule.Evaluate(data);

		// result: false — no line starts with z and ends with z
		Assert.IsType<JsonValue>(result, false);
		Assert.False(result.GetValue<bool>());
	}

	#endregion

	#region Options fallback — invalid or missing values default to IgnoreCase

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RegexRule_ShouldFallBackToDefaultIgnoreCase_WhenOptionsIsInvalidString_UsingParsedRule()
	{
		// An unrecognised option string is rejected by Enum.TryParse, falling back to RegexOptions.IgnoreCase
		JsonLogicRule rule = JsonLogic.Parse(JsonNode.Parse(
					"""
					{ "~=": [{ "var": "input" }, "^a.*e$", "InvalidOption"] }
					"""));
		JsonNode? data = JsonNode.Parse(
					"""
					{ "input": "APPLE" }
					""");

		Assert.NotNull(rule);
		Assert.Contains("~=", rule.Operators);

		JsonNode? result = rule.Evaluate(data);

		// result: true — fallback to IgnoreCase means "APPLE" matches "^a.*e$"
		Assert.IsType<JsonValue>(result, false);
		Assert.True(result.GetValue<bool>());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RegexRule_ShouldFallBackToDefaultIgnoreCase_WhenOptionsIsWhitespaceString_UsingParsedRule()
	{
		JsonLogicRule rule = JsonLogic.Parse(JsonNode.Parse(
					"""
					{ "~=": [{ "var": "input" }, "^a.*e$", "   "] }
					"""));
		JsonNode? data = JsonNode.Parse(
					"""
					{ "input": "APPLE" }
					""");

		Assert.NotNull(rule);
		Assert.Contains("~=", rule.Operators);

		JsonNode? result = rule.Evaluate(data);

		// result: true — whitespace-only options string falls back to IgnoreCase
		Assert.IsType<JsonValue>(result, false);
		Assert.True(result.GetValue<bool>());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RegexRule_ShouldFallBackToDefaultIgnoreCase_WhenOptionsIsEmptyString_UsingParsedRule()
	{
		JsonLogicRule rule = JsonLogic.Parse(JsonNode.Parse(
					"""
					{ "~=": [{ "var": "input" }, "^a.*e$", ""] }
					"""));
		JsonNode? data = JsonNode.Parse(
					"""
					{ "input": "APPLE" }
					""");

		Assert.NotNull(rule);
		Assert.Contains("~=", rule.Operators);

		JsonNode? result = rule.Evaluate(data);

		// result: true — empty options string falls back to IgnoreCase
		Assert.IsType<JsonValue>(result, false);
		Assert.True(result.GetValue<bool>());
	}

	#endregion

	#region Literal values — no var reference

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RegexRule_ShouldReturnTrue_WhenLiteralInputMatchesLiteralPattern_UsingParsedRule()
	{
		// Both input and pattern are JSON string literals, not var references
		JsonLogicRule rule = JsonLogic.Parse(JsonNode.Parse(
					"""
					{ "~=": ["hello world", "hello\\s+\\w+"] }
					"""));

		Assert.NotNull(rule);
		Assert.Contains("~=", rule.Operators);

		JsonNode? result = rule.Evaluate();

		// result: true — literal "hello world" matches the literal pattern
		Assert.IsType<JsonValue>(result, false);
		Assert.True(result.GetValue<bool>());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RegexRule_ShouldReturnFalse_WhenLiteralInputDoesNotMatchLiteralPattern_UsingParsedRule()
	{
		JsonLogicRule rule = JsonLogic.Parse(JsonNode.Parse(
					"""
					{ "~=": ["hello", "^world$"] }
					"""));

		Assert.NotNull(rule);
		Assert.Contains("~=", rule.Operators);

		JsonNode? result = rule.Evaluate();

		// result: false — "hello" does not match "^world$"
		Assert.IsType<JsonValue>(result, false);
		Assert.False(result.GetValue<bool>());
	}

	#endregion
}
