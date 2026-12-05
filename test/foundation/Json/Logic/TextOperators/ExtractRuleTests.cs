// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.Logic.TextOperators;

public sealed class ExtractRuleTests
{
	private static string RuleJson(string pattern, string? group = null, string? options = null)
	{
		string tail = group is null && options is null ? string.Empty : $", {group ?? "null"}";
		if (options is not null)
		{
			tail += $", {TextRuleTestHelper.Quote(options)}";
		}

		return $$"""{ "extract": [{ "var": "text" }, {{TextRuleTestHelper.Quote(pattern)}}{{tail}}] }""";
	}

	#region Groups

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Extract_ShouldReturnTheFirstCaptureGroup_ByDefault_WhenThePatternHasGroups()
	{
		string data = TextRuleTestHelper.DataWith("text", "Disk full. Error code: E42, then Error code: E99.");

		foreach (JsonNode? result in TextRuleTestHelper.ApplyBoth(RuleJson(@"Error code:\s*(\w+)"), data))
		{
			Assert.Equal("E42", result?.GetValue<string>());
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Extract_ShouldReturnTheWholeMatch_ByDefault_WhenThePatternHasNoGroups()
	{
		string data = TextRuleTestHelper.DataWith("text", "see INC0012345 for details");

		foreach (JsonNode? result in TextRuleTestHelper.ApplyBoth(RuleJson(@"INC\d+"), data))
		{
			Assert.Equal("INC0012345", result?.GetValue<string>());
		}
	}

	[Theory]
	[InlineData("0", "host=web01 port=8080")]
	[InlineData("1", "web01")]
	[InlineData("2", "8080")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Extract_ShouldReturnTheRequestedGroup(string group, string expected)
	{
		string data = TextRuleTestHelper.DataWith("text", "host=web01 port=8080");

		foreach (JsonNode? result in TextRuleTestHelper.ApplyBoth(RuleJson(@"host=(\w+) port=(\d+)", group), data))
		{
			Assert.Equal(expected, result?.GetValue<string>());
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Extract_ShouldReturnNull_WhenNothingMatches()
	{
		string data = TextRuleTestHelper.DataWith("text", "no code here");

		foreach (JsonNode? result in TextRuleTestHelper.ApplyBoth(RuleJson(@"Error code:\s*(\w+)"), data))
		{
			Assert.Null(result);
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Extract_ShouldReturnNull_WhenTheGroupDidNotTakePartInTheMatch()
	{
		string data = TextRuleTestHelper.DataWith("text", "a");

		foreach (JsonNode? result in TextRuleTestHelper.ApplyBoth(RuleJson("a(b)?", "1"), data))
		{
			Assert.Null(result);
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Extract_ShouldReturnNull_WhenTheTextIsNull()
	{
		foreach (JsonNode? result in TextRuleTestHelper.ApplyBoth(RuleJson("a"), """{ "text": null }"""))
		{
			Assert.Null(result);
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Extract_ShouldThrowJsonLogicException_WhenTheGroupDoesNotExist()
	{
		string data = TextRuleTestHelper.DataWith("text", "ab");

		Assert.Throws<JsonLogicException>(() => TextRuleTestHelper.ApplyRule(RuleJson("(a)b", "5"), data));
		Assert.Throws<JsonLogicException>(() => TextRuleTestHelper.ApplyStatic(RuleJson("(a)b", "5"), data));
	}

	[Theory]
	[InlineData("-1")]
	[InlineData("1.5")]
	[InlineData("\"x\"")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Extract_ShouldThrowJsonLogicException_WhenTheGroupIsNotAWholeNumber(string group)
	{
		string data = TextRuleTestHelper.DataWith("text", "ab");

		Assert.Throws<JsonLogicException>(() => TextRuleTestHelper.ApplyRule(RuleJson("(a)b", group), data));
		Assert.Throws<JsonLogicException>(() => TextRuleTestHelper.ApplyStatic(RuleJson("(a)b", group), data));
	}

	#endregion

	#region Options

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Extract_ShouldIgnoreCase_ByDefault()
	{
		string data = TextRuleTestHelper.DataWith("text", "ERROR CODE: E42");

		foreach (JsonNode? result in TextRuleTestHelper.ApplyBoth(RuleJson(@"error code:\s*(\w+)"), data))
		{
			Assert.Equal("E42", result?.GetValue<string>());
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Extract_ShouldBeCaseSensitive_WhenTheOptionsAreNone()
	{
		string data = TextRuleTestHelper.DataWith("text", "ERROR CODE: E42");

		foreach (JsonNode? result in TextRuleTestHelper.ApplyBoth(RuleJson(@"error code:\s*(\w+)", options: "None"), data))
		{
			Assert.Null(result);
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Extract_ShouldFallBackToIgnoreCase_WhenTheOptionsAreNotRecognised()
	{
		string data = TextRuleTestHelper.DataWith("text", "ERROR CODE: E42");

		foreach (JsonNode? result in TextRuleTestHelper.ApplyBoth(RuleJson(@"error code:\s*(\w+)", options: "NotAnOption"), data))
		{
			Assert.Equal("E42", result?.GetValue<string>());
		}
	}

	#endregion

	#region Line endings and guards

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Extract_ShouldFindTheMatchOnALaterLine_WhateverTheLineEnding()
	{
		string data = TextRuleTestHelper.DataWith("text", "first\r\nsecond\rError code: E7\nlast");

		foreach (JsonNode? result in TextRuleTestHelper.ApplyBoth(RuleJson(@"Error code:\s*(\w+)"), data))
		{
			Assert.Equal("E7", result?.GetValue<string>());
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Extract_ShouldGuardAnEqualityRule_AgainstTwoMissingValues()
	{
		const string rule = """
			{ "and": [
				{ "!!": [{ "extract": [{ "var": "primary.d" }, "code=(\\w+)"] }] },
				{ "==": [
					{ "extract": [{ "var": "primary.d" }, "code=(\\w+)"] },
					{ "extract": [{ "var": "candidate.d" }, "code=(\\w+)"] }
				] }
			] }
			""";
		string bothMissing = new JsonObject
		{
			["primary"] = new JsonObject { ["d"] = "nothing" },
			["candidate"] = new JsonObject { ["d"] = "nothing" },
		}.ToJsonString();
		string same = new JsonObject
		{
			["primary"] = new JsonObject { ["d"] = "x code=A1 y" },
			["candidate"] = new JsonObject { ["d"] = "code=A1" },
		}.ToJsonString();

		foreach (JsonNode? result in TextRuleTestHelper.ApplyBoth(rule, bothMissing))
		{
			Assert.False(result!.GetValue<bool>());
		}

		Assert.False(JsonLogic.Parse(rule).IsMatch(JsonNode.Parse(bothMissing)));

		foreach (JsonNode? result in TextRuleTestHelper.ApplyBoth(rule, same))
		{
			Assert.True(result!.GetValue<bool>());
		}

		Assert.True(JsonLogic.Parse(rule).IsMatch(JsonNode.Parse(same)));
	}

	#endregion

	#region Rejected arguments

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Extract_ShouldThrowJsonLogicException_WhenThePatternIsEmpty()
	{
		string data = TextRuleTestHelper.DataWith("text", "a");

		Assert.Throws<JsonLogicException>(() => TextRuleTestHelper.ApplyRule(RuleJson(string.Empty), data));
		Assert.Throws<JsonLogicException>(() => TextRuleTestHelper.ApplyStatic(RuleJson(string.Empty), data));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Extract_ShouldThrowJsonLogicException_WhenThePatternIsNull()
	{
		const string rule = """{ "extract": [{ "var": "text" }, null] }""";
		string data = TextRuleTestHelper.DataWith("text", "a");

		Assert.Throws<JsonLogicException>(() => TextRuleTestHelper.ApplyRule(rule, data));
		Assert.Throws<JsonLogicException>(() => TextRuleTestHelper.ApplyStatic(rule, data));
	}

	[Theory]
	[InlineData("""{ "extract": [] }""")]
	[InlineData("""{ "extract": ["a"] }""")]
	[InlineData("""{ "extract": ["a", "b", 1, "None", "extra"] }""")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Extract_ShouldThrowJsonLogicException_WhenParsedWithTheWrongNumberOfArguments(string json)
	{
		Assert.Throws<JsonLogicException>(() => JsonLogic.Parse(JsonNode.Parse(json)));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Extract_ShouldThrowJsonLogicException_WhenAppliedWithOneArgument_UsingJsonLogicApply()
	{
		Assert.Throws<JsonLogicException>(() => JsonLogic.Apply(JsonNode.Parse("""{ "extract": ["a"] }"""), (JsonNode?)null));
	}

	#endregion

	#region Parsing and registration

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Extract_ShouldGiveTheSameResult_WhenParsedFromTextAndFromNodes()
	{
		string json = RuleJson(@"code=(\w+)", "1", "None");
		string data = TextRuleTestHelper.DataWith("text", "code=A1");

		JsonNode? fromText = JsonLogic.Parse(json).Evaluate(JsonNode.Parse(data));
		JsonNode? fromNodes = JsonLogic.Parse(JsonNode.Parse(json)).Evaluate(JsonNode.Parse(data));

		Assert.Equal("A1", fromText!.GetValue<string>());
		Assert.Equal("A1", fromNodes!.GetValue<string>());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Extract_ShouldBeABuiltInOperator()
	{
		Assert.True(JsonLogicEngine.Default.IsOperator("extract"));
		Assert.Contains("extract", JsonLogic.Parse(RuleJson(@"code=(\w+)", "1", "None")).Operators);
	}

	#endregion
}
