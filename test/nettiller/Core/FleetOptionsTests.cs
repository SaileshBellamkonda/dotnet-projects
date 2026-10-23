// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of <see cref="FleetOptions"/> and <see cref="FleetResult{T}"/>: the defaults, the ranges the options accept, and the one derived property of a result.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FleetOptionsTests
{
	/// <summary>
	/// Verifies the defaults: sixteen places, no limit for a target, and every target is tried.
	/// </summary>
	[Fact]
	public void New_HasTheDocumentedDefaults()
	{
		// Arrange
		FleetOptions options = new();

		// Assert
		Assert.Equal(16, options.MaxDegreeOfParallelism);
		Assert.Null(options.PerTargetTimeout);
		Assert.False(options.StopOnFirstFailure);
	}

	/// <summary>
	/// Verifies that one and a large number are accepted as the degree of parallelism.
	/// </summary>
	/// <param name="degree">The degree.</param>
	[Theory]
	[InlineData(1)]
	[InlineData(1_000_000)]
	public void MaxDegreeOfParallelism_AtLeastOne_IsAccepted(int degree)
	{
		// Act
		FleetOptions options = new() { MaxDegreeOfParallelism = degree };

		// Assert
		Assert.Equal(degree, options.MaxDegreeOfParallelism);
	}

	/// <summary>
	/// Verifies that a degree of parallelism below one is refused.
	/// </summary>
	/// <param name="degree">The degree.</param>
	[Theory]
	[InlineData(-1)]
	[InlineData(0)]
	public void MaxDegreeOfParallelism_BelowOne_IsRefused(int degree)
	{
		// Act
		ArgumentOutOfRangeException failure = Assert.Throws<ArgumentOutOfRangeException>(() => new FleetOptions { MaxDegreeOfParallelism = degree });

		// Assert
		Assert.Equal(nameof(FleetOptions.MaxDegreeOfParallelism), failure.ParamName);
	}

	/// <summary>
	/// Verifies that a positive limit of a target, up to what the timers of the platform allow, is accepted.
	/// </summary>
	/// <param name="milliseconds">The limit in milliseconds.</param>
	[Theory]
	[InlineData(1)]
	[InlineData(int.MaxValue)]
	public void PerTargetTimeout_APositiveLimit_IsAccepted(int milliseconds)
	{
		// Arrange
		TimeSpan limit = TimeSpan.FromMilliseconds(milliseconds);

		// Act
		FleetOptions options = new() { PerTargetTimeout = limit };

		// Assert
		Assert.Equal(limit, options.PerTargetTimeout);
	}

	/// <summary>
	/// Verifies that no limit at all is allowed, also when it is set explicitly.
	/// </summary>
	[Fact]
	public void PerTargetTimeout_NoLimit_IsAccepted()
	{
		// Act
		FleetOptions options = new() { PerTargetTimeout = null };

		// Assert
		Assert.Null(options.PerTargetTimeout);
	}

	/// <summary>
	/// Verifies that a limit of a target that is zero or negative is refused.
	/// </summary>
	/// <param name="milliseconds">The limit in milliseconds.</param>
	[Theory]
	[InlineData(-1)]
	[InlineData(0)]
	public void PerTargetTimeout_ZeroOrNegative_IsRefused(int milliseconds)
	{
		// Arrange
		TimeSpan limit = TimeSpan.FromMilliseconds(milliseconds);

		// Act
		ArgumentOutOfRangeException failure = Assert.Throws<ArgumentOutOfRangeException>(() => new FleetOptions { PerTargetTimeout = limit });

		// Assert
		Assert.Equal(nameof(FleetOptions.PerTargetTimeout), failure.ParamName);
	}

	/// <summary>
	/// Verifies that a limit above what the timers of the platform allow is refused.
	/// </summary>
	[Fact]
	public void PerTargetTimeout_AboveTheLimitOfTheTimers_IsRefused()
	{
		// Act
		ArgumentOutOfRangeException failure = Assert.Throws<ArgumentOutOfRangeException>(() => new FleetOptions { PerTargetTimeout = TimeSpan.FromMilliseconds(int.MaxValue + 1L) });

		// Assert
		Assert.Equal(nameof(FleetOptions.PerTargetTimeout), failure.ParamName);
	}

	/// <summary>
	/// Verifies that a result is a success only for the outcome <see cref="FleetOutcome.Succeeded"/>.
	/// </summary>
	/// <param name="outcome">The outcome.</param>
	[Theory]
	[InlineData(FleetOutcome.Succeeded)]
	[InlineData(FleetOutcome.Failed)]
	[InlineData(FleetOutcome.TimedOut)]
	[InlineData(FleetOutcome.Cancelled)]
	[InlineData(FleetOutcome.Skipped)]
	public void Succeeded_IsTrueOnlyForTheOutcomeSucceeded(FleetOutcome outcome)
	{
		// Arrange
		FleetResult<int> result = new() { Index = 0, Target = new DeviceTarget("device.example.com"), Outcome = outcome };

		// Assert
		Assert.Equal(outcome == FleetOutcome.Succeeded, result.Succeeded);
		Assert.Equal(TimeSpan.Zero, result.Duration);
		Assert.Null(result.StartedAt);
		Assert.Null(result.Error);
	}
}
