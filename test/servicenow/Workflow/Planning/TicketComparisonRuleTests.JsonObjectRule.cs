// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Encodings.Web;

namespace GoldBull.ServiceNow.Workflow.Planning;

public sealed partial class TicketComparisonRuleTests
{
	#region The rule as a JsonObject

	private static JsonObject Spaced(string literal)
		=> TicketComparisonRules.Parse($$"""{"==":[{"var":"primary.a"},"{{literal}}"]}""");

	/// <summary>
	/// Verifies that a rule given as a <see cref="JsonObject"/> is read exactly as the same rule given as text: the same fields, the same flags, and the same evaluation.
	/// </summary>
	[Fact]
	public void TryCreate_WithAJsonObject_BehavesLikeTheSameText()
	{
		// Arrange
		const string json = """{"and":[{"==":[{"var":"primary.a"},{"var":"candidate.a"}]},{"~=":[{"var":"candidate.b"},"^x"]}]}""";

		// Act
		Assert.True(TicketComparisonRule.TryCreate(TicketComparisonRules.Parse(json), JsonLogicEngine.Default, out TicketComparisonRule? fromObject, out string? error), error);
		TicketComparisonRule fromText = Create(json);

		// Assert
		Assert.Equal(fromText.Analysis.FieldPaths, fromObject.Analysis.FieldPaths);
		Assert.Equal(fromText.Analysis.UsesTextOperators, fromObject.Analysis.UsesTextOperators);
		Assert.Equal(fromText.Analysis.RequiresComparisonFields, fromObject.Analysis.RequiresComparisonFields);
		Assert.True(JsonNode.DeepEquals(fromText.Node, fromObject.Node));
		Assert.True(fromObject.Evaluate(Pair("""{"a":"1","b":"xy"}""", """{"a":"1","b":"xz"}""")));
	}

	/// <summary>
	/// Verifies that a missing rule, which a deserializer produces when the member is absent, is rejected with a clear message.
	/// </summary>
	[Fact]
	public void TryCreate_WithoutAJsonObject_IsRejected()
	{
		// Act
		bool created = TicketComparisonRule.TryCreate((JsonObject?)null, JsonLogicEngine.Default, out TicketComparisonRule? rule, out string? error);

		// Assert
		Assert.False(created);
		Assert.Null(rule);
		Assert.Equal("A comparison rule is required.", error);
	}

	/// <summary>
	/// Verifies that the objects that are not a rule are rejected like the equivalent text: an empty object and one with several operators.
	/// </summary>
	/// <param name="json">The rule.</param>
	[Theory]
	[InlineData("{}")]
	[InlineData("""{"==":[1,1],"!=":[1,2]}""")]
	[InlineData("""{"bogus":[1]}""")]
	public void TryCreate_WithAJsonObjectThatIsNotARule_IsRejected(string json)
	{
		// Act
		bool created = TicketComparisonRule.TryCreate(TicketComparisonRules.Parse(json), JsonLogicEngine.Default, out TicketComparisonRule? rule, out string? error);

		// Assert
		Assert.False(created);
		Assert.Null(rule);
		Assert.False(string.IsNullOrEmpty(error));
	}

	/// <summary>
	/// Verifies that the length limit is measured on the compact text of the rule: a rule that is exactly at the limit is accepted, one character more is rejected.
	/// </summary>
	[Fact]
	public void TryCreate_WithAJsonObject_MeasuresTheLimitOnTheCompactText()
	{
		// Arrange
		int overhead = Spaced(string.Empty).ToJsonString(_compactOptions).Length;
		JsonObject atLimit = Spaced(new string('x', ServiceNowWorkflowConstants.MAX_RULE_LENGTH - overhead));
		JsonObject overLimit = Spaced(new string('x', ServiceNowWorkflowConstants.MAX_RULE_LENGTH - overhead + 1));

		// Act
		bool atLimitCreated = TicketComparisonRule.TryCreate(atLimit, JsonLogicEngine.Default, out _, out string? atLimitError);
		bool overLimitCreated = TicketComparisonRule.TryCreate(overLimit, JsonLogicEngine.Default, out _, out string? overLimitError);

		// Assert
		Assert.Equal(ServiceNowWorkflowConstants.MAX_RULE_LENGTH, atLimit.ToJsonString(_compactOptions).Length);
		Assert.True(atLimitCreated, atLimitError);
		Assert.False(overLimitCreated);
		Assert.Contains(ServiceNowWorkflowConstants.MAX_RULE_LENGTH.ToString(CultureInfo.InvariantCulture), overLimitError, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the characters a pattern is typed with, <c>+ &lt; &gt; &amp; '</c>, count as one character each when the limit is measured on a <see cref="JsonObject"/>, although the default JSON encoder writes each of them as a six-character escape.
	/// </summary>
	[Fact]
	public void TryCreate_WithAJsonObjectOfPatternCharacters_CountsEachOfThemAsOneCharacter()
	{
		// Arrange: a literal made only of the characters the default encoder escapes, sized so that the compact text is exactly at the limit.
		const string special = "+<>&'";
		int fill = ServiceNowWorkflowConstants.MAX_RULE_LENGTH - Spaced(string.Empty).ToJsonString(_compactOptions).Length;
		string literal = string.Concat(Enumerable.Repeat(special, (fill / special.Length) + 1))[..fill];
		JsonObject atLimit = Spaced(literal);
		JsonObject overLimit = Spaced(literal + "+");

		// Act
		bool atLimitCreated = TicketComparisonRule.TryCreate(atLimit, JsonLogicEngine.Default, out TicketComparisonRule? created, out string? atLimitError);
		bool overLimitCreated = TicketComparisonRule.TryCreate(overLimit, JsonLogicEngine.Default, out _, out string? overLimitError);

		// Assert
		Assert.Equal(ServiceNowWorkflowConstants.MAX_RULE_LENGTH, atLimit.ToJsonString(_compactOptions).Length);
		Assert.True(atLimit.ToJsonString().Length > ServiceNowWorkflowConstants.MAX_RULE_LENGTH, "The default encoder writes the same rule longer than the limit.");
		Assert.True(atLimitCreated, atLimitError);
		Assert.NotNull(created);
		Assert.Equal(literal, created.Node["=="]![1]!.GetValue<string>());
		Assert.False(overLimitCreated);
		Assert.Contains(ServiceNowWorkflowConstants.MAX_RULE_LENGTH.ToString(CultureInfo.InvariantCulture), overLimitError, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that white space in the text a rule was read from does not count against the limit, because the limit is on the compact form.
	/// </summary>
	[Fact]
	public void TryCreate_WithAJsonObjectReadFromSpacedText_IgnoresTheWhiteSpace()
	{
		// Arrange
		string padding = new(' ', ServiceNowWorkflowConstants.MAX_RULE_LENGTH);
		string spaced = $$"""{ "==" : [ {{padding}} { "var" : "primary.a" } , { "var" : "candidate.a" } ] }""";

		// Act
		TicketComparisonRule rule = Create(TicketComparisonRules.Parse(spaced));

		// Assert
		Assert.True(spaced.Length > ServiceNowWorkflowConstants.MAX_RULE_LENGTH);
		Assert.Equal(["a"], rule.Analysis.FieldPaths);
	}

	/// <summary>
	/// Verifies that a rule nested deeper than the limit is rejected when it is given as a <see cref="JsonObject"/>, which the reader of the object itself would still accept.
	/// </summary>
	[Fact]
	public void TryCreate_WithAJsonObjectNestedTooDeep_IsRejected()
	{
		// Arrange: 20 pairs of an object and an array are 40 levels, past the 32 the rule allows and within the 64 the reader of the object allows.
		string json = string.Concat(Enumerable.Repeat("""{"!":[""", 20)) + "true" + string.Concat(Enumerable.Repeat("]}", 20));

		// Act
		bool created = TicketComparisonRule.TryCreate(TicketComparisonRules.Parse(json), JsonLogicEngine.Default, out _, out string? error);

		// Assert
		Assert.False(created);
		Assert.Contains("not valid JSON", error, StringComparison.Ordinal);
	}

	#endregion
}
