// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Internal;

/// <summary>
/// Tests of <see cref="SapGuiScriptingOptionsValidator"/>: the supported range may be narrowed but not widened, and the timing values must be consistent.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SapGuiScriptingOptionsValidatorTests
{
	private readonly SapGuiScriptingOptionsValidator _validator = new();

	/// <summary>
	/// Verifies that the default options are valid.
	/// </summary>
	[Fact]
	public void Validate_DefaultOptions_Succeeds()
	{
		// Act
		ValidateOptionsResult result = _validator.Validate(null, new SapGuiScriptingOptions());

		// Assert
		Assert.True(result.Succeeded);
	}

	/// <summary>
	/// Verifies that a range narrowed inside the validated releases is valid.
	/// </summary>
	/// <param name="minMinor">The minor number of the minimum.</param>
	/// <param name="maxMinor">The minor number of the maximum.</param>
	[Theory]
	[InlineData(10, 10)]
	[InlineData(0, 0)]
	[InlineData(0, 5)]
	public void Validate_NarrowedRange_Succeeds(int minMinor, int maxMinor)
	{
		// Arrange
		SapGuiScriptingOptions options = new() { SupportedVersions = new SapGuiVersionRange(new SapGuiVersion(8, minMinor), new SapGuiVersion(8, maxMinor)) };

		// Act
		ValidateOptionsResult result = _validator.Validate(null, options);

		// Assert
		Assert.True(result.Succeeded);
	}

	/// <summary>
	/// Verifies that a range wider than the validated releases fails.
	/// </summary>
	/// <param name="minMajor">The major number of the minimum.</param>
	/// <param name="minMinor">The minor number of the minimum.</param>
	/// <param name="maxMajor">The major number of the maximum.</param>
	/// <param name="maxMinor">The minor number of the maximum.</param>
	[Theory]
	[InlineData(8, 0, 8, 20)]
	[InlineData(7, 70, 8, 10)]
	[InlineData(7, 70, 9, 0)]
	[InlineData(9, 0, 9, 10)]
	public void Validate_RangeWiderThanValidated_Fails(int minMajor, int minMinor, int maxMajor, int maxMinor)
	{
		// Arrange
		SapGuiScriptingOptions options = new() { SupportedVersions = new SapGuiVersionRange(new SapGuiVersion(minMajor, minMinor), new SapGuiVersion(maxMajor, maxMinor)) };

		// Act
		ValidateOptionsResult result = _validator.Validate(null, options);

		// Assert
		Assert.True(result.Failed);
		Assert.Contains("SupportedVersions", result.FailureMessage, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a range whose minimum exceeds its maximum fails.
	/// </summary>
	[Fact]
	public void Validate_InvertedRange_Fails()
	{
		// Arrange
		SapGuiScriptingOptions options = new() { SupportedVersions = new SapGuiVersionRange(new SapGuiVersion(8, 10), new SapGuiVersion(8, 0)) };

		// Act
		ValidateOptionsResult result = _validator.Validate(null, options);

		// Assert
		Assert.True(result.Failed);
		Assert.Contains("exceeds", result.FailureMessage, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a timeout or poll interval that is not positive fails.
	/// </summary>
	/// <param name="timeoutSeconds">The default timeout in seconds.</param>
	/// <param name="pollMilliseconds">The poll interval in milliseconds.</param>
	/// <param name="expected">The text that the failure names.</param>
	[Theory]
	[InlineData(0, 200, "DefaultTimeout")]
	[InlineData(-1, 200, "DefaultTimeout")]
	[InlineData(30, 0, "PollInterval")]
	[InlineData(30, -5, "PollInterval")]
	public void Validate_NonPositiveTiming_Fails(int timeoutSeconds, int pollMilliseconds, string expected)
	{
		// Arrange
		SapGuiScriptingOptions options = new() { DefaultTimeout = TimeSpan.FromSeconds(timeoutSeconds), PollInterval = TimeSpan.FromMilliseconds(pollMilliseconds) };

		// Act
		ValidateOptionsResult result = _validator.Validate(null, options);

		// Assert
		Assert.True(result.Failed);
		Assert.Contains(expected, result.FailureMessage, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a poll interval longer than the default timeout fails.
	/// </summary>
	[Fact]
	public void Validate_PollIntervalAboveTimeout_Fails()
	{
		// Arrange
		SapGuiScriptingOptions options = new() { DefaultTimeout = TimeSpan.FromSeconds(1), PollInterval = TimeSpan.FromSeconds(2) };

		// Act
		ValidateOptionsResult result = _validator.Validate(null, options);

		// Assert
		Assert.True(result.Failed);
		Assert.Contains("PollInterval", result.FailureMessage, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies the bounds of the retry count: 0 and 100 are valid, -1 and 101 are not.
	/// </summary>
	/// <param name="retries">The retry count.</param>
	/// <param name="valid">Whether the count is valid.</param>
	[Theory]
	[InlineData(0, true)]
	[InlineData(5, true)]
	[InlineData(100, true)]
	[InlineData(-1, false)]
	[InlineData(101, false)]
	public void Validate_RetryCountBounds_AreEnforced(int retries, bool valid)
	{
		// Arrange
		SapGuiScriptingOptions options = new() { CallRejectedRetryCount = retries };

		// Act
		ValidateOptionsResult result = _validator.Validate(null, options);

		// Assert
		Assert.Equal(valid, result.Succeeded);
	}

	/// <summary>
	/// Verifies that every problem is reported, not only the first.
	/// </summary>
	[Fact]
	public void Validate_SeveralProblems_ReportsAll()
	{
		// Arrange
		SapGuiScriptingOptions options = new()
		{
			SupportedVersions = new SapGuiVersionRange(new SapGuiVersion(8, 0), new SapGuiVersion(9, 0)),
			PollInterval = TimeSpan.Zero,
			CallRejectedRetryCount = 500,
		};

		// Act
		ValidateOptionsResult result = _validator.Validate(null, options);

		// Assert
		Assert.Equal(3, result.Failures!.Count());
	}

	/// <summary>
	/// Verifies that a <see langword="null"/> options instance fails instead of throwing.
	/// </summary>
	[Fact]
	public void Validate_NullOptions_Fails()
	{
		// Act
		ValidateOptionsResult result = _validator.Validate(null, null!);

		// Assert
		Assert.True(result.Failed);
	}
}
