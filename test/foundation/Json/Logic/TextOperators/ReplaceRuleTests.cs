// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.Logic.TextOperators;

public sealed class ReplaceRuleTests
{
	private static string RuleJson(string pattern, string replacement, string? options = null)
		=> options is null
			? $$"""{ "replace": [{ "var": "text" }, {{TextRuleTestHelper.Quote(pattern)}}, {{TextRuleTestHelper.Quote(replacement)}}] }"""
			: $$"""{ "replace": [{ "var": "text" }, {{TextRuleTestHelper.Quote(pattern)}}, {{TextRuleTestHelper.Quote(replacement)}}, {{TextRuleTestHelper.Quote(options)}}] }""";

	#region Replacement

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Replace_ShouldReplaceEveryMatch()
	{
		string data = TextRuleTestHelper.DataWith("text", "ticket 1234 and 56789");

		foreach (JsonNode? result in TextRuleTestHelper.ApplyBoth(RuleJson(@"\d{4,}", "#"), data))
		{
			Assert.Equal("ticket # and #", result?.GetValue<string>());
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Replace_ShouldSupportGroupReferencesInTheReplacement()
	{
		string data = TextRuleTestHelper.DataWith("text", "host=web01");

		foreach (JsonNode? result in TextRuleTestHelper.ApplyBoth(RuleJson(@"host=(\w+)", "server:$1"), data))
		{
			Assert.Equal("server:web01", result?.GetValue<string>());
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Replace_ShouldAllowAnEmptyReplacement_ToDeleteTheMatch()
	{
		string data = TextRuleTestHelper.DataWith("text", "a-b-c");

		foreach (JsonNode? result in TextRuleTestHelper.ApplyBoth(RuleJson("-", string.Empty), data))
		{
			Assert.Equal("abc", result?.GetValue<string>());
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Replace_ShouldReturnTheTextUnchanged_WhenNothingMatches()
	{
		string data = TextRuleTestHelper.DataWith("text", "abc");

		foreach (JsonNode? result in TextRuleTestHelper.ApplyBoth(RuleJson("z", "y"), data))
		{
			Assert.Equal("abc", result?.GetValue<string>());
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Replace_ShouldReplaceAcrossLines_WhateverTheLineEnding()
	{
		string data = TextRuleTestHelper.DataWith("text", "x1\r\nx2\nx3");

		foreach (JsonNode? result in TextRuleTestHelper.ApplyBoth(RuleJson(@"x(\d)", "y$1"), data))
		{
			Assert.Equal("y1\r\ny2\ny3", result?.GetValue<string>());
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Replace_ShouldReturnAnEmptyString_WhenTheTextIsNull()
	{
		foreach (JsonNode? result in TextRuleTestHelper.ApplyBoth(RuleJson("a", "b"), """{ "text": null }"""))
		{
			Assert.Equal(string.Empty, result?.GetValue<string>());
		}
	}

	#endregion

	#region Options

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Replace_ShouldIgnoreCase_ByDefault_AndBeCaseSensitiveForNone()
	{
		string data = TextRuleTestHelper.DataWith("text", "Foo foo");

		foreach (JsonNode? result in TextRuleTestHelper.ApplyBoth(RuleJson("foo", "x"), data))
		{
			Assert.Equal("x x", result?.GetValue<string>());
		}

		foreach (JsonNode? result in TextRuleTestHelper.ApplyBoth(RuleJson("foo", "x", "None"), data))
		{
			Assert.Equal("Foo x", result?.GetValue<string>());
		}
	}

	#endregion

	#region Combined with other rules

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Replace_ShouldFeedAnEqualityRule_ComparingTextsThatDifferOnlyInTheirNumbers()
	{
		const string rule = """
			{ "==": [
				{ "replace": [{ "var": "primary.d" }, "\\d+", "#"] },
				{ "replace": [{ "var": "candidate.d" }, "\\d+", "#"] }
			] }
			""";
		string data = new JsonObject
		{
			["primary"] = new JsonObject { ["d"] = "disk 91% full on web01" },
			["candidate"] = new JsonObject { ["d"] = "disk 94% full on web07" },
		}.ToJsonString();

		foreach (JsonNode? result in TextRuleTestHelper.ApplyBoth(rule, data))
		{
			Assert.True(result!.GetValue<bool>());
		}
	}

	#endregion

	#region Rejected arguments

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Replace_ShouldThrowJsonLogicException_WhenThePatternIsEmpty()
	{
		string data = TextRuleTestHelper.DataWith("text", "a");

		Assert.Throws<JsonLogicException>(() => TextRuleTestHelper.ApplyRule(RuleJson(string.Empty, "x"), data));
		Assert.Throws<JsonLogicException>(() => TextRuleTestHelper.ApplyStatic(RuleJson(string.Empty, "x"), data));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Replace_ShouldThrowJsonLogicException_WhenTheReplacementIsNull()
	{
		const string rule = """{ "replace": [{ "var": "text" }, "a", null] }""";
		string data = TextRuleTestHelper.DataWith("text", "a");

		Assert.Throws<JsonLogicException>(() => TextRuleTestHelper.ApplyRule(rule, data));
		Assert.Throws<JsonLogicException>(() => TextRuleTestHelper.ApplyStatic(rule, data));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Replace_ShouldThrowJsonLogicException_WhenThePatternUsesAnAtomicGroup()
	{
		string data = TextRuleTestHelper.DataWith("text", "a");

		Assert.Throws<JsonLogicException>(() => TextRuleTestHelper.ApplyRule(RuleJson("(?>a)", "x"), data));
		Assert.Throws<JsonLogicException>(() => TextRuleTestHelper.ApplyStatic(RuleJson("(?>a)", "x"), data));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Replace_ShouldThrowJsonLogicException_WhenThePatternIsNotValid()
	{
		string data = TextRuleTestHelper.DataWith("text", "a");

		Assert.Throws<JsonLogicException>(() => TextRuleTestHelper.ApplyRule(RuleJson("(", "x"), data));
		Assert.Throws<JsonLogicException>(() => TextRuleTestHelper.ApplyStatic(RuleJson("(", "x"), data));
	}

	[Theory]
	[InlineData("""{ "replace": [] }""")]
	[InlineData("""{ "replace": ["a", "b"] }""")]
	[InlineData("""{ "replace": ["a", "b", "c", "None", "extra"] }""")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Replace_ShouldThrowJsonLogicException_WhenParsedWithTheWrongNumberOfArguments(string json)
	{
		Assert.Throws<JsonLogicException>(() => JsonLogic.Parse(JsonNode.Parse(json)));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Replace_ShouldThrowJsonLogicException_WhenAppliedWithTwoArguments_UsingJsonLogicApply()
	{
		Assert.Throws<JsonLogicException>(() => JsonLogic.Apply(JsonNode.Parse("""{ "replace": ["a", "b"] }"""), (JsonNode?)null));
	}

	#endregion

	#region Parsing and registration

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Replace_ShouldGiveTheSameResult_WhenParsedFromTextAndFromNodes()
	{
		string json = RuleJson(@"(\d+)", "<$1>", "None");
		string data = TextRuleTestHelper.DataWith("text", "n=12");

		JsonNode? fromText = JsonLogic.Parse(json).Evaluate(JsonNode.Parse(data));
		JsonNode? fromNodes = JsonLogic.Parse(JsonNode.Parse(json)).Evaluate(JsonNode.Parse(data));

		Assert.Equal("n=<12>", fromText!.GetValue<string>());
		Assert.Equal("n=<12>", fromNodes!.GetValue<string>());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Replace_ShouldBeABuiltInOperator()
	{
		Assert.True(JsonLogicEngine.Default.IsOperator("replace"));
		Assert.Contains("replace", JsonLogic.Parse(RuleJson(@"(\d+)", "<$1>", "None")).Operators);
	}

	#endregion
}
