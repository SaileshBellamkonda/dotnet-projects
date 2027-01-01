// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Diagnostics;

/// <summary>
/// Tests for <see cref="CheckOutcomeRules"/>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CheckOutcomeRulesTests
{
	[Theory]
	[InlineData(CheckOutcome.Clean, CheckOutcome.Clean, CheckOutcome.Clean)]
	[InlineData(CheckOutcome.Clean, CheckOutcome.Findings, CheckOutcome.Findings)]
	[InlineData(CheckOutcome.Clean, CheckOutcome.Unknown, CheckOutcome.Unknown)]
	[InlineData(CheckOutcome.Clean, CheckOutcome.NotRun, CheckOutcome.NotRun)]
	[InlineData(CheckOutcome.Findings, CheckOutcome.Clean, CheckOutcome.Findings)]
	[InlineData(CheckOutcome.Findings, CheckOutcome.Findings, CheckOutcome.Findings)]
	[InlineData(CheckOutcome.Findings, CheckOutcome.Unknown, CheckOutcome.Findings)]
	[InlineData(CheckOutcome.Findings, CheckOutcome.NotRun, CheckOutcome.Findings)]
	[InlineData(CheckOutcome.Unknown, CheckOutcome.Clean, CheckOutcome.Unknown)]
	[InlineData(CheckOutcome.Unknown, CheckOutcome.Findings, CheckOutcome.Findings)]
	[InlineData(CheckOutcome.Unknown, CheckOutcome.Unknown, CheckOutcome.Unknown)]
	[InlineData(CheckOutcome.Unknown, CheckOutcome.NotRun, CheckOutcome.NotRun)]
	[InlineData(CheckOutcome.NotRun, CheckOutcome.Clean, CheckOutcome.NotRun)]
	[InlineData(CheckOutcome.NotRun, CheckOutcome.Findings, CheckOutcome.Findings)]
	[InlineData(CheckOutcome.NotRun, CheckOutcome.Unknown, CheckOutcome.NotRun)]
	[InlineData(CheckOutcome.NotRun, CheckOutcome.NotRun, CheckOutcome.NotRun)]
	public void Combine_TwoOutcomes_ReturnsTheStrongest(CheckOutcome first, CheckOutcome second, CheckOutcome expected) => Assert.Equal(expected, CheckOutcomeRules.Combine(first, second));

	[Fact]
	public void Combine_NoOutcome_ReturnsClean() => Assert.Equal(CheckOutcome.Clean, CheckOutcomeRules.Combine());

	[Fact]
	public void Combine_UndefinedOutcome_Throws() => Assert.Throws<ArgumentOutOfRangeException>(() => CheckOutcomeRules.Combine((CheckOutcome)99));

	[Theory]
	[InlineData(BuildSeverity.Info, CheckOutcome.Clean)]
	[InlineData(BuildSeverity.Warning, CheckOutcome.Findings)]
	[InlineData(BuildSeverity.Error, CheckOutcome.Findings)]
	public void FromSeverity_Severity_ReturnsOutcome(BuildSeverity severity, CheckOutcome expected) => Assert.Equal(expected, CheckOutcomeRules.FromSeverity(severity));

	[Fact]
	public void FromSeverity_UndefinedSeverity_Throws() => Assert.Throws<ArgumentOutOfRangeException>(() => CheckOutcomeRules.FromSeverity((BuildSeverity)99));
}
