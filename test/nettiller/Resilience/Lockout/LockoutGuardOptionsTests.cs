// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Resilience.Lockout;

/// <summary>
/// Tests of <see cref="LockoutGuardOptions"/> and of the validator that checks them: the defaults, the limits of every option, the messages, and that a message names the option and its limits and never the value.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LockoutGuardOptionsTests
{
	private static ValidateOptionsResult Validate(LockoutGuardOptions options) => new LockoutGuardOptionsValidator().Validate(Options.DefaultName, options);

	/// <summary>
	/// Verifies the defaults against fixed values: three refusals, a cooldown of fifteen minutes and room for 16384 pairs.
	/// </summary>
	[Fact]
	public void Defaults_AreThreeRefusals_FifteenMinutes_And16384Pairs()
	{
		// Act
		LockoutGuardOptions options = new();

		// Assert
		Assert.Equal(3, options.MaxRefusals);
		Assert.Equal(TimeSpan.FromMinutes(15), options.Cooldown);
		Assert.Equal(16384, options.MaxTrackedEntries);
	}

	/// <summary>
	/// Verifies that the defaults are valid.
	/// </summary>
	[Fact]
	public void Validate_OfTheDefaults_Succeeds()
	{
		// Act
		ValidateOptionsResult result = Validate(new LockoutGuardOptions());

		// Assert
		Assert.True(result.Succeeded);
	}

	/// <summary>
	/// Verifies the limits of the number of refusals: from 1 to 100, both ends valid.
	/// </summary>
	/// <param name="value">The number of refusals.</param>
	/// <param name="valid">Whether the value is valid.</param>
	[Theory]
	[InlineData(0, false)]
	[InlineData(1, true)]
	[InlineData(100, true)]
	[InlineData(101, false)]
	[InlineData(-5, false)]
	public void Validate_OfTheRefusals_HoldsTheLimits(int value, bool valid)
	{
		// Act
		ValidateOptionsResult result = Validate(new LockoutGuardOptions { MaxRefusals = value });

		// Assert
		Assert.Equal(valid, result.Succeeded);
	}

	/// <summary>
	/// Verifies the limits of the cooldown: from one second to 24 hours, both ends valid and a tick outside either end not.
	/// </summary>
	/// <param name="ticks">The cooldown in ticks.</param>
	/// <param name="valid">Whether the value is valid.</param>
	[Theory]
	[InlineData(0L, false)]
	[InlineData(9_999_999L, false)]
	[InlineData(10_000_000L, true)]
	[InlineData(864_000_000_000L, true)]
	[InlineData(864_000_000_001L, false)]
	[InlineData(-10_000_000L, false)]
	public void Validate_OfTheCooldown_HoldsTheLimits(long ticks, bool valid)
	{
		// Act
		ValidateOptionsResult result = Validate(new LockoutGuardOptions { Cooldown = TimeSpan.FromTicks(ticks) });

		// Assert
		Assert.Equal(valid, result.Succeeded);
	}

	/// <summary>
	/// Verifies the limits of the number of pairs: from 1 to 65536, both ends valid.
	/// </summary>
	/// <param name="value">The number of pairs.</param>
	/// <param name="valid">Whether the value is valid.</param>
	[Theory]
	[InlineData(0, false)]
	[InlineData(1, true)]
	[InlineData(65536, true)]
	[InlineData(65537, false)]
	public void Validate_OfTheTrackedEntries_HoldsTheLimits(int value, bool valid)
	{
		// Act
		ValidateOptionsResult result = Validate(new LockoutGuardOptions { MaxTrackedEntries = value });

		// Assert
		Assert.Equal(valid, result.Succeeded);
	}

	/// <summary>
	/// Verifies the text of each failure against fixed text: it names the option and its limits and never the value that was refused.
	/// </summary>
	[Fact]
	public void Validate_NamesTheOptionAndItsLimits_AndNeverTheValue()
	{
		// Act
		ValidateOptionsResult result = Validate(new LockoutGuardOptions { MaxRefusals = 12345, Cooldown = TimeSpan.FromDays(77), MaxTrackedEntries = 98765 });

		// Assert
		Assert.True(result.Failed);
		Assert.Equal(
			[
				"MaxRefusals must be from 1 to 100.",
				"Cooldown must be from one second to 24 hours.",
				"MaxTrackedEntries must be from 1 to 65536.",
			],
			result.Failures);
		Assert.DoesNotContain(result.Failures, static failure => failure.Contains("12345", StringComparison.Ordinal) || failure.Contains("98765", StringComparison.Ordinal) || failure.Contains("77", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that a validator that is given no options fails with a fixed text instead of throwing.
	/// </summary>
	[Fact]
	public void Validate_OfNoOptions_Fails()
	{
		// Act
		ValidateOptionsResult result = new LockoutGuardOptionsValidator().Validate(Options.DefaultName, null!);

		// Assert
		Assert.Equal("LockoutGuardOptions instance is null.", Assert.Single(result.Failures!));
	}
}
