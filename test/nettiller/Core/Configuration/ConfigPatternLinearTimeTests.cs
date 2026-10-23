// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Configuration;

/// <summary>
/// Tests that the caller-supplied line patterns of <see cref="ConfigNormalizer"/> and <see cref="ConfigDiff"/> are built for the linear-time engine first, so a pattern that backtracks catastrophically on the
/// other engine completes with a normal result, and that a pattern only the backtracking engine can run keeps its match timeout.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConfigPatternLinearTimeTests
{
	private const string CATASTROPHIC_PATTERN = "^(a+)+$";

	private const string BACKTRACKING_ONLY_PATTERN = "^(?=a)(a+)+$";

	/// <summary>
	/// Verifies that a long line that the catastrophic pattern does not match is kept, and that a long line it matches is dropped, in about the time a linear scan takes.
	/// </summary>
	[Fact]
	public void Normalize_WithCatastrophicPatternOnLongLines_KeepsTheOneThatDoesNotMatchAndDropsTheOneThatDoes()
	{
		// Arrange
		ConfigNormalizerOptions options = new();
		options.AdditionalPatterns.Add(CATASTROPHIC_PATTERN);
		ConfigNormalizer normalizer = new(options);
		string kept = new string('a', 20_000) + "!";
		string dropped = new string('a', 20_000);

		// Act
		string result = normalizer.Normalize(kept + "\n" + dropped);

		// Assert
		Assert.Equal(kept, result);
	}

	/// <summary>
	/// Verifies that the same catastrophic pattern given for one device type completes, and that <see cref="ConfigNormalizer.IsVolatileLine"/> answers for it.
	/// </summary>
	[Fact]
	public void IsVolatileLine_WithCatastrophicPatternForADeviceType_AnswersWithoutTimeout()
	{
		// Arrange
		ConfigNormalizerOptions options = new() { UseBuiltInPatterns = false };
		options.AdditionalPatternsByDeviceType["linux"] = [CATASTROPHIC_PATTERN];
		ConfigNormalizer normalizer = new(options);
		string matching = new string('a', 60);
		string other = matching + "!";

		// Act
		bool matchingIsVolatile = normalizer.IsVolatileLine(matching, "linux");
		bool otherIsVolatile = normalizer.IsVolatileLine(other, "linux");

		// Assert
		Assert.True(matchingIsVolatile);
		Assert.False(otherIsVolatile);
	}

	/// <summary>
	/// Verifies that patterns the two engines read alike (anchors, alternation, character classes, inline options) select the same lines as they did on the backtracking engine.
	/// </summary>
	/// <param name="pattern">The additional pattern.</param>
	/// <param name="line">A line.</param>
	/// <param name="expected">Whether the line is dropped.</param>
	[Theory]
	[InlineData("^! Last configuration change", "! Last configuration change at 10:00", true)]
	[InlineData("^! Last configuration change", "interface Gi0/1 ! Last configuration change", false)]
	[InlineData("uptime|clock", "ntp clock-period 1", true)]
	[InlineData("(?i)^TIME:", "time: 10:00", true)]
	[InlineData("[0-9]+ bytes$", "total 1024 bytes", true)]
	[InlineData("[0-9]+ bytes$", "1024 bytes free", false)]
	[InlineData("^(?<name>host)name \\w+$", "hostname r1", true)]
	public void IsVolatileLine_WithAnAdditionalPattern_SelectsTheSameLinesAsBefore(string pattern, string line, bool expected)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(pattern);
		ArgumentNullException.ThrowIfNull(line);
		ConfigNormalizerOptions options = new() { UseBuiltInPatterns = false };
		options.AdditionalPatterns.Add(pattern);
		ConfigNormalizer normalizer = new(options);

		// Act
		bool dropped = normalizer.IsVolatileLine(line);

		// Assert
		Assert.Equal(expected, dropped);
	}

	/// <summary>
	/// Verifies that a pattern that is not valid is still an argument error at construction whose cause is the parser error, whichever engine would have run it.
	/// </summary>
	[Fact]
	public void Constructor_WithInvalidAdditionalPattern_ThrowsAnArgumentExceptionThatChainsTheParserError()
	{
		// Arrange
		ConfigNormalizerOptions options = new();
		options.AdditionalPatternsByDeviceType["linux"] = ["(unclosed"];

		// Act
		ArgumentException exception = Assert.Throws<ArgumentException>(() => new ConfigNormalizer(options));

		// Assert
		Assert.Contains("A normalizer pattern is not a valid regular expression.", exception.Message, StringComparison.Ordinal);
		Assert.IsAssignableFrom<ArgumentException>(exception.InnerException);
	}

	/// <summary>
	/// Verifies that an ignore pattern that backtracks catastrophically on a backtracking engine completes with a normal result.
	/// </summary>
	[Fact]
	public void Compare_WithCatastrophicIgnorePattern_CompletesInLinearTime()
	{
		// Arrange
		string noisy = new string('a', 60) + "!";
		string ignored = new string('a', 60);
		ConfigDiffOptions options = new() { IgnorePatterns = [CATASTROPHIC_PATTERN] };

		// Act
		ConfigDiffResult result = ConfigDiff.Compare("hostname r1\n" + ignored + "\n" + noisy + "\n", "hostname r1\n" + noisy + "\n", options);

		// Assert
		Assert.True(result.AreEqual);
	}

	/// <summary>
	/// Verifies that an ignore pattern only the backtracking engine can run still ends in the documented timeout instead of hanging.
	/// </summary>
	[Fact]
	public void Compare_WithCatastrophicIgnorePatternThatNeedsBacktracking_ThrowsTimeoutInsteadOfHanging()
	{
		// Arrange
		string hostile = new string('a', 60) + "!";
		ConfigDiffOptions options = new() { IgnorePatterns = [BACKTRACKING_ONLY_PATTERN] };

		// Act & Assert
		Assert.Throws<RegexMatchTimeoutException>(() => ConfigDiff.Compare(hostile, "x", options));
	}
}
