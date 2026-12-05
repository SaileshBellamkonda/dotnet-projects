// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.Logic.TextOperators;

public sealed class ExtractAllRuleTests
{
	private static string RuleJson(string pattern, string? group = null, string? options = null)
	{
		string tail = group is null && options is null ? string.Empty : $", {group ?? "null"}";
		if (options is not null)
		{
			tail += $", {TextRuleTestHelper.Quote(options)}";
		}

		return $$"""{ "extractAll": [{ "var": "text" }, {{TextRuleTestHelper.Quote(pattern)}}{{tail}}] }""";
	}

	private static string[] Values(JsonNode? result)
		=> [.. Assert.IsType<JsonArray>(result, false).Select(node => node!.GetValue<string>())];

	#region Matches and groups

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractAll_ShouldReturnTheFirstGroupOfEveryMatch_InOrder()
	{
		string data = TextRuleTestHelper.DataWith("text", "host=web01 up\nhost=web02 down\r\nhost=db01 up");

		foreach (JsonNode? result in TextRuleTestHelper.ApplyBoth(RuleJson(@"host=(\w+)"), data))
		{
			Assert.Equal(["web01", "web02", "db01"], Values(result));
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractAll_ShouldReturnEveryWholeMatch_WhenThePatternHasNoGroups()
	{
		string data = TextRuleTestHelper.DataWith("text", "INC001 and INC002");

		foreach (JsonNode? result in TextRuleTestHelper.ApplyBoth(RuleJson(@"INC\d+"), data))
		{
			Assert.Equal(["INC001", "INC002"], Values(result));
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractAll_ShouldReturnTheRequestedGroup()
	{
		string data = TextRuleTestHelper.DataWith("text", "a=1 b=2");

		foreach (JsonNode? result in TextRuleTestHelper.ApplyBoth(RuleJson(@"(\w)=(\d)", "2"), data))
		{
			Assert.Equal(["1", "2"], Values(result));
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractAll_ShouldSkipAMatchWhoseGroupDidNotTakePart()
	{
		string data = TextRuleTestHelper.DataWith("text", "ab a ab");

		foreach (JsonNode? result in TextRuleTestHelper.ApplyBoth(RuleJson("a(b)?", "1"), data))
		{
			Assert.Equal(["b", "b"], Values(result));
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractAll_ShouldReturnAnEmptyArray_WhenNothingMatches()
	{
		string data = TextRuleTestHelper.DataWith("text", "nothing");

		foreach (JsonNode? result in TextRuleTestHelper.ApplyBoth(RuleJson(@"host=(\w+)"), data))
		{
			Assert.Empty(Assert.IsType<JsonArray>(result, false));
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractAll_ShouldReturnAnEmptyArray_WhenTheTextIsNull()
	{
		foreach (JsonNode? result in TextRuleTestHelper.ApplyBoth(RuleJson("a"), """{ "text": null }"""))
		{
			Assert.Empty(Assert.IsType<JsonArray>(result, false));
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractAll_ShouldIgnoreCase_ByDefault_AndBeCaseSensitiveForNone()
	{
		string data = TextRuleTestHelper.DataWith("text", "Host=A host=B");

		foreach (JsonNode? result in TextRuleTestHelper.ApplyBoth(RuleJson(@"host=(\w)"), data))
		{
			Assert.Equal(["A", "B"], Values(result));
		}

		foreach (JsonNode? result in TextRuleTestHelper.ApplyBoth(RuleJson(@"host=(\w)", options: "None"), data))
		{
			Assert.Equal(["B"], Values(result));
		}
	}

	#endregion

	#region Combined with array rules

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractAll_ShouldCombineWithInRule_ToTestMembership()
	{
		const string rule = """{ "in": ["web02", { "extractAll": [{ "var": "text" }, "host=(\\w+)"] }] }""";
		string data = TextRuleTestHelper.DataWith("text", "host=web01 host=web02");

		foreach (JsonNode? result in TextRuleTestHelper.ApplyBoth(rule, data))
		{
			Assert.True(result!.GetValue<bool>());
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractAll_ShouldCombineWithSomeRule_ToTestAnyValue()
	{
		const string rule = """
			{ "some": [
				{ "extractAll": [{ "var": "text" }, "(\\d+)"] },
				{ ">": [{ "var": "" }, 100] }
			] }
			""";

		foreach (JsonNode? result in TextRuleTestHelper.ApplyBoth(rule, TextRuleTestHelper.DataWith("text", "5 and 250")))
		{
			Assert.True(result!.GetValue<bool>());
		}

		foreach (JsonNode? result in TextRuleTestHelper.ApplyBoth(rule, TextRuleTestHelper.DataWith("text", "5 and 25")))
		{
			Assert.False(result!.GetValue<bool>());
		}
	}

	#endregion

	#region Rejected arguments

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractAll_ShouldThrowJsonLogicException_WhenTheGroupDoesNotExist()
	{
		string data = TextRuleTestHelper.DataWith("text", "ab");

		Assert.Throws<JsonLogicException>(() => TextRuleTestHelper.ApplyRule(RuleJson("(a)b", "3"), data));
		Assert.Throws<JsonLogicException>(() => TextRuleTestHelper.ApplyStatic(RuleJson("(a)b", "3"), data));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractAll_ShouldThrowJsonLogicException_WhenThePatternIsEmpty()
	{
		string data = TextRuleTestHelper.DataWith("text", "a");

		Assert.Throws<JsonLogicException>(() => TextRuleTestHelper.ApplyRule(RuleJson(string.Empty), data));
		Assert.Throws<JsonLogicException>(() => TextRuleTestHelper.ApplyStatic(RuleJson(string.Empty), data));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractAll_ShouldThrowJsonLogicException_WhenThePatternUsesALookaround()
	{
		string data = TextRuleTestHelper.DataWith("text", "ab");

		Assert.Throws<JsonLogicException>(() => TextRuleTestHelper.ApplyRule(RuleJson("a(?=b)"), data));
		Assert.Throws<JsonLogicException>(() => TextRuleTestHelper.ApplyStatic(RuleJson("a(?=b)"), data));
	}

	[Theory]
	[InlineData("""{ "extractAll": [] }""")]
	[InlineData("""{ "extractAll": ["a"] }""")]
	[InlineData("""{ "extractAll": ["a", "b", 1, "None", "extra"] }""")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractAll_ShouldThrowJsonLogicException_WhenParsedWithTheWrongNumberOfArguments(string json)
	{
		Assert.Throws<JsonLogicException>(() => JsonLogic.Parse(JsonNode.Parse(json)));
	}

	#endregion

	#region Parsing and registration

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractAll_ShouldGiveTheSameResult_WhenParsedFromTextAndFromNodes()
	{
		string json = RuleJson(@"host=(\w+)", "1");
		string data = TextRuleTestHelper.DataWith("text", "host=a host=b");

		JsonNode? fromText = JsonLogic.Parse(json).Evaluate(JsonNode.Parse(data));
		JsonNode? fromNodes = JsonLogic.Parse(JsonNode.Parse(json)).Evaluate(JsonNode.Parse(data));

		Assert.Equal(["a", "b"], Values(fromText));
		Assert.Equal(["a", "b"], Values(fromNodes));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractAll_ShouldBeABuiltInOperator()
	{
		Assert.True(JsonLogicEngine.Default.IsOperator("extractAll"));
		Assert.Contains("extractAll", JsonLogic.Parse(RuleJson(@"host=(\w+)", "1")).Operators);
	}

	#endregion
}
