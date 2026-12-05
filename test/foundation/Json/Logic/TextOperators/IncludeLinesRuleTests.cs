// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.Logic.TextOperators;

public sealed class IncludeLinesRuleTests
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
			? $$"""{ "includeLines": [{ "var": "text" }, {{TextRuleTestHelper.Quote(mode)}}, {{TextRuleTestHelper.Quote(value)}}] }"""
			: $$"""{ "includeLines": [{ "var": "text" }, {{TextRuleTestHelper.Quote(mode)}}, {{TextRuleTestHelper.Quote(value)}}, {{TextRuleTestHelper.Quote(options)}}] }""";

	private static string Only(params int[] indexes)
		=> string.Join('\n', _sampleLines.Where((_, index) => indexes.Contains(index)));

	#region Each mode — parsed rule and JsonLogic.Apply

	[Theory]
	[InlineData("startsWith", "Sent from", 1)]
	[InlineData("endsWith", "failed", 7)]
	[InlineData("contains", "error code", 2)]
	[InlineData("equals", "Bob", 4)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void IncludeLines_ShouldKeepOnlyTheMatchingLine_ForEveryLiteralMode(string mode, string value, int keptIndex)
	{
		string data = TextRuleTestHelper.DataWith("text", _sample);

		foreach (JsonNode? result in TextRuleTestHelper.ApplyBoth(RuleJson(mode, value), data))
		{
			Assert.Equal(Only(keptIndex), result?.GetValue<string>());
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void IncludeLines_ShouldKeepEveryLineThatMatchesTheRegularExpression_InRegexMode()
	{
		string data = TextRuleTestHelper.DataWith("text", _sample);

		foreach (JsonNode? result in TextRuleTestHelper.ApplyBoth(RuleJson("regex", @"^\s*(--|Regards)"), data))
		{
			Assert.Equal(Only(3, 5), result?.GetValue<string>());
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void IncludeLines_ShouldKeepTheLinesInTheirOriginalOrder_WhenSeveralMatch()
	{
		string data = TextRuleTestHelper.DataWith("text", "b2\na1\nb1\nc");

		foreach (JsonNode? result in TextRuleTestHelper.ApplyBoth(RuleJson("startsWith", "b"), data))
		{
			Assert.Equal("b2\nb1", result?.GetValue<string>());
		}
	}

	#endregion

	#region Case, trimming and mode names

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void IncludeLines_ShouldIgnoreCase_ByDefaultInALiteralMode()
	{
		string data = TextRuleTestHelper.DataWith("text", _sample);

		foreach (JsonNode? result in TextRuleTestHelper.ApplyBoth(RuleJson("contains", "ERROR CODE"), data))
		{
			Assert.Equal(Only(2), result?.GetValue<string>());
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void IncludeLines_ShouldBeCaseSensitive_WhenTheOptionIsOrdinal()
	{
		string data = TextRuleTestHelper.DataWith("text", _sample);

		foreach (JsonNode? result in TextRuleTestHelper.ApplyBoth(RuleJson("contains", "error code", "Ordinal"), data))
		{
			Assert.Equal(string.Empty, result?.GetValue<string>());
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void IncludeLines_ShouldKeepTheIndentedLineAsWritten_WhenItMatchesOnItsTrimmedText()
	{
		string data = TextRuleTestHelper.DataWith("text", "  indented\nplain");

		foreach (JsonNode? result in TextRuleTestHelper.ApplyBoth(RuleJson("startsWith", "indented"), data))
		{
			Assert.Equal("  indented", result?.GetValue<string>());
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void IncludeLines_ShouldSeeTheRawLine_InRegexMode()
	{
		string data = TextRuleTestHelper.DataWith("text", "  indented\nplain");

		foreach (JsonNode? result in TextRuleTestHelper.ApplyBoth(RuleJson("regex", "^indented"), data))
		{
			Assert.Equal(string.Empty, result?.GetValue<string>());
		}
	}

	[Theory]
	[InlineData("CONTAINS")]
	[InlineData("Contains")]
	[InlineData("contains")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void IncludeLines_ShouldAcceptTheModeNameInAnyLetterCase(string mode)
	{
		string data = TextRuleTestHelper.DataWith("text", _sample);

		foreach (JsonNode? result in TextRuleTestHelper.ApplyBoth(RuleJson(mode, "error code"), data))
		{
			Assert.Equal(Only(2), result?.GetValue<string>());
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
	public void IncludeLines_ShouldSplitOnEveryLineEnding_AndJoinWithLineFeed(string text)
	{
		string data = TextRuleTestHelper.DataWith("text", text);

		foreach (JsonNode? result in TextRuleTestHelper.ApplyBoth(RuleJson("regex", "^[ac]$"), data))
		{
			Assert.Equal("a\nc", result?.GetValue<string>());
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void IncludeLines_ShouldReturnAnEmptyString_WhenTheTextIsNull()
	{
		foreach (JsonNode? result in TextRuleTestHelper.ApplyBoth(RuleJson("contains", "x"), """{ "text": null }"""))
		{
			Assert.Equal(string.Empty, result?.GetValue<string>());
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void IncludeLines_ShouldReturnAnEmptyString_WhenNoLineMatches()
	{
		string data = TextRuleTestHelper.DataWith("text", _sample);

		foreach (JsonNode? result in TextRuleTestHelper.ApplyBoth(RuleJson("contains", "zzz-not-present"), data))
		{
			Assert.Equal(string.Empty, result?.GetValue<string>());
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void IncludeLines_ShouldReturnTheWholeText_WhenEveryLineMatches()
	{
		string data = TextRuleTestHelper.DataWith("text", "a1\na2");

		foreach (JsonNode? result in TextRuleTestHelper.ApplyBoth(RuleJson("startsWith", "a"), data))
		{
			Assert.Equal("a1\na2", result?.GetValue<string>());
		}
	}

	#endregion

	#region Nested in other rules

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void IncludeLines_ShouldReceiveTheCurrentItem_WhenNestedInMap()
	{
		const string rule = """{ "map": [{ "var": "texts" }, { "includeLines": [{ "var": "" }, "startsWith", "x"] }] }""";
		const string data = """{ "texts": ["xa\nb", "c\nxd"] }""";

		foreach (JsonNode? result in TextRuleTestHelper.ApplyBoth(rule, data))
		{
			JsonArray array = Assert.IsType<JsonArray>(result, false);
			Assert.Equal(["xa", "xd"], array.Select(node => node!.GetValue<string>()));
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void IncludeLines_ShouldFeedAnEqualityRule_ComparingOnlyTheLinesThatMatter()
	{
		const string rule = """
			{ "==": [
				{ "includeLines": [{ "var": "primary.d" }, "contains", "error code"] },
				{ "includeLines": [{ "var": "candidate.d" }, "contains", "error code"] }
			] }
			""";
		string equal = new JsonObject
		{
			["primary"] = new JsonObject { ["d"] = "hello\nError code: E42\nbye" },
			["candidate"] = new JsonObject { ["d"] = "hi there\nError code: E42" },
		}.ToJsonString();
		string different = new JsonObject
		{
			["primary"] = new JsonObject { ["d"] = "hello\nError code: E42" },
			["candidate"] = new JsonObject { ["d"] = "hello\nError code: E99" },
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
	public void IncludeLines_ShouldThrowJsonLogicException_WhenTheModeIsUnknown()
	{
		string data = TextRuleTestHelper.DataWith("text", "a");

		Assert.Throws<JsonLogicException>(() => TextRuleTestHelper.ApplyRule(RuleJson("beginsWith", "a"), data));
		Assert.Throws<JsonLogicException>(() => TextRuleTestHelper.ApplyStatic(RuleJson("beginsWith", "a"), data));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void IncludeLines_ShouldThrowJsonLogicException_WhenTheModeIsMissing()
	{
		const string rule = """{ "includeLines": [{ "var": "text" }, null, "a"] }""";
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
	public void IncludeLines_ShouldThrowJsonLogicException_WhenTheValueIsEmpty(string mode)
	{
		string data = TextRuleTestHelper.DataWith("text", "a");

		Assert.Throws<JsonLogicException>(() => TextRuleTestHelper.ApplyRule(RuleJson(mode, string.Empty), data));
		Assert.Throws<JsonLogicException>(() => TextRuleTestHelper.ApplyStatic(RuleJson(mode, string.Empty), data));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void IncludeLines_ShouldThrowJsonLogicException_WhenTheRegexUsesABackreference()
	{
		string data = TextRuleTestHelper.DataWith("text", "aa");

		Assert.Throws<JsonLogicException>(() => TextRuleTestHelper.ApplyRule(RuleJson("regex", @"(a)\1"), data));
		Assert.Throws<JsonLogicException>(() => TextRuleTestHelper.ApplyStatic(RuleJson("regex", @"(a)\1"), data));
	}

	[Theory]
	[InlineData("""{ "includeLines": [] }""")]
	[InlineData("""{ "includeLines": ["a", "contains"] }""")]
	[InlineData("""{ "includeLines": ["a", "contains", "b", "Ordinal", "extra"] }""")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void IncludeLines_ShouldThrowJsonLogicException_WhenParsedWithTheWrongNumberOfArguments(string json)
	{
		Assert.Throws<JsonLogicException>(() => JsonLogic.Parse(JsonNode.Parse(json)));
	}

	#endregion

	#region Parsing and registration

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void IncludeLines_ShouldGiveTheSameResult_WhenParsedFromTextAndFromNodes()
	{
		string json = RuleJson("contains", "error", "Ordinal");
		string data = TextRuleTestHelper.DataWith("text", "an error\nfine");

		JsonNode? fromText = JsonLogic.Parse(json).Evaluate(JsonNode.Parse(data));
		JsonNode? fromNodes = JsonLogic.Parse(JsonNode.Parse(json)).Evaluate(JsonNode.Parse(data));

		Assert.Equal("an error", fromText!.GetValue<string>());
		Assert.Equal("an error", fromNodes!.GetValue<string>());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void IncludeLines_ShouldBeABuiltInOperator()
	{
		Assert.True(JsonLogicEngine.Default.IsOperator("includeLines"));
		Assert.Contains("includeLines", JsonLogic.Parse(RuleJson("contains", "error", "Ordinal")).Operators);
	}

	#endregion
}
