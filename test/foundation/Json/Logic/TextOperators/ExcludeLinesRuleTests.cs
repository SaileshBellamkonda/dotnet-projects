// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.Logic.TextOperators;

public sealed class ExcludeLinesRuleTests
{
	private static readonly string[] _sampleLines =
	[
		"Hello",                    // 0
		"  Sent from my iPhone",    // 1 (indented)
		"Error code: E42",          // 2
		"Regards,",                 // 3
		"Bob",                      // 4
		"--",                       // 5
		"Please unsubscribe here",  // 6
		"request failed",           // 7
	];

	private static readonly string _sample = string.Join('\n', _sampleLines);

	private static string RuleJson(string mode, string value, string? options = null)
		=> options is null
			? $$"""{ "excludeLines": [{ "var": "text" }, {{TextRuleTestHelper.Quote(mode)}}, {{TextRuleTestHelper.Quote(value)}}] }"""
			: $$"""{ "excludeLines": [{ "var": "text" }, {{TextRuleTestHelper.Quote(mode)}}, {{TextRuleTestHelper.Quote(value)}}, {{TextRuleTestHelper.Quote(options)}}] }""";

	private static string Without(params int[] indexes)
		=> string.Join('\n', _sampleLines.Where((_, index) => !indexes.Contains(index)));

	#region Each mode — parsed rule and JsonLogic.Apply

	[Theory]
	[InlineData("startsWith", "Sent from", 1)]
	[InlineData("endsWith", "failed", 7)]
	[InlineData("contains", "unsubscribe", 6)]
	[InlineData("equals", "Bob", 4)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExcludeLines_ShouldRemoveTheMatchingLine_ForEveryLiteralMode(string mode, string value, int removedIndex)
	{
		string data = TextRuleTestHelper.DataWith("text", _sample);

		foreach (JsonNode? result in TextRuleTestHelper.ApplyBoth(RuleJson(mode, value), data))
		{
			Assert.Equal(Without(removedIndex), result?.GetValue<string>());
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExcludeLines_ShouldRemoveEveryLineThatMatchesTheRegularExpression_InRegexMode()
	{
		string data = TextRuleTestHelper.DataWith("text", _sample);

		foreach (JsonNode? result in TextRuleTestHelper.ApplyBoth(RuleJson("regex", @"^\s*(--|Regards)"), data))
		{
			Assert.Equal(Without(3, 5), result?.GetValue<string>());
		}
	}

	#endregion

	#region Case, trimming and mode names

	[Theory]
	[InlineData("SENT FROM")]
	[InlineData("sent from")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExcludeLines_ShouldIgnoreCase_ByDefaultInALiteralMode(string value)
	{
		string data = TextRuleTestHelper.DataWith("text", _sample);

		foreach (JsonNode? result in TextRuleTestHelper.ApplyBoth(RuleJson("startsWith", value), data))
		{
			Assert.Equal(Without(1), result?.GetValue<string>());
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExcludeLines_ShouldBeCaseSensitive_WhenTheOptionIsOrdinal()
	{
		string data = TextRuleTestHelper.DataWith("text", _sample);

		foreach (JsonNode? result in TextRuleTestHelper.ApplyBoth(RuleJson("startsWith", "sent from", "Ordinal"), data))
		{
			Assert.Equal(_sample, result?.GetValue<string>());
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExcludeLines_ShouldMatchAnIndentedLineOnItsTrimmedText_InALiteralMode()
	{
		string data = TextRuleTestHelper.DataWith("text", "  indented\nplain");

		foreach (JsonNode? result in TextRuleTestHelper.ApplyBoth(RuleJson("startsWith", "indented"), data))
		{
			Assert.Equal("plain", result?.GetValue<string>());
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExcludeLines_ShouldSeeTheRawLine_InRegexMode()
	{
		string data = TextRuleTestHelper.DataWith("text", "  indented\nplain");

		foreach (JsonNode? result in TextRuleTestHelper.ApplyBoth(RuleJson("regex", "^indented"), data))
		{
			Assert.Equal("  indented\nplain", result?.GetValue<string>());
		}
	}

	[Theory]
	[InlineData("STARTSWITH")]
	[InlineData("StartsWith")]
	[InlineData("startswith")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExcludeLines_ShouldAcceptTheModeNameInAnyLetterCase(string mode)
	{
		string data = TextRuleTestHelper.DataWith("text", _sample);

		foreach (JsonNode? result in TextRuleTestHelper.ApplyBoth(RuleJson(mode, "Sent from"), data))
		{
			Assert.Equal(Without(1), result?.GetValue<string>());
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExcludeLines_ShouldUseTheRegexOptions_InRegexMode()
	{
		string data = TextRuleTestHelper.DataWith("text", "ERROR one\ninfo two");

		foreach (JsonNode? result in TextRuleTestHelper.ApplyBoth(RuleJson("regex", "^error", "None"), data))
		{
			Assert.Equal("ERROR one\ninfo two", result?.GetValue<string>());
		}

		foreach (JsonNode? result in TextRuleTestHelper.ApplyBoth(RuleJson("regex", "^error", "IgnoreCase"), data))
		{
			Assert.Equal("info two", result?.GetValue<string>());
		}
	}

	#endregion

	#region Line endings, null text, no match

	[Theory]
	[InlineData("a\r\nb\r\nc")]
	[InlineData("a\nb\nc")]
	[InlineData("a\rb\rc")]
	[InlineData("a\r\nb\nc")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExcludeLines_ShouldSplitOnEveryLineEnding_AndJoinWithLineFeed(string text)
	{
		string data = TextRuleTestHelper.DataWith("text", text);

		foreach (JsonNode? result in TextRuleTestHelper.ApplyBoth(RuleJson("equals", "b"), data))
		{
			Assert.Equal("a\nc", result?.GetValue<string>());
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExcludeLines_ShouldReturnAnEmptyString_WhenTheTextIsNull()
	{
		foreach (JsonNode? result in TextRuleTestHelper.ApplyBoth(RuleJson("contains", "x"), """{ "text": null }"""))
		{
			Assert.Equal(string.Empty, result?.GetValue<string>());
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExcludeLines_ShouldReturnAnEmptyString_WhenTheTextFieldIsMissing()
	{
		foreach (JsonNode? result in TextRuleTestHelper.ApplyBoth(RuleJson("contains", "x"), "{}"))
		{
			Assert.Equal(string.Empty, result?.GetValue<string>());
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExcludeLines_ShouldReturnTheTextUnchanged_WhenNoLineMatches()
	{
		string data = TextRuleTestHelper.DataWith("text", _sample);

		foreach (JsonNode? result in TextRuleTestHelper.ApplyBoth(RuleJson("contains", "zzz-not-present"), data))
		{
			Assert.Equal(_sample, result?.GetValue<string>());
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExcludeLines_ShouldReturnAnEmptyString_WhenEveryLineMatches()
	{
		string data = TextRuleTestHelper.DataWith("text", "a1\na2");

		foreach (JsonNode? result in TextRuleTestHelper.ApplyBoth(RuleJson("startsWith", "a"), data))
		{
			Assert.Equal(string.Empty, result?.GetValue<string>());
		}
	}

	#endregion

	#region Nested in other rules

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExcludeLines_ShouldWorkInsideAndRule_UsingBothPaths()
	{
		const string rule = """{ "and": [true, { "excludeLines": [{ "var": "text" }, "startsWith", "x"] }] }""";
		string data = TextRuleTestHelper.DataWith("text", "xa\nb");

		foreach (JsonNode? result in TextRuleTestHelper.ApplyBoth(rule, data))
		{
			Assert.Equal("b", result?.GetValue<string>());
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExcludeLines_ShouldReceiveTheCurrentItem_WhenNestedInMap()
	{
		const string rule = """{ "map": [{ "var": "texts" }, { "excludeLines": [{ "var": "" }, "startsWith", "x"] }] }""";
		const string data = """{ "texts": ["xa\nb", "c\nxd"] }""";

		foreach (JsonNode? result in TextRuleTestHelper.ApplyBoth(rule, data))
		{
			JsonArray array = Assert.IsType<JsonArray>(result, false);
			Assert.Equal(["b", "c"], array.Select(node => node!.GetValue<string>()));
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExcludeLines_ShouldFeedAnEqualityRule_ComparingTwoDescriptionsWithoutTheirSignature()
	{
		const string rule = """
			{ "==": [
				{ "excludeLines": [{ "var": "primary.d" }, "startsWith", "Sent from"] },
				{ "excludeLines": [{ "var": "candidate.d" }, "startsWith", "Sent from"] }
			] }
			""";
		string equal = new JsonObject
		{
			["primary"] = new JsonObject { ["d"] = "disk full\nSent from my iPhone" },
			["candidate"] = new JsonObject { ["d"] = "disk full\nSent from Outlook" },
		}.ToJsonString();
		string different = new JsonObject
		{
			["primary"] = new JsonObject { ["d"] = "disk full\nSent from my iPhone" },
			["candidate"] = new JsonObject { ["d"] = "cpu hot\nSent from Outlook" },
		}.ToJsonString();

		foreach (JsonNode? result in TextRuleTestHelper.ApplyBoth(rule, equal))
		{
			Assert.True(result!.GetValue<bool>());
		}

		foreach (JsonNode? result in TextRuleTestHelper.ApplyBoth(rule, different))
		{
			Assert.False(result!.GetValue<bool>());
		}
	}

	#endregion

	#region Rejected arguments

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExcludeLines_ShouldThrowJsonLogicException_WhenTheModeIsUnknown()
	{
		string data = TextRuleTestHelper.DataWith("text", "a");

		Assert.Throws<JsonLogicException>(() => TextRuleTestHelper.ApplyRule(RuleJson("beginsWith", "a"), data));
		Assert.Throws<JsonLogicException>(() => TextRuleTestHelper.ApplyStatic(RuleJson("beginsWith", "a"), data));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExcludeLines_ShouldThrowJsonLogicException_WhenTheModeIsMissing()
	{
		const string rule = """{ "excludeLines": [{ "var": "text" }, null, "a"] }""";
		string data = TextRuleTestHelper.DataWith("text", "a");

		Assert.Throws<JsonLogicException>(() => TextRuleTestHelper.ApplyRule(rule, data));
		Assert.Throws<JsonLogicException>(() => TextRuleTestHelper.ApplyStatic(rule, data));
	}

	[Theory]
	[InlineData("startsWith")]
	[InlineData("endsWith")]
	[InlineData("contains")]
	[InlineData("equals")]
	[InlineData("regex")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExcludeLines_ShouldThrowJsonLogicException_WhenTheValueIsEmpty(string mode)
	{
		string data = TextRuleTestHelper.DataWith("text", "a");

		Assert.Throws<JsonLogicException>(() => TextRuleTestHelper.ApplyRule(RuleJson(mode, string.Empty), data));
		Assert.Throws<JsonLogicException>(() => TextRuleTestHelper.ApplyStatic(RuleJson(mode, string.Empty), data));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExcludeLines_ShouldThrowJsonLogicException_WhenTheValueIsNull()
	{
		const string rule = """{ "excludeLines": [{ "var": "text" }, "contains", null] }""";
		string data = TextRuleTestHelper.DataWith("text", "a");

		Assert.Throws<JsonLogicException>(() => TextRuleTestHelper.ApplyRule(rule, data));
		Assert.Throws<JsonLogicException>(() => TextRuleTestHelper.ApplyStatic(rule, data));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExcludeLines_ShouldThrowJsonLogicException_WhenALiteralModeHasARegexOption()
	{
		string data = TextRuleTestHelper.DataWith("text", "a");

		Assert.Throws<JsonLogicException>(() => TextRuleTestHelper.ApplyRule(RuleJson("contains", "a", "IgnoreCase"), data));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExcludeLines_ShouldThrowJsonLogicException_WhenTheRegexUsesALookaround()
	{
		string data = TextRuleTestHelper.DataWith("text", "a");

		Assert.Throws<JsonLogicException>(() => TextRuleTestHelper.ApplyRule(RuleJson("regex", "(?<=a)b"), data));
		Assert.Throws<JsonLogicException>(() => TextRuleTestHelper.ApplyStatic(RuleJson("regex", "(?<=a)b"), data));
	}

	[Theory]
	[InlineData("""{ "excludeLines": [] }""")]
	[InlineData("""{ "excludeLines": ["a", "contains"] }""")]
	[InlineData("""{ "excludeLines": ["a", "contains", "b", "Ordinal", "extra"] }""")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExcludeLines_ShouldThrowJsonLogicException_WhenParsedWithTheWrongNumberOfArguments(string json)
	{
		Assert.Throws<JsonLogicException>(() => JsonLogic.Parse(JsonNode.Parse(json)));
	}

	[Theory]
	[InlineData("""{ "excludeLines": ["a", "contains"] }""")]
	[InlineData("""{ "excludeLines": ["a", "contains", "b", "Ordinal", "extra"] }""")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExcludeLines_ShouldThrowJsonLogicException_WhenAppliedWithTheWrongNumberOfArguments_UsingJsonLogicApply(string json)
	{
		Assert.Throws<JsonLogicException>(() => JsonLogic.Apply(JsonNode.Parse(json), (JsonNode?)null));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExcludeLines_ShouldThrowJsonLogicException_WhenParsedFromAnObject()
	{
		Assert.Throws<JsonLogicException>(() =>
			JsonLogic.Parse(JsonNode.Parse("""{ "excludeLines": { "text": "a" } }""")));
	}

	#endregion

	#region Parsing and registration

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExcludeLines_ShouldGiveTheSameResult_WhenParsedFromTextAndFromNodes()
	{
		string json = RuleJson("startsWith", "Sent from", "Ordinal");
		string data = TextRuleTestHelper.DataWith("text", "Sent from a\nkeep me");

		JsonNode? fromText = JsonLogic.Parse(json).Evaluate(JsonNode.Parse(data));
		JsonNode? fromNodes = JsonLogic.Parse(JsonNode.Parse(json)).Evaluate(JsonNode.Parse(data));

		Assert.Equal("keep me", fromText!.GetValue<string>());
		Assert.Equal("keep me", fromNodes!.GetValue<string>());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExcludeLines_ShouldBeABuiltInOperator()
	{
		Assert.True(JsonLogicEngine.Default.IsOperator("excludeLines"));
		Assert.Contains("excludeLines", JsonLogic.Parse(RuleJson("startsWith", "Sent from", "Ordinal")).Operators);
	}

	#endregion
}
