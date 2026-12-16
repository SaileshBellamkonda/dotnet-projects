// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Encodings.Web;
using GoldBull.ServiceNow.Workflow.Planning;

namespace GoldBull.ServiceNow.Workflow;

public sealed partial class TicketDedupValidationTests
{
	#region Derived fields

	/// <summary>
	/// Verifies that a derived field that the rule reads is valid.
	/// </summary>
	[Fact]
	public void ValidateInput_WithADerivedField_IsValid()
	{
		// Act and assert
		Assert.Null(TicketDedupValidation.ValidateInput(DerivedInput()));
	}

	/// <summary>
	/// Verifies that the rule may read only the derived fields that are defined.
	/// </summary>
	[Fact]
	public void ValidateInput_WithAnUndefinedDerivedReference_IsRejected()
	{
		// Arrange
		TicketDedupInputV1 input = TicketTestData.Input() with { ComparisonRule = TicketTestData.Rule(DERIVED_RULE) };

		// Act and assert
		Assert.Contains("'body', which is not defined", Invalid(input), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a derived field that the rule does not read is still validated.
	/// </summary>
	[Fact]
	public void ValidateInput_WithAnUnusedButInvalidDerivedField_IsRejected()
	{
		// Arrange
		TicketDedupInputV1 input = TicketTestData.Input() with { DerivedFields = [new TicketDerivedFieldV1("bad name", "description", [new TicketTextStepV1(TicketTextOp.Normalize)])] };

		// Act and assert
		Assert.Contains("not valid", Invalid(input), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies the checks on the derived fields themselves: the cap, the names, the source and the steps.
	/// </summary>
	[Fact]
	public void ValidateInput_WithBadDerivedFields_IsRejected()
	{
		// Arrange
		TicketTextStepV1 normalize = new(TicketTextOp.Normalize);

		// Act and assert
		Assert.Contains("at most 8", Invalid(DerivedInput([.. Enumerable.Range(0, 9).Select(index => new TicketDerivedFieldV1("f" + index, "description", [normalize]))])), StringComparison.Ordinal);
		Assert.Contains("used twice", Invalid(DerivedInput(BodyField(), BodyField())), StringComparison.Ordinal);
		Assert.Contains("name", Invalid(DerivedInput(new TicketDerivedFieldV1("1x", "description", [normalize]))), StringComparison.Ordinal);
		Assert.Contains("name", Invalid(DerivedInput(new TicketDerivedFieldV1(new string('x', 65), "description", [normalize]))), StringComparison.Ordinal);
		Assert.Contains("source", Invalid(DerivedInput(new TicketDerivedFieldV1("body", " ", [normalize]))), StringComparison.Ordinal);
		Assert.Contains("source", Invalid(DerivedInput(new TicketDerivedFieldV1("body", "bad-source", [normalize]))), StringComparison.Ordinal);
		Assert.Contains("at least one step", Invalid(DerivedInput(new TicketDerivedFieldV1("body", "description", []))), StringComparison.Ordinal);
		Assert.Contains("at most 8", Invalid(DerivedInput(new TicketDerivedFieldV1("body", "description", [.. Enumerable.Repeat(normalize, 9)]))), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a step with a missing mode, an empty value or an unsupported regular expression is rejected with the field and the step named.
	/// </summary>
	[Fact]
	public void ValidateInput_WithBadSteps_IsRejectedNamingTheStep()
	{
		// Act and assert
		string noMode = Invalid(DerivedInput(BodyField(new TicketTextStepV1(TicketTextOp.ExcludeLines) { Pattern = "x" })));
		Assert.Contains("'body', step #0", noMode, StringComparison.Ordinal);
		Assert.Contains("Mode", noMode, StringComparison.Ordinal);

		string emptyValue = Invalid(DerivedInput(BodyField(new TicketTextStepV1(TicketTextOp.Normalize), new TicketTextStepV1(TicketTextOp.IncludeLines) { Mode = TicketLineMatchMode.Contains, Pattern = string.Empty })));
		Assert.Contains("step #1", emptyValue, StringComparison.Ordinal);

		string lookaround = Invalid(DerivedInput(BodyField(new TicketTextStepV1(TicketTextOp.Extract) { Pattern = "(?<=a)b" })));
		Assert.Contains("step #0", lookaround, StringComparison.Ordinal);
	}

	#endregion
}
