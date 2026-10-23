// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Engine;

/// <summary>
/// Tests of the pattern cache of a session: one expression per pattern and option set, expressions built elsewhere and added, and the fixed message of a pattern that is not valid.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PatternCacheTests
{
	/// <summary>
	/// Verifies that the same pattern with the same options is built once per cache.
	/// </summary>
	[Fact]
	public void Get_ForTheSamePatternAndOptions_ReturnsTheSameInstance()
	{
		// Arrange
		PatternCache cache = new();

		// Act
		Regex first = cache.Get("router#", RegexOptions.IgnoreCase);
		Regex second = cache.Get("router#", RegexOptions.IgnoreCase);

		// Assert
		Assert.Same(first, second);
	}

	/// <summary>
	/// Verifies that an expression that was added is the one the cache hands out afterwards, also when the options differ only in the flags the cache removes (compiled, linear-time) or adds (culture-invariant).
	/// </summary>
	[Fact]
	public void Add_MakesGetReturnTheAddedExpression()
	{
		// Arrange
		PatternCache cache = new();
		Regex built = PatternCache.Build("router#", RegexOptions.IgnoreCase);

		// Act
		cache.Add("router#", RegexOptions.IgnoreCase, built);

		// Assert
		Assert.Same(built, cache.Get("router#", RegexOptions.IgnoreCase));
		Assert.Same(built, cache.Get("router#", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant));
	}

	/// <summary>
	/// Verifies that a built expression behaves as the cache builds it: linear-time, case-insensitive on request and with a match timeout.
	/// </summary>
	[Fact]
	public void Build_MakesTheExpressionTheCacheWouldBuild()
	{
		// Arrange

		// Act
		Regex built = PatternCache.Build("Router#", RegexOptions.IgnoreCase);

		// Assert
		Assert.Matches(built, "router#");
		Assert.True(built.Options.HasFlag(RegexOptions.NonBacktracking));
		Assert.NotEqual(Timeout.InfiniteTimeSpan, built.MatchTimeout);
	}

	/// <summary>
	/// Verifies that a pattern that is not a regular expression ends in a read exception whose message does not quote it.
	/// </summary>
	[Fact]
	public void Build_WithAnInvalidPattern_ThrowsAReadExceptionThatDoesNotQuoteIt()
	{
		// Arrange
		const string pattern = "secret(unclosed";

		// Act
		DeviceReadException failure = Assert.Throws<DeviceReadException>(() => PatternCache.Build(pattern, RegexOptions.None));

		// Assert
		Assert.DoesNotContain("secret", failure.Message, StringComparison.Ordinal);
	}
}
