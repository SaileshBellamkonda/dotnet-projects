// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Encodings.Web;

namespace GoldBull.ServiceNow.Workflow.Planning;

public sealed partial class TicketComparisonRuleTests
{
	#region Invalid rules

	/// <summary>
	/// Verifies that a rule that is empty, not JSON, not an object, or has no single operator is rejected.
	/// </summary>
	/// <param name="json">The rule.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("   ")]
	[InlineData("{not json")]
	[InlineData("[1,2]")]
	[InlineData("\"text\"")]
	[InlineData("true")]
	[InlineData("{}")]
	[InlineData("""{"==":[1,1],"!=":[1,2]}""")]
	public void TryCreate_WithAnUnusableRule_IsRejected(string? json)
	{
		// Act and assert
		Assert.NotEmpty(Fail(json));
	}

	/// <summary>
	/// Verifies that an unknown operator, which JsonLogic would otherwise read as data, is rejected at any depth.
	/// </summary>
	[Fact]
	public void TryCreate_WithAnUnknownOperator_IsRejected()
	{
		// Act
		string error = Fail("""{"and":[{"bogus":[1,2]},true]}""");

		// Assert
		Assert.Contains("not a valid JsonLogic rule", error, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a wrong number of arguments is rejected when the rule is checked, not when the first pair is compared.
	/// </summary>
	[Fact]
	public void TryCreate_WithTheWrongNumberOfArguments_IsRejected()
	{
		// Act
		string error = Fail("""{"~=":[{"var":"candidate.a"}]}""");

		// Assert
		Assert.Contains("does not take 1 arguments", error, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the engine takes any number of arguments for a built-in operator, as the JsonLogic reference does: the rule is valid and reads its missing argument as undefined.
	/// </summary>
	[Fact]
	public void TryCreate_WithFewerArgumentsThanTheReference_IsAccepted()
	{
		// Act
		TicketComparisonRule rule = Create("""{"==":[{"var":"primary.a"}]}""");

		// Assert
		Assert.False(rule.Evaluate(Pair("""{"a":"x"}""", "{}")));
	}

	/// <summary>
	/// Verifies that an object with several members inside the rule is rejected instead of being read as a literal.
	/// </summary>
	[Fact]
	public void TryCreate_WithAMultiMemberObjectInside_IsRejected()
	{
		// Act
		string error = Fail("""{"in":[{"var":"candidate.a"},{"x":1,"y":2}]}""");

		// Assert
		Assert.Contains("exactly one operator", error, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a rule longer than the limit is rejected before it is parsed.
	/// </summary>
	[Fact]
	public void TryCreate_WithARuleThatIsTooLong_IsRejected()
	{
		// Arrange
		string json = """{"==":[{"var":"primary.a"},"{{""".Replace("{{", new string('x', ServiceNowWorkflowConstants.MAX_RULE_LENGTH), StringComparison.Ordinal) + "\"]}";

		// Act
		string error = Fail(json);

		// Assert
		Assert.Contains(ServiceNowWorkflowConstants.MAX_RULE_LENGTH.ToString(CultureInfo.InvariantCulture), error, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a rule nested deeper than the limit is rejected, which keeps the walk of the tree bounded.
	/// </summary>
	[Fact]
	public void TryCreate_WithARuleThatIsNestedTooDeep_IsRejected()
	{
		// Arrange
		string json = string.Concat(Enumerable.Repeat("""{"!":[""", 40)) + "true" + string.Concat(Enumerable.Repeat("]}", 40));

		// Act
		string error = Fail(json);

		// Assert
		Assert.Contains("not valid JSON", error, StringComparison.Ordinal);
	}

	#endregion
}
