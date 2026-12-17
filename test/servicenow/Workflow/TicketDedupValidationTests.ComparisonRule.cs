// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Encodings.Web;
using GoldBull.ServiceNow.Workflow.Planning;

namespace GoldBull.ServiceNow.Workflow;

public sealed partial class TicketDedupValidationTests
{
	#region The comparison rule

	/// <summary>
	/// Verifies that a rule that is an empty object, has more than one operator, uses an unknown operator, or reads outside the comparison data is rejected.
	/// </summary>
	/// <param name="rule">The rule.</param>
	[Theory]
	[InlineData("{}")]
	[InlineData("""{"==":[1,1],"!=":[1,2]}""")]
	[InlineData("""{"bogus":[1]}""")]
	[InlineData("""{"==":[{"var":"other.x"},1]}""")]
	[InlineData("""{"==":[{"var":"primaryGroup.x"},1]}""")]
	public void ValidateInput_WithAnInvalidRule_IsRejected(string rule)
	{
		// Act and assert
		Assert.NotNull(Invalid(TicketTestData.Input() with { ComparisonRule = TicketTestData.Rule(rule) }));
	}

	/// <summary>
	/// Verifies that an input without a rule, which a deserializer produces when the member is missing, is rejected with a clear message instead of failing later.
	/// </summary>
	[Fact]
	public void ValidateInput_WithoutARule_IsRejected()
	{
		// Act and assert
		Assert.Equal("A comparison rule is required.", Invalid(TicketTestData.Input() with { ComparisonRule = null! }));
	}

	/// <summary>
	/// Verifies that a field the rule reads is checked like any other field name.
	/// </summary>
	[Fact]
	public void ValidateInput_WithARuleFieldThatIsNotAFieldName_IsRejected()
	{
		// Arrange
		TicketDedupInputV1 input = TicketTestData.Input() with { ComparisonRule = TicketTestData.Rule("""{"==":[{"var":"primary.bad-name"},{"var":"candidate.bad-name"}]}""") };

		// Act and assert
		Assert.Contains("bad-name", Invalid(input), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a rule whose fields cannot be told from the rule alone is rejected without comparison fields and accepted with them.
	/// </summary>
	/// <param name="rule">The rule.</param>
	[Theory]
	[InlineData("""{"==":[{"var":{"cat":["primary.","short_description"]}},"x"]}""")]
	[InlineData("""{"!!":[{"missing":["primary.short_description"]}]}""")]
	[InlineData("""{"==":[{"var":"primary"},{"var":"candidate"}]}""")]
	[InlineData(COLLECTION_RULE)]
	public void ValidateInput_WithAFailClosedRule_NeedsComparisonFields(string rule)
	{
		// Arrange
		TicketDedupInputV1 input = TicketTestData.Input() with { ComparisonRule = TicketTestData.Rule(rule) };

		// Act and assert
		Assert.Contains("ComparisonFields", Invalid(input), StringComparison.Ordinal);
		Assert.Null(TicketDedupValidation.ValidateInput(input with { ComparisonFields = ["short_description", "tags"] }));
	}

	/// <summary>
	/// Verifies that the length limit is measured on the compact text of the rule: a rule that is exactly at the limit is valid, one character more is rejected with the limit named.
	/// </summary>
	[Fact]
	public void ValidateInput_MeasuresTheRuleLengthOnTheCompactText()
	{
		// Arrange
		int overhead = RuleWithLiteral(string.Empty).ToJsonString(_compactOptions).Length;
		JsonObject atLimit = RuleWithLiteral(new string('x', ServiceNowWorkflowConstants.MAX_RULE_LENGTH - overhead));
		JsonObject overLimit = RuleWithLiteral(new string('x', ServiceNowWorkflowConstants.MAX_RULE_LENGTH - overhead + 1));

		// Act and assert
		Assert.Equal(ServiceNowWorkflowConstants.MAX_RULE_LENGTH, atLimit.ToJsonString(_compactOptions).Length);
		Assert.Null(TicketDedupValidation.ValidateInput(TicketTestData.Input() with { ComparisonRule = atLimit }));
		string error = Invalid(TicketTestData.Input() with { ComparisonRule = overLimit });
		Assert.Contains($"longer than {ServiceNowWorkflowConstants.MAX_RULE_LENGTH} characters", error, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the characters a pattern is typed with, <c>+ &lt; &gt; &amp; '</c>, count as one character each when the length limit is measured, although the default JSON encoder would write each of them as a six-character escape.
	/// </summary>
	[Fact]
	public void ValidateInput_CountsPatternCharactersAsSingleCharacters()
	{
		// Arrange: a literal made only of the characters the default encoder escapes, sized so that the compact text is exactly at the limit.
		const string special = "+<>&'";
		int overhead = RuleWithLiteral(string.Empty).ToJsonString(_compactOptions).Length;
		int fill = ServiceNowWorkflowConstants.MAX_RULE_LENGTH - overhead;
		string literal = string.Concat(Enumerable.Repeat(special, (fill / special.Length) + 1))[..fill];
		JsonObject atLimit = RuleWithLiteral(literal);
		JsonObject overLimit = RuleWithLiteral(literal + "+");

		// Act and assert
		Assert.Equal(ServiceNowWorkflowConstants.MAX_RULE_LENGTH, atLimit.ToJsonString(_compactOptions).Length);
		Assert.True(atLimit.ToJsonString().Length > ServiceNowWorkflowConstants.MAX_RULE_LENGTH, "The default encoder writes the same rule longer than the limit.");
		Assert.Null(TicketDedupValidation.ValidateInput(TicketTestData.Input() with { ComparisonRule = atLimit }));
		Assert.Contains($"longer than {ServiceNowWorkflowConstants.MAX_RULE_LENGTH} characters", Invalid(TicketTestData.Input() with { ComparisonRule = overLimit }), StringComparison.Ordinal);
	}

	#endregion
}
