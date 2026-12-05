// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;

namespace GoldBull.Json.Logic.TextOperators;

public sealed class RegexMatchingRuleTimeoutTests
{
	// "(a+)+$" backtracks exponentially on a run of "a" that ends in another character.
	private const string CATASTROPHIC_RULE = """{ "~=": [{ "var": "input" }, "(a+)+$"] }""";

	private static readonly string _catastrophicData = new JsonObject { ["input"] = new string('a', 60) + "b" }.ToJsonString();

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RegexRule_ShouldThrowJsonLogicException_WhenTheMatchExceedsTheTimeLimit_UsingParsedRule()
	{
		Stopwatch stopwatch = Stopwatch.StartNew();

		Assert.Throws<JsonLogicException>(() => TextRuleTestHelper.ApplyRule(CATASTROPHIC_RULE, _catastrophicData));

		Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(30), $"Took {stopwatch.Elapsed}.");
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RegexRule_ShouldThrowJsonLogicException_WhenTheMatchExceedsTheTimeLimit_UsingJsonLogicApply()
	{
		Stopwatch stopwatch = Stopwatch.StartNew();

		Assert.Throws<JsonLogicException>(() => TextRuleTestHelper.ApplyStatic(CATASTROPHIC_RULE, _catastrophicData));

		Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(30), $"Took {stopwatch.Elapsed}.");
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RegexRule_ShouldStillSupportABacktrackingOnlyConstruct_WithinTheTimeLimit()
	{
		// A lookbehind is not supported by the linear-time engine, so it proves the ~= rule kept the backtracking engine.
		JsonNode? result = TextRuleTestHelper.ApplyRule("""{ "~=": [{ "var": "input" }, "(?<=a)b"] }""", """{ "input": "ab" }""");

		Assert.True(result!.GetValue<bool>());
	}
}
