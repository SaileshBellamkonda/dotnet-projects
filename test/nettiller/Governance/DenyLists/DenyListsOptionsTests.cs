// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Governance.DenyLists;

/// <summary>
/// Tests of <see cref="DenyListsOptions"/> and of <see cref="DenyListsOptionsValidator"/>: the defaults (a pattern of at most 128 characters, a list of at most 64 patterns), the limits of each option, that every problem is reported together
/// with the option it names, and that no message shows a value.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DenyListsOptionsTests
{
	private static readonly DenyListsOptionsValidator _validator = new();

	private static string[] FailuresOf(ValidateOptionsResult result) => [.. result.Failures ?? []];

	/// <summary>
	/// Verifies that the options start with a pattern limit of 128 characters and a list limit of 64 patterns, and that they are valid.
	/// </summary>
	[Fact]
	public void Defaults_AllowPatternsOf128CharactersAndListsOf64PatternsAndAreValid()
	{
		// Arrange
		DenyListsOptions options = new();

		// Act
		ValidateOptionsResult result = _validator.Validate(name: null, options);

		// Assert
		Assert.Equal(128, options.MaxPatternLength);
		Assert.Equal(64, options.MaxPatternsPerList);
		Assert.True(result.Succeeded);
	}

	/// <summary>
	/// Verifies that the options are valid at the edges of their ranges: the smallest and the largest value of each limit.
	/// </summary>
	[Fact]
	public void Validate_AtTheLimits_ReportsNothing()
	{
		// Arrange
		DenyListsOptions smallest = new() { MaxPatternLength = 1, MaxPatternsPerList = 1 };
		DenyListsOptions largest = new() { MaxPatternLength = 1024, MaxPatternsPerList = 1024 };

		// Act
		string[] failures = [.. FailuresOf(_validator.Validate(name: null, smallest)), .. FailuresOf(_validator.Validate(name: null, largest))];

		// Assert
		Assert.Empty(failures);
	}

	/// <summary>
	/// Verifies that each value outside its range is reported on its own, with the option it names and the text of the rule.
	/// </summary>
	/// <param name="maxPatternLength">The pattern limit, in characters.</param>
	/// <param name="maxPatternsPerList">The list limit, in patterns.</param>
	/// <param name="expected">The message that is reported and nothing else.</param>
	[Theory]
	[InlineData(0, 64, "MaxPatternLength must be from 1 to 1024.")]
	[InlineData(-1, 64, "MaxPatternLength must be from 1 to 1024.")]
	[InlineData(1025, 64, "MaxPatternLength must be from 1 to 1024.")]
	[InlineData(128, 0, "MaxPatternsPerList must be from 1 to 1024.")]
	[InlineData(128, -1, "MaxPatternsPerList must be from 1 to 1024.")]
	[InlineData(128, 1025, "MaxPatternsPerList must be from 1 to 1024.")]
	public void Validate_WithAValueOutOfRange_ReportsTheOption(int maxPatternLength, int maxPatternsPerList, string expected)
	{
		// Arrange
		DenyListsOptions options = new() { MaxPatternLength = maxPatternLength, MaxPatternsPerList = maxPatternsPerList };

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
		DenyListsOptions options = new() { MaxPatternLength = 4321, MaxPatternsPerList = -7 };

		// Act
		string[] failures = FailuresOf(_validator.Validate(name: null, options));

		// Assert
		Assert.Equal(2, failures.Length);
		Assert.Contains(failures, static failure => failure.StartsWith("MaxPatternLength ", StringComparison.Ordinal));
		Assert.Contains(failures, static failure => failure.StartsWith("MaxPatternsPerList ", StringComparison.Ordinal));
		Assert.All(failures, static failure => Assert.DoesNotContain("4321", failure, StringComparison.Ordinal));
		Assert.All(failures, static failure => Assert.DoesNotContain("-7", failure, StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that an options instance that is missing is refused with a message and no exception, so the validation of the host reports it like any other problem.
	/// </summary>
	[Fact]
	public void Validate_WithoutAnOptionsInstance_Fails()
	{
		// Arrange
		DenyListsOptions? options = null;

		// Act
		ValidateOptionsResult result = _validator.Validate(name: null, options!);

		// Assert
		Assert.Equal("DenyListsOptions instance is null.", Assert.Single(FailuresOf(result)));
	}
}
