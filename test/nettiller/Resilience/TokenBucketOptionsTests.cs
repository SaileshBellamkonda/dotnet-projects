// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Resilience;

/// <summary>
/// Tests of <see cref="TokenBucketOptions"/> and of <see cref="TokenBucketOptionsValidator"/>: the defaults (a burst of five, one attempt back every second, ten thousand buckets, no site), the limits of every option, that every problem is
/// reported together with the member it names, and that no message shows a value.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TokenBucketOptionsTests
{
	private static readonly TokenBucketOptionsValidator _validator = new();

	private static string[] FailuresOf(ValidateOptionsResult result) => [.. result.Failures ?? []];

	/// <summary>
	/// Verifies that the options start with the defaults that are in use because nothing else was chosen: a burst of 5, one attempt back every second, 10000 buckets and no site, and that they are valid.
	/// </summary>
	[Fact]
	public void Defaults_AreTheDocumentedValuesAndAreValid()
	{
		// Arrange
		TokenBucketOptions options = new();

		// Act
		ValidateOptionsResult result = _validator.Validate(name: null, options);

		// Assert
		Assert.Equal(5, options.Burst);
		Assert.Equal(TimeSpan.FromSeconds(1), options.RefillInterval);
		Assert.Equal(10_000, options.MaxKeys);
		Assert.Null(options.SiteOf);
		Assert.True(result.Succeeded);
	}

	/// <summary>
	/// Verifies that the options are valid at both edges of every range.
	/// </summary>
	[Fact]
	public void Validate_AtTheLimits_ReportsNothing()
	{
		// Arrange
		TokenBucketOptions lowest = new() { Burst = 1, RefillInterval = TimeSpan.FromMilliseconds(1), MaxKeys = 1 };
		TokenBucketOptions highest = new() { Burst = 1000, RefillInterval = TimeSpan.FromHours(1), MaxKeys = 1_000_000 };

		// Act
		string[] failures = [.. FailuresOf(_validator.Validate(name: null, lowest)), .. FailuresOf(_validator.Validate(name: null, highest))];

		// Assert
		Assert.Empty(failures);
	}

	/// <summary>
	/// Verifies that each value outside its range is reported on its own, with the member it names and the text of the rule.
	/// </summary>
	/// <param name="burst">The burst.</param>
	/// <param name="intervalTicks">The refill interval, in ticks.</param>
	/// <param name="maxKeys">The most buckets.</param>
	/// <param name="expected">The message that is reported and nothing else.</param>
	[Theory]
	[InlineData(0, 10_000_000L, 10_000, "Burst must be from 1 to 1000.")]
	[InlineData(1001, 10_000_000L, 10_000, "Burst must be from 1 to 1000.")]
	[InlineData(5, 9_999L, 10_000, "RefillInterval must be from one millisecond to one hour.")]
	[InlineData(5, 0L, 10_000, "RefillInterval must be from one millisecond to one hour.")]
	[InlineData(5, 36_000_000_001L, 10_000, "RefillInterval must be from one millisecond to one hour.")]
	[InlineData(5, 10_000_000L, 0, "MaxKeys must be from 1 to 1000000.")]
	[InlineData(5, 10_000_000L, 1_000_001, "MaxKeys must be from 1 to 1000000.")]
	public void Validate_WithAValueOutOfRange_ReportsTheMember(int burst, long intervalTicks, int maxKeys, string expected)
	{
		// Arrange
		TokenBucketOptions options = new() { Burst = burst, RefillInterval = TimeSpan.FromTicks(intervalTicks), MaxKeys = maxKeys };

		// Act
		ValidateOptionsResult result = _validator.Validate(name: null, options);

		// Assert
		Assert.True(result.Failed);
		Assert.Equal(expected, Assert.Single(FailuresOf(result)));
	}

	/// <summary>
	/// Verifies that every problem is reported together, in the order of the members, and that none shows a value.
	/// </summary>
	[Fact]
	public void Validate_WithSeveralProblems_ReportsAllOfThemWithoutTheirValues()
	{
		// Arrange
		TokenBucketOptions options = new() { Burst = 4242, RefillInterval = TimeSpan.FromSeconds(-7777), MaxKeys = -9191 };

		// Act
		string[] failures = FailuresOf(_validator.Validate(name: null, options));

		// Assert
		Assert.Equal(["Burst must be from 1 to 1000.", "RefillInterval must be from one millisecond to one hour.", "MaxKeys must be from 1 to 1000000."], failures);
		Assert.All(failures, static failure => Assert.DoesNotContain("4242", failure, StringComparison.Ordinal));
		Assert.All(failures, static failure => Assert.DoesNotContain("7777", failure, StringComparison.Ordinal));
		Assert.All(failures, static failure => Assert.DoesNotContain("9191", failure, StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that a missing options object is a failure and not an exception.
	/// </summary>
	[Fact]
	public void Validate_WithNoOptions_Fails()
	{
		// Act
		ValidateOptionsResult result = _validator.Validate(name: null, options: null!);

		// Assert
		Assert.Equal("TokenBucketOptions instance is null.", Assert.Single(FailuresOf(result)));
	}
}
