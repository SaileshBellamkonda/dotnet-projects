// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.Logic.TextOperators;

public sealed class RegexMatchingRuleTests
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
