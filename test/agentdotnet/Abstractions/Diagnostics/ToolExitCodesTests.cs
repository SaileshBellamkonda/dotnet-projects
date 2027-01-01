// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Diagnostics;

/// <summary>
/// Tests for <see cref="ToolExitCodes"/>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ToolExitCodesTests
{
	[Fact]
	public void ExitCodes_Values_AreStable()
	{
		int[] codes = [ToolExitCodes.CLEAN, ToolExitCodes.FINDINGS, ToolExitCodes.USAGE_ERROR, ToolExitCodes.UNKNOWN, ToolExitCodes.NOT_RUN];

		Assert.Equal([0, 1, 2, 3, 4], codes);
	}

	[Theory]
	[InlineData(CheckOutcome.Clean, 0)]
	[InlineData(CheckOutcome.Findings, 1)]
	[InlineData(CheckOutcome.Unknown, 3)]
	[InlineData(CheckOutcome.NotRun, 4)]
	public void FromOutcome_Outcome_ReturnsExitCode(CheckOutcome outcome, int expected) => Assert.Equal(expected, ToolExitCodes.FromOutcome(outcome));

	[Fact]
	public void FromOutcome_UndefinedOutcome_Throws() => Assert.Throws<ArgumentOutOfRangeException>(() => ToolExitCodes.FromOutcome((CheckOutcome)99));
}
