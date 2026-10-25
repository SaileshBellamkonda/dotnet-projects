// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.DTFx.Activities.Internal;

namespace GoldBull.NetTiller.DTFx.Activities;

/// <summary>
/// Unit tests for <see cref="NetTillerPatterns"/>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerPatternsTests
{
	#region IsMatch

	/// <summary>
	/// Verifies that patterns are evaluated per line, case-sensitively.
	/// </summary>
	[Theory]
	[InlineData("^% Invalid", "ok\n% Invalid input\nok", true)]
	[InlineData("^% invalid", "% Invalid input", false)]
	[InlineData("description uplink", "interface Gi0/1\n description uplink", true)]
	[InlineData("^description", "interface Gi0/1\n description uplink", false)]
	public void IsMatch_EvaluatesMultilineCaseSensitive(string pattern, string input, bool expected)
	{
		// Act and Assert
		Assert.Equal(expected, NetTillerPatterns.IsMatch(pattern, input, "error"));
	}

	/// <summary>
	/// Verifies that an invalid pattern is reported as unsupported, naming the pattern kind.
	/// </summary>
	[Fact]
	public void IsMatch_InvalidPattern_FailsUnsupported()
	{
		// Act
		DurableTaskFailureException failure = Assert.Throws<DurableTaskFailureException>(() => NetTillerPatterns.IsMatch("(", "x", "guard skip"));

		// Assert
		Assert.Equal("[NT:Unsupported] The guard skip pattern is not a valid regular expression.", failure.Message);
	}

	/// <summary>
	/// Verifies that a pattern that is too expensive for the output is reported as unsupported, not as a retriable timeout,
	/// since a retry would repeat the same pathological match.
	/// </summary>
	[Fact]
	public void IsMatch_CatastrophicPattern_FailsUnsupportedNotTimeout()
	{
		// Arrange
		string input = new string('a', 60) + "b";

		// Act
		DurableTaskFailureException failure = Assert.Throws<DurableTaskFailureException>(() => NetTillerPatterns.IsMatch("^(a+)+$", input, "error", TimeSpan.FromMilliseconds(5)));

		// Assert
		Assert.Equal("[NT:Unsupported] The error pattern took too long to evaluate against the output.", failure.Message);
		Assert.True(NetTillerFailure.IsNonRetriable(failure));
	}

	/// <summary>
	/// Verifies the argument guards.
	/// </summary>
	[Fact]
	public void IsMatch_NullArguments_Throw()
	{
		// Act and Assert
		Assert.Throws<ArgumentNullException>(() => NetTillerPatterns.IsMatch(null!, "x", "error"));
		Assert.Throws<ArgumentNullException>(() => NetTillerPatterns.IsMatch("x", null!, "error"));
	}

	#endregion

	#region TimedOutOnRequestPattern

	private static RegexMatchTimeoutException Timeout(string pattern) => new("S3cr3t input", pattern, TimeSpan.FromSeconds(5));

	/// <summary>
	/// Verifies which match timeouts count as the request's own: the pattern that ran is exactly one of the request's patterns, or one of them with the
	/// <c>.*$</c> Core appends to strip the command echo. A timeout of any other pattern is not the request's doing.
	/// </summary>
	/// <param name="evaluated">The pattern the timeout exception names.</param>
	/// <param name="expect">The request's expect pattern.</param>
	/// <param name="error">The request's error pattern.</param>
	/// <param name="expected">Whether the timeout is the request's own.</param>
	[Theory]
	[InlineData("(a+)+$", "(a+)+$", null, true)]
	[InlineData("(a+)+$.*$", "(a+)+$", null, true)]
	[InlineData("^ERR", null, "^ERR", true)]
	[InlineData("^ERR", "(a+)+$", "^ERR", true)]
	[InlineData("(a+)+$", "(a+)+", null, false)]
	[InlineData("some-driver-pattern.*", "(a+)+$", "^ERR", false)]
	[InlineData("r1\\#", null, null, false)]
	[InlineData("", "", "", false)]
	[InlineData("(a+)+$", "", null, false)]
	public void TimedOutOnRequestPattern_ComparesTheEvaluatedPatternWithTheRequestsPatterns(string evaluated, string? expect, string? error, bool expected)
	{
		// Arrange
		DeviceReadException wrapped = new("Regular expression evaluation timed out.", Timeout(evaluated));

		// Act and Assert
		Assert.Equal(expected, NetTillerPatterns.TimedOutOnRequestPattern(wrapped, expect, error));
		Assert.Equal(expected, NetTillerPatterns.TimedOutOnRequestPattern(Timeout(evaluated), expect, error));
	}

	/// <summary>
	/// Verifies that only a regular expression timeout can be the request's: a read timeout (even one that wraps a regular expression timeout), a plain read
	/// failure, and any other exception are not, whatever the request's patterns are.
	/// </summary>
	[Fact]
	public void TimedOutOnRequestPattern_ForOtherFailures_IsFalse()
	{
		// Act and Assert
		Assert.False(NetTillerPatterns.TimedOutOnRequestPattern(new DeviceReadTimeoutException("x", Timeout("^ERR")), "^ERR"));
		Assert.False(NetTillerPatterns.TimedOutOnRequestPattern(new DeviceReadException("channel closed"), "^ERR"));
		Assert.False(NetTillerPatterns.TimedOutOnRequestPattern(new DeviceReadException("x", new IOException("^ERR")), "^ERR"));
		Assert.False(NetTillerPatterns.TimedOutOnRequestPattern(new InvalidOperationException("^ERR"), "^ERR"));
		Assert.False(NetTillerPatterns.TimedOutOnRequestPattern(new DeviceConfigException("x"), "^ERR"));
	}

	/// <summary>
	/// Verifies the argument guard.
	/// </summary>
	[Fact]
	public void TimedOutOnRequestPattern_NullException_Throws()
	{
		// Act and Assert
		Assert.Throws<ArgumentNullException>(() => NetTillerPatterns.TimedOutOnRequestPattern(null!, "^ERR"));
	}

	#endregion
}
