// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Resilience;

/// <summary>
/// Tests of <see cref="ConnectRetryOptions"/> and of <see cref="ConnectRetryOptionsValidator"/>: the defaults (one attempt, a wait of half a second that doubles up to ten seconds, half of it cut at random), the limits of every
/// option, that every problem is reported together with the member it names and the credential domain, and that no message shows a value.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConnectRetryOptionsTests
{
	private static readonly ConnectRetryOptionsValidator _validator = new();

	private static string[] FailuresOf(ValidateOptionsResult result) => [.. result.Failures ?? []];

	/// <summary>
	/// Verifies that the options start with the defaults of the knobs that left the core: one attempt, a first wait of 500 milliseconds, a longest wait of ten seconds and a jitter of 50 percent, and that they are valid.
	/// </summary>
	[Fact]
	public void Defaults_MakeOneAttemptAndAreValid()
	{
		// Arrange
		ConnectRetryOptions options = new();

		// Act
		ValidateOptionsResult result = _validator.Validate(name: null, options);

		// Assert
		Assert.Equal(1, options.MaxAttempts);
		Assert.Equal(TimeSpan.FromMilliseconds(500), options.InitialDelay);
		Assert.Equal(TimeSpan.FromSeconds(10), options.MaxDelay);
		Assert.Equal(50, options.JitterPercent);
		Assert.True(result.Succeeded);
	}

	/// <summary>
	/// Verifies that the options are valid at the edges of their ranges, and when the first wait equals the longest one.
	/// </summary>
	[Fact]
	public void Validate_AtTheLimits_ReportsNothing()
	{
		// Arrange
		ConnectRetryOptions atTheLimits = new() { MaxAttempts = 8, InitialDelay = TimeSpan.Zero, MaxDelay = TimeSpan.FromMinutes(5), JitterPercent = 100 };
		ConnectRetryOptions equal = new() { MaxAttempts = 1, InitialDelay = TimeSpan.FromSeconds(3), MaxDelay = TimeSpan.FromSeconds(3), JitterPercent = 0 };

		// Act
		string[] failures = [.. FailuresOf(_validator.Validate(name: null, atTheLimits)), .. FailuresOf(_validator.Validate(name: null, equal))];

		// Assert
		Assert.Empty(failures);
	}

	/// <summary>
	/// Verifies that each value outside its range is reported on its own, with the member it names and the text of the rule.
	/// </summary>
	/// <param name="attempts">The most attempts.</param>
	/// <param name="initialSeconds">The first wait, in seconds.</param>
	/// <param name="maxSeconds">The longest wait, in seconds.</param>
	/// <param name="jitterPercent">The jitter, in percent.</param>
	/// <param name="expected">The message that is reported and nothing else.</param>
	[Theory]
	[InlineData(0, 1, 10, 50, "MaxAttempts must be from 1 to 8.")]
	[InlineData(9, 1, 10, 50, "MaxAttempts must be from 1 to 8.")]
	[InlineData(2, -1, 10, 50, "InitialDelay must be zero or positive and at most MaxDelay.")]
	[InlineData(2, 11, 10, 50, "InitialDelay must be zero or positive and at most MaxDelay.")]
	[InlineData(2, 1, 301, 50, "MaxDelay must be at most five minutes.")]
	[InlineData(2, 1, 10, -1, "JitterPercent must be from 0 to 100.")]
	[InlineData(2, 1, 10, 101, "JitterPercent must be from 0 to 100.")]
	public void Validate_WithAValueOutOfRange_ReportsTheMember(int attempts, int initialSeconds, int maxSeconds, int jitterPercent, string expected)
	{
		// Arrange
		ConnectRetryOptions options = new()
		{
			MaxAttempts = attempts,
			InitialDelay = TimeSpan.FromSeconds(initialSeconds),
			MaxDelay = TimeSpan.FromSeconds(maxSeconds),
			JitterPercent = jitterPercent,
		};

		// Act
		ValidateOptionsResult result = _validator.Validate(name: null, options);

		// Assert
		Assert.True(result.Failed);
		Assert.Equal(expected, Assert.Single(FailuresOf(result)));
	}

	/// <summary>
	/// Verifies that every problem is reported together, none shows a value, and each names its member.
	/// </summary>
	[Fact]
	public void Validate_WithSeveralProblems_ReportsAllOfThem()
	{
		// Arrange
		ConnectRetryOptions options = new() { MaxAttempts = 0, JitterPercent = 200, InitialDelay = TimeSpan.FromSeconds(-1) };

		// Act
		string[] failures = FailuresOf(_validator.Validate(name: null, options));

		// Assert
		Assert.Equal(3, failures.Length);
		Assert.Contains(failures, static failure => failure.StartsWith("MaxAttempts ", StringComparison.Ordinal));
		Assert.Contains(failures, static failure => failure.StartsWith("InitialDelay ", StringComparison.Ordinal));
		Assert.Contains(failures, static failure => failure.StartsWith("JitterPercent ", StringComparison.Ordinal));
		Assert.All(failures, static failure => Assert.DoesNotContain("200", failure, StringComparison.Ordinal));
		Assert.All(failures, static failure => Assert.DoesNotContain("-1", failure, StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that the problems of a keyed credential domain carry the domain, and that the options without a name, and the default name, carry none.
	/// </summary>
	[Fact]
	public void Validate_ForAKeyedDomain_PrefixesTheDomain()
	{
		// Arrange
		ConnectRetryOptions invalid = new() { MaxAttempts = 99 };

		// Act
		string keyed = Assert.Single(FailuresOf(_validator.Validate("lab", invalid)));
		string unnamed = Assert.Single(FailuresOf(_validator.Validate(name: null, invalid)));
		string empty = Assert.Single(FailuresOf(_validator.Validate(string.Empty, invalid)));
		string defaultName = Assert.Single(FailuresOf(_validator.Validate(Options.DefaultName, invalid)));

		// Assert
		Assert.Equal("[lab] MaxAttempts must be from 1 to 8.", keyed);
		Assert.Equal("MaxAttempts must be from 1 to 8.", unnamed);
		Assert.Equal("MaxAttempts must be from 1 to 8.", empty);
		Assert.Equal("MaxAttempts must be from 1 to 8.", defaultName);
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
		Assert.Equal("ConnectRetryOptions instance is null.", Assert.Single(FailuresOf(result)));
	}
}
