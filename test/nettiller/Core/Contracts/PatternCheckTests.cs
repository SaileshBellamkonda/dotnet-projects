// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Engine;

namespace GoldBull.NetTiller.Core.Contracts;

/// <summary>
/// Tests of <see cref="PatternCheck"/>: why a pattern held as text is unusable, and what counts as anchored.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PatternCheckTests
{
	/// <summary>
	/// Verifies that a usable pattern has no problem.
	/// </summary>
	[Fact]
	public void Problem_WithAUsablePattern_ReturnsNull()
	{
		// Act / Assert
		Assert.Null(PatternCheck.Problem(@"#[ \t]*\z", RegexOptions.None));
	}

	/// <summary>
	/// Verifies the reasons a pattern is refused: empty, not a regular expression, unsupported with its options, matching the empty string.
	/// </summary>
	[Theory]
	[InlineData(null, RegexOptions.None, "must not be empty")]
	[InlineData("", RegexOptions.None, "must not be empty")]
	[InlineData("(", RegexOptions.None, "is not a valid regular expression")]
	[InlineData("(?=a)b", RegexOptions.NonBacktracking, "uses a construct that its options do not support")]
	[InlineData("x*", RegexOptions.None, "matches the empty string, so it would match every text")]
	[InlineData(@"\z", RegexOptions.None, "matches the empty string, so it would match every text")]
	public void Problem_WithAnUnusablePattern_ReturnsAFixedReason(string? pattern, RegexOptions options, string reason)
	{
		// Act / Assert
		Assert.Equal(reason, PatternCheck.Problem(pattern, options));
	}

	/// <summary>
	/// Verifies that the reason never quotes the pattern, because a pattern can hold text that must not reach a log.
	/// </summary>
	[Fact]
	public void Problem_NeverQuotesThePattern()
	{
		// Act
		string? reason = PatternCheck.Problem("secret-marker-7c1(", RegexOptions.None);

		// Assert
		Assert.NotNull(reason);
		Assert.DoesNotContain("secret-marker-7c1", reason, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a pattern that matches the empty string is accepted when the caller says it may.
	/// </summary>
	[Fact]
	public void Problem_WhenAnEmptyMatchIsAllowed_AcceptsIt()
	{
		// Act / Assert
		Assert.Null(PatternCheck.Problem("x*", RegexOptions.None, mayMatchEmpty: true));
	}

	/// <summary>
	/// Verifies which patterns count as anchored to the end of a line or of the text: <c>$</c> and <c>\z</c> or <c>\Z</c> outside a character class, and not an escaped dollar.
	/// </summary>
	[Theory]
	[InlineData(@"ssword[^\r\n]*:[ \t]*$", true)]
	[InlineData(@"(?m:ssword[^\r\n]*:[ \t]*$)", true)]
	[InlineData(@"ssword[ \t]*:[ \t]*\z", true)]
	[InlineData(@"ssword[ \t]*:[ \t]*\Z", true)]
	[InlineData("ssword", false)]
	[InlineData(@"ssword:", false)]
	[InlineData(@"price\$", false)]
	[InlineData(@"[$]ssword", false)]
	[InlineData(@"[\]$]ssword", false)]
	[InlineData(@"\\$", true)]
	public void IsEndAnchored_ClassifiesPatterns(string pattern, bool anchored)
	{
		// Act / Assert
		Assert.Equal(anchored, PatternCheck.IsEndAnchored(pattern));
	}
}
