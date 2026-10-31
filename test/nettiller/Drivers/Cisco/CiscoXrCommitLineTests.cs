// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Cisco;

/// <summary>
/// The plan the IOS XR driver makes of its commit options.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CiscoXrCommitLineTests
{
	[Theory]
	[InlineData(false, null, null, null, "commit")]
	[InlineData(true, null, null, null, "commit replace")]
	[InlineData(false, "nightly", null, null, "commit label nightly")]
	[InlineData(false, null, "change 1  \t", null, "commit comment change 1")]
	[InlineData(false, null, "   ", null, "commit")]
	[InlineData(false, null, null, 90, "commit confirmed 90")]
	[InlineData(true, "nightly", "c 1", null, "commit replace label nightly comment c 1")]
	[InlineData(true, "nightly", " ", 1, "commit replace label nightly confirmed 1")]
	[InlineData(false, null, "why", 60, "commit confirmed 60 comment why")]
	[InlineData(true, "nightly", "c 1", 60, "commit replace label nightly confirmed 60 comment c 1")]
	public void PlanOf_ComposesTheLine(bool replace, string? label, string? comment, int? delay, string expected)
	{
		// Arrange
		CiscoXrCommitOptions options = new() { Replace = replace, Label = label, Comment = comment, ConfirmDelay = delay };

		// Act
		CommitPlan plan = new CiscoXrDriver().PlanOf(options);

		// Assert
		Assert.Equal(expected, plan.Line);
		Assert.Equal(delay is null ? CommitVariant.Plain : CommitVariant.Confirmed, plan.Variant);
		Assert.Equal(replace ? 3 : 2, plan.Questions.Count);
		Assert.Equal(TimeSpan.FromSeconds(120), plan.Timeout);
	}

	[Theory]
	[InlineData(0, null, null)]
	[InlineData(-5, null, null)]
	[InlineData(null, "why?", null)]
	[InlineData(60, "why?", null)]
	[InlineData(null, null, "why?")]
	[InlineData(null, "two\nlines", null)]
	[InlineData(null, null, "two words")]
	[InlineData(null, null, " ")]
	[InlineData(null, null, "bell\a")]
	public void PlanOf_RefusesWhatTheLineCannotCarry(int? delay, string? comment, string? label)
	{
		// Arrange
		CiscoXrCommitOptions options = new() { ConfirmDelay = delay, Comment = comment, Label = label };

		// Act / Assert
		_ = Assert.Throws<ArgumentException>(() => new CiscoXrDriver().PlanOf(options));
	}

	[Theory]
	[InlineData(0)]
	[InlineData(29)]
	public void PlanOf_BelowAPlatformMinimumAboveOne_NamesTheMinimum(int delay)
	{
		// Arrange
		PlatformDescriptor descriptor = CiscoXrPlatform.Descriptor;
		CiscoXrDriver driver = new(descriptor with { Commit = descriptor.Commit with { ConfirmMinimum = 30 } });

		// Act
		ArgumentException failure = Assert.Throws<ArgumentException>(() => driver.PlanOf(new CiscoXrCommitOptions { ConfirmDelay = delay }));

		// Assert
		Assert.Contains("30 seconds", failure.Message, StringComparison.Ordinal);
	}

	[Fact]
	public void PlanOf_ATrialWithItsOwnMarkers_TakesThem()
	{
		// Arrange
		PlatformDescriptor descriptor = CiscoXrPlatform.Descriptor;
		CiscoXrDriver driver = new(descriptor with { Commit = descriptor.Commit with { ConfirmedSuccessPatterns = ["trial started"] } });

		// Act
		CommitPlan trial = driver.PlanOf(new CiscoXrCommitOptions { ConfirmDelay = 60 });
		CommitPlan plain = driver.PlanOf(new CiscoXrCommitOptions { ReadTimeout = TimeSpan.FromSeconds(5) });

		// Assert
		Assert.Equal(["trial started"], trial.SuccessPatterns);
		Assert.Equal(descriptor.Commit.SuccessPatterns, plain.SuccessPatterns);
		Assert.Equal(TimeSpan.FromSeconds(5), plain.Timeout);
	}
}
