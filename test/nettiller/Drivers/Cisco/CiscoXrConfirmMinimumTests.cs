// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Cisco;

/// <summary>
/// Tests that the smallest delay of a trial commit on IOS XR is the one the description of the platform declares, as it is for a commit the engine plans from a request, and that the driver neither adds a range of
/// its own nor drops that minimum.
/// </summary>
/// <remarks>
/// The description declares a minimum of one second, so the refusal of a delay below it carries the fixed sentence for that minimum.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CiscoXrConfirmMinimumTests
{
	/// <summary>
	/// Verifies that a delay of one second, the minimum of the description, is planned as it is, and a delay of zero is refused with an argument error that names the options and holds the fixed sentence, not the value.
	/// </summary>
	[Fact]
	public void PlanOf_WithADelayAtAndBelowTheMinimumOfTheDescription_PlansTheFirstAndRefusesTheSecond()
	{
		// Arrange
		CiscoXrDriver driver = new();

		// Act
		CommitPlan atMinimum = driver.PlanOf(new CiscoXrCommitOptions { ConfirmDelay = 1 });
		ArgumentException below = Assert.Throws<ArgumentException>(() => driver.PlanOf(new CiscoXrCommitOptions { ConfirmDelay = 0 }));

		// Assert
		Assert.Equal("commit confirmed 1", atMinimum.Line);
		Assert.Equal(CommitVariant.Confirmed, atMinimum.Variant);
		Assert.Equal("options", below.ParamName);
		Assert.Equal("The confirm delay must be a number of seconds above zero. (Parameter 'options')", below.Message);
	}

	/// <summary>
	/// Verifies that every delay below the minimum, zero, a negative one and the smallest number, is refused with the same fixed sentence, which never quotes the value.
	/// </summary>
	/// <param name="seconds">The delay.</param>
	[Theory]
	[InlineData(0)]
	[InlineData(-1)]
	[InlineData(-5)]
	[InlineData(int.MinValue)]
	public void PlanOf_WithADelayBelowTheMinimum_RefusesItWithTheFixedSentence(int seconds)
	{
		// Arrange
		CiscoXrDriver driver = new();

		// Act
		ArgumentException failure = Assert.Throws<ArgumentException>(() => driver.PlanOf(new CiscoXrCommitOptions { ConfirmDelay = seconds }));

		// Assert
		Assert.Equal("options", failure.ParamName);
		Assert.Equal("The confirm delay must be a number of seconds above zero. (Parameter 'options')", failure.Message);
	}

	/// <summary>
	/// Verifies that the description of IOS XR declares the default minimum of one second, so that the product enforces no range of its own: the delays below, inside and above the range of the vendor documents are all planned.
	/// </summary>
	/// <param name="seconds">The delay.</param>
	[Theory]
	[InlineData(1)]
	[InlineData(29)]
	[InlineData(30)]
	[InlineData(300)]
	[InlineData(301)]
	[InlineData(int.MaxValue)]
	public void PlanOf_WithTheDefaultMinimumOfTheDescription_PlansEveryDelayFromOneSecond(int seconds)
	{
		// Arrange
		CiscoXrDriver driver = new();

		// Act
		CommitPlan plan = driver.PlanOf(new CiscoXrCommitOptions { ConfirmDelay = seconds });

		// Assert
		Assert.Equal(1, CiscoXrPlatform.Descriptor.Commit.ConfirmMinimum);
		Assert.Equal($"commit confirmed {seconds}", plan.Line);
	}
}
