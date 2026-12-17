// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.ServiceNow.DTFx.Planning;

namespace GoldBull.ServiceNow.DTFx;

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

	#endregion
}
