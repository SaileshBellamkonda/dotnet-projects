// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Resilience;

/// <summary>
/// The options of the circuit breaker: the defaults that apply when nothing sets them, the limits that the validation holds every value to, and the messages that name an option and its limits and never a value.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CircuitBreakerOptionsTests
{
	private static ValidateOptionsResult Validate(CircuitBreakerOptions options) => new CircuitBreakerOptionsValidator().Validate(Options.DefaultName, options);

	/// <summary>
	/// Verifies the defaults as fixed literals: five failures in a row, a cooldown of thirty seconds and 16384 devices; the defaults validate.
	/// </summary>
	[Fact]
	public void TheDefaults_AreFiveFailuresThirtySecondsAnd16384Devices_AndValidate()
	{
		// Arrange and Act
		CircuitBreakerOptions options = new();

		// Assert
		Assert.Equal(5, options.FailureThreshold);
		Assert.Equal(TimeSpan.FromSeconds(30), options.Cooldown);
		Assert.Equal(16384, options.MaxTrackedDevices);
		Assert.True(Validate(options).Succeeded);
	}

	/// <summary>
	/// Verifies the limits of the failure threshold as literals: from 1 to 100.
	/// </summary>
	/// <param name="threshold">The value.</param>
	/// <param name="valid">Whether the validation accepts it.</param>
	[Theory]
	[InlineData(int.MinValue, false)]
	[InlineData(-1, false)]
	[InlineData(0, false)]
	[InlineData(1, true)]
	[InlineData(100, true)]
	[InlineData(101, false)]
	[InlineData(int.MaxValue, false)]
	public void FailureThreshold_IsHeldToOneThroughOneHundred(int threshold, bool valid)
	{
		// Arrange
		CircuitBreakerOptions options = new() { FailureThreshold = threshold };

		// Act
		ValidateOptionsResult result = Validate(options);

		// Assert
		Assert.Equal(valid, result.Succeeded);
		if (!valid)
		{
			Assert.Equal("FailureThreshold must be from 1 to 100.", Assert.Single(result.Failures!));
		}
	}

	/// <summary>
	/// Verifies the limits of the cooldown as literals: greater than zero and at most one hour.
	/// </summary>
	/// <param name="ticks">The value, in ticks.</param>
	/// <param name="valid">Whether the validation accepts it.</param>
	[Theory]
	[InlineData(-1L, false)]
	[InlineData(0L, false)]
	[InlineData(1L, true)]
	[InlineData(36_000_000_000L, true)]
	[InlineData(36_000_000_001L, false)]
	public void Cooldown_IsHeldToMoreThanZeroAndAtMostOneHour(long ticks, bool valid)
	{
		// Arrange
		CircuitBreakerOptions options = new() { Cooldown = TimeSpan.FromTicks(ticks) };

		// Act
		ValidateOptionsResult result = Validate(options);

		// Assert
		Assert.Equal(valid, result.Succeeded);
		if (!valid)
		{
			Assert.Equal("Cooldown must be greater than zero and at most one hour.", Assert.Single(result.Failures!));
		}
	}

	/// <summary>
	/// Verifies the limits of the bound on the devices as literals: from 1 to 100000.
	/// </summary>
	/// <param name="devices">The value.</param>
	/// <param name="valid">Whether the validation accepts it.</param>
	[Theory]
	[InlineData(int.MinValue, false)]
	[InlineData(0, false)]
	[InlineData(1, true)]
	[InlineData(100_000, true)]
	[InlineData(100_001, false)]
	[InlineData(int.MaxValue, false)]
	public void MaxTrackedDevices_IsHeldToOneThroughOneHundredThousand(int devices, bool valid)
	{
		// Arrange
		CircuitBreakerOptions options = new() { MaxTrackedDevices = devices };

		// Act
		ValidateOptionsResult result = Validate(options);

		// Assert
		Assert.Equal(valid, result.Succeeded);
		if (!valid)
		{
			Assert.Equal("MaxTrackedDevices must be from 1 to 100000.", Assert.Single(result.Failures!));
		}
	}

	/// <summary>
	/// Verifies that every failure is reported together, in the order of the options, and that no message shows a value.
	/// </summary>
	[Fact]
	public void Validate_WithEveryOptionInvalid_ReportsAllThreeAndNoValue()
	{
		// Arrange
		CircuitBreakerOptions options = new() { FailureThreshold = 123456, Cooldown = TimeSpan.FromDays(77), MaxTrackedDevices = 7654321 };

		// Act
		ValidateOptionsResult result = Validate(options);

		// Assert
		Assert.Equal(
			["FailureThreshold must be from 1 to 100.", "Cooldown must be greater than zero and at most one hour.", "MaxTrackedDevices must be from 1 to 100000."],
			result.Failures!.ToArray());
		Assert.DoesNotContain(result.Failures!, static failure => failure.Contains("123456", StringComparison.Ordinal) || failure.Contains("77", StringComparison.Ordinal) || failure.Contains("7654321", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that a missing set of options is a failure with fixed text.
	/// </summary>
	[Fact]
	public void Validate_WithoutOptions_Fails()
	{
		// Arrange and Act
		ValidateOptionsResult result = new CircuitBreakerOptionsValidator().Validate(Options.DefaultName, null!);

		// Assert
		Assert.Equal("CircuitBreakerOptions instance is null.", Assert.Single(result.Failures!));
	}
}
