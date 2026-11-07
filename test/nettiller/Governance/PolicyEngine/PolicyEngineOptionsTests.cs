// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Governance.PolicyEngine;

/// <summary>
/// Tests of <see cref="PolicyEngineOptions"/> and of <see cref="PolicyEngineOptionsValidator"/>: the defaults (a pattern of at most 256 characters, a match that is stopped after 100 milliseconds), the limits of each option, that every
/// problem is reported together with the option it names, and that no message shows a value.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PolicyEngineOptionsTests
{
	private static readonly PolicyEngineOptionsValidator _validator = new();

	private static string[] FailuresOf(ValidateOptionsResult result) => [.. result.Failures ?? []];

	/// <summary>
	/// Verifies that the options start with a pattern limit of 256 characters, a match limit of 100 milliseconds, patterns that ignore case, no rule and an allowance as the default effect, and that they are valid.
	/// </summary>
	[Fact]
	public void Defaults_AllowPatternsOf256CharactersAndStopAMatchAfter100MillisecondsAndAreValid()
	{
		// Arrange
		PolicyEngineOptions options = new();

		// Act
		ValidateOptionsResult result = _validator.Validate(name: null, options);

		// Assert
		Assert.Equal(256, options.MaxPatternLength);
		Assert.Equal(TimeSpan.FromMilliseconds(100), options.MatchTimeout);
		Assert.True(options.IgnoreCase);
		Assert.Empty(options.Rules);
		Assert.Equal(PolicyEffect.Allow, options.DefaultEffect);
		Assert.True(result.Succeeded);
	}

	/// <summary>
	/// Verifies that the default effect can be an allowance or a denial and nothing else: a request for approval or a value that is not an effect fails the validation with the fixed text of the option and not the value.
	/// </summary>
	[Fact]
	public void Validate_OfTheDefaultEffect_AcceptsAnAllowanceAndADenialOnly()
	{
		// Arrange
		PolicyEngineOptions allow = new() { DefaultEffect = PolicyEffect.Allow };
		PolicyEngineOptions deny = new() { DefaultEffect = PolicyEffect.Deny };
		PolicyEngineOptions approval = new() { DefaultEffect = PolicyEffect.RequireApproval };
		PolicyEngineOptions undefined = new() { DefaultEffect = (PolicyEffect)99 };

		// Act
		string[] accepted = [.. FailuresOf(_validator.Validate(name: null, allow)), .. FailuresOf(_validator.Validate(name: null, deny))];
		string[] approvalFailures = FailuresOf(_validator.Validate(name: null, approval));
		string[] undefinedFailures = FailuresOf(_validator.Validate(name: null, undefined));

		// Assert
		Assert.Empty(accepted);
		Assert.Equal(["DefaultEffect must be Allow or Deny."], approvalFailures);
		Assert.Equal(["DefaultEffect must be Allow or Deny."], undefinedFailures);
	}

	/// <summary>
	/// Verifies that the options are valid at the edges of their ranges: the shortest and the longest pattern limit, the shortest match limit that is above zero and the longest one.
	/// </summary>
	[Fact]
	public void Validate_AtTheLimits_ReportsNothing()
	{
		// Arrange
		PolicyEngineOptions shortest = new() { MaxPatternLength = 1, MatchTimeout = TimeSpan.FromTicks(1) };
		PolicyEngineOptions longest = new() { MaxPatternLength = 1024, MatchTimeout = TimeSpan.FromSeconds(5) };

		// Act
		string[] failures = [.. FailuresOf(_validator.Validate(name: null, shortest)), .. FailuresOf(_validator.Validate(name: null, longest))];

		// Assert
		Assert.Empty(failures);
	}

	/// <summary>
	/// Verifies that each value outside its range is reported on its own, with the option it names and the text of the rule.
	/// </summary>
	/// <param name="maxPatternLength">The pattern limit, in characters.</param>
	/// <param name="matchTimeoutMilliseconds">The match limit, in milliseconds.</param>
	/// <param name="expected">The message that is reported and nothing else.</param>
	[Theory]
	[InlineData(0, 100, "MaxPatternLength must be from 1 to 1024.")]
	[InlineData(-1, 100, "MaxPatternLength must be from 1 to 1024.")]
	[InlineData(1025, 100, "MaxPatternLength must be from 1 to 1024.")]
	[InlineData(256, 0, "MatchTimeout must be greater than zero and at most five seconds.")]
	[InlineData(256, -1, "MatchTimeout must be greater than zero and at most five seconds.")]
	[InlineData(256, 5001, "MatchTimeout must be greater than zero and at most five seconds.")]
	public void Validate_WithAValueOutOfRange_ReportsTheOption(int maxPatternLength, int matchTimeoutMilliseconds, string expected)
	{
		// Arrange
		PolicyEngineOptions options = new() { MaxPatternLength = maxPatternLength, MatchTimeout = TimeSpan.FromMilliseconds(matchTimeoutMilliseconds) };

		// Act
		ValidateOptionsResult result = _validator.Validate(name: null, options);

		// Assert
		Assert.True(result.Failed);
		Assert.Equal(expected, Assert.Single(FailuresOf(result)));
	}

	/// <summary>
	/// Verifies that every problem is reported together, each names its option, and none shows the value that was refused.
	/// </summary>
	[Fact]
	public void Validate_WithSeveralProblems_ReportsAllOfThemWithoutTheValues()
	{
		// Arrange
		PolicyEngineOptions options = new() { MaxPatternLength = 4321, MatchTimeout = TimeSpan.FromSeconds(-7) };

		// Act
		string[] failures = FailuresOf(_validator.Validate(name: null, options));

		// Assert
		Assert.Equal(2, failures.Length);
		Assert.Contains(failures, static failure => failure.StartsWith("MaxPatternLength ", StringComparison.Ordinal));
		Assert.Contains(failures, static failure => failure.StartsWith("MatchTimeout ", StringComparison.Ordinal));
		Assert.All(failures, static failure => Assert.DoesNotContain("4321", failure, StringComparison.Ordinal));
		Assert.All(failures, static failure => Assert.DoesNotContain("-7", failure, StringComparison.Ordinal));
		Assert.All(failures, static failure => Assert.DoesNotContain("00:00:07", failure, StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that an options instance that is missing is refused with a message and no exception, so the validation of the host reports it like any other problem.
	/// </summary>
	[Fact]
	public void Validate_WithoutAnOptionsInstance_Fails()
	{
		// Arrange
		PolicyEngineOptions? options = null;

		// Act
		ValidateOptionsResult result = _validator.Validate(name: null, options!);

		// Assert
		Assert.Equal("PolicyEngineOptions instance is null.", Assert.Single(FailuresOf(result)));
	}
}
