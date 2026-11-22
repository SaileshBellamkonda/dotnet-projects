// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Planning;

/// <summary>
/// Unit tests for <see cref="FailureBudget"/>: the abort decision, exact integer comparison, and the message.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FailureBudgetTests
{
	#region IsExceeded

	/// <summary>
	/// Verifies the decision table: the budget is exceeded only when the failed share of the whole fleet is strictly greater than the allowed percentage, or on the first failure when the run must not continue.
	/// </summary>
	[Theory]
	[InlineData(true, 100, 10, 0, false)]
	[InlineData(true, 100, 10, 10, false)]
	[InlineData(true, 0, 10, 0, false)]
	[InlineData(true, 0, 10, 1, true)]
	[InlineData(true, 20, 10, 2, false)]
	[InlineData(true, 20, 10, 3, true)]
	[InlineData(true, 25, 8, 2, false)]
	[InlineData(true, 25, 8, 3, true)]
	[InlineData(true, 33, 3, 1, true)]
	[InlineData(true, 34, 3, 1, false)]
	[InlineData(true, 50, 1, 1, true)]
	[InlineData(true, 99, 500, 495, false)]
	[InlineData(true, 99, 500, 496, true)]
	[InlineData(false, 100, 10, 0, false)]
	[InlineData(false, 100, 10, 1, true)]
	[InlineData(false, 0, 10, 1, true)]
	[InlineData(true, 50, 0, 1, false)]
	[InlineData(true, 50, 4, -1, false)]
	public void IsExceeded_DecisionTable_MatchesTheRule(bool continueOnFailure, int maxFailurePercent, int total, int failed, bool expected)
	{
		// Arrange
		FailureBudget budget = new(continueOnFailure, maxFailurePercent);

		// Act & Assert
		Assert.Equal(expected, budget.IsExceeded(total, failed));
	}

	/// <summary>
	/// Verifies that the comparison uses 64-bit arithmetic, so huge counts cannot overflow into a wrong decision.
	/// </summary>
	[Fact]
	public void IsExceeded_HugeNumbers_DoNotOverflow()
	{
		// Arrange
		FailureBudget budget = new(true, 100);

		// Act & Assert
		Assert.False(budget.IsExceeded(int.MaxValue, int.MaxValue));
		Assert.True(new FailureBudget(true, 99).IsExceeded(int.MaxValue, int.MaxValue));
	}

	#endregion

	#region IsValidPercent

	/// <summary>
	/// Verifies that only 0 to 100 is a valid percentage.
	/// </summary>
	[Theory]
	[InlineData(-1, false)]
	[InlineData(0, true)]
	[InlineData(50, true)]
	[InlineData(100, true)]
	[InlineData(101, false)]
	[InlineData(int.MinValue, false)]
	public void IsValidPercent_Table_MatchesTheRange(int percent, bool expected)
	{
		// Act & Assert
		Assert.Equal(expected, FailureBudget.IsValidPercent(percent));
	}

	#endregion

	#region Describe

	/// <summary>
	/// Verifies that the message names the counts and the allowed share, and differs when the run does not continue after a failure.
	/// </summary>
	[Fact]
	public void Describe_NamesCountsAndRule()
	{
		// Act & Assert
		Assert.Equal("3 of 10 devices failed, more than the allowed 20%.", new FailureBudget(true, 20).Describe(10, 3));
		Assert.Equal("1 of 10 devices failed and the run does not continue after a failure.", new FailureBudget(false, 20).Describe(10, 1));
	}

	#endregion
}
