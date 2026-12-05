// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.Logic.TextOperators;

/// <summary>
/// Tests that the text operators and the operator aliases are built into the engine.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TextOperatorRegistrationTests
{
	[Theory]
	[InlineData("regex", "~=", """{ "regex": ["a", "a"] }""")]
	[InlineData("le", "<=", """{ "le": [1, 2] }""")]
	public void Engine_ShouldReportTheOperatorAnAliasStandsFor(string alias, string name, string rule)
	{
		Assert.True(JsonLogicEngine.Default.IsOperator(alias));
		Assert.Equal([name], JsonLogic.Parse(rule).Operators);
	}

	[Fact]
	public void TextOperator_ShouldBeEvaluable_WithoutAnyRegistrationCall()
	{
		JsonNode? result = TextRuleTestHelper.ApplyStatic("""{ "toUpperCase": [{ "var": "input" }] }""", """{ "input": "apple" }""");

		Assert.NotNull(result);
		Assert.Equal("APPLE", result.GetValue<string>());
	}

	[Fact]
	public void Engine_ShouldGiveAnAliasTheResultOfItsOperator()
	{
		Assert.True(JsonNode.DeepEquals(
			TextRuleTestHelper.ApplyStatic("""{ "+": [1, 2] }"""),
			TextRuleTestHelper.ApplyStatic("""{ "add": [1, 2] }""")));
		Assert.True(JsonNode.DeepEquals(
			TextRuleTestHelper.ApplyStatic("""{ "<=": [1, 2] }"""),
			TextRuleTestHelper.ApplyStatic("""{ "le": [1, 2] }""")));
	}
}
