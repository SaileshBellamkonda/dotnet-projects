// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.TextExtract.Support;
using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.Semantics;

/// <summary>
/// Tests of how a rule's pattern is matched against a line (sections 4.1 to 4.4): the implicit start anchor, the line being matched alone,
/// the fixed regular-expression options and the captures coming from the backtracking engine. Includes the vector D.14 of Appendix D.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Usage", "xUnit1051:Calls to methods which accept CancellationToken should use TestContext.Current.CancellationToken", Justification = "The extraction under test is synchronous CPU-bound work that observes its token only every 64 lines; the tests of cancellation pass tokens of their own.")]
public sealed class PatternMatchTests
{
	/// <summary>D.14: a pattern matches from the start of the line and each alternative of a top-level alternation is anchored.</summary>
	[Fact]
	public void Extract_D14_TopLevelAlternation_EachAlternativeIsAnchoredAtTheLineStart()
	{
		AssertVector(
			"""
			textextract 1

			field W  `\w+`

			state Start
					match `a|b{{W}}`
			""",
			"""
			ax
			zb1
			b1
			zzz
			""",
			"""
			{"W": "1"}
			""",
			Stats(4, 2, 2, 1, 0));
	}

	/// <summary>A pattern does not search later in the line: text before the match position defeats it.</summary>
	[Fact]
	public void Extract_PatternWithTextBeforeIt_DoesNotMatch()
	{
		AssertVector(
			"""
			textextract 1

			field V  `\d+`

			state Start
					match `Version\s+{{V}}`
			""",
			"""
			Router Version 12
			Version 15
					Version 16
			""",
			"""
			{"V": "15"}
			""",
			Stats(3, 2, 1, 1, 0));
	}

	/// <summary>The end of the line is not tied: text after the match is ignored unless the pattern says <c>$</c>.</summary>
	[Fact]
	public void Extract_PatternWithoutEndAnchor_IgnoresTrailingText()
	{
		AssertVector(
			"""
			textextract 1

			field V  `\d+`

			state Start
					match `v{{V}}` then emit
					match `w{{V}}$` then emit
			""",
			"""
			v1 trailing
			w2
			w3 trailing
			""",
			"""
			{"V": "1"}
			{"V": "2"}
			""",
			Stats(3, 1, 2, 2, 0));
	}

	/// <summary>A leading <c>^</c> is harmless and means the same as the implicit anchor.</summary>
	[Fact]
	public void Extract_PatternWithLeadingCaret_BehavesLikeThePatternWithout()
	{
		AssertVector(
			"""
			textextract 1

			field V  `\d+`

			state Start
					match `^v{{V}}` then emit
			""",
			"""
			v1
			xv2
			""",
			"""
			{"V": "1"}
			""",
			Stats(2, 1, 1, 1, 0));
	}

	/// <summary>A rule with an empty pattern matches every line, an empty one included.</summary>
	[Fact]
	public void Extract_EmptyPattern_MatchesEveryLineEvenAnEmptyOne()
	{
		// Arrange
		TextExtractTemplate template = Compile(
			"""
			textextract 1

			field A  `\S+`

			state Start
					match `a\s+{{A}}`
					match ``
			""");

		// Act
		ExtractResult result = template.Extract("a 1\nzzz\n\n");

		// Assert
		Assert.Equal(["""{"A": "1"}"""], Render(result));
		Assert.Equal(Stats(3, 0, 3, 1, 0), result.Statistics);
	}

	/// <summary>A pattern that can match the empty text matches every line (it is anchored at the start only).</summary>
	[Fact]
	public void Extract_PatternMatchingTheEmptyString_MatchesEveryLine()
	{
		// Arrange
		TextExtractTemplate template = Compile(
			"""
			textextract 1

			field A  `\d*`

			state Start
					match `x*{{A}}`
			""");

		// Act
		ExtractResult result = template.Extract("abc\n\n");

		// Assert
		Assert.Equal(2, result.Statistics.RuleMatches);
		Assert.Equal(0, result.Statistics.LinesUnmatched);
	}

	/// <summary>Matching is case-sensitive by default and the inline option <c>(?i)</c> written in a pattern is honoured.</summary>
	[Fact]
	public void Extract_InlineIgnoreCase_IsHonouredAndTheDefaultIsCaseSensitive()
	{
		AssertVector(
			"""
			textextract 1

			field A  `\d`

			state Start
					match `abc{{A}}` then emit
					match `(?i)xyz{{A}}` then emit
			""",
			"""
			abc1
			ABC2
			xyz3
			XYZ4
			""",
			"""
			{"A": "1"}
			{"A": "3"}
			{"A": "4"}
			""",
			Stats(4, 1, 3, 3, 0));
	}

	/// <summary>The matcher is given exactly the characters of the line: a negative look-behind for a line feed succeeds at the start of every line.</summary>
	[Fact]
	public void Extract_NegativeLookBehindForLineFeed_SucceedsAtTheStartOfEveryLine()
	{
		AssertVector(
			"""
			textextract 1

			field F  `\d`

			state Start
					match `(?<!\n)y{{F}}` then emit
			""",
			"""
			y1
			y2
			""",
			"""
			{"F": "1"}
			{"F": "2"}
			""",
			Stats(2, 0, 2, 2, 0));
	}

	/// <summary>A look-behind cannot see the previous line or the terminator: a positive look-behind for a line feed never succeeds.</summary>
	[Fact]
	public void Extract_PositiveLookBehindForLineFeed_NeverSucceeds()
	{
		AssertVector(
			"""
			textextract 1

			field F  `\d`

			state Start
					match `x`
					match `(?<=\n)y{{F}}` then emit
			""",
			"""
			x
			y1
			y2
			""",
			string.Empty,
			Stats(3, 2, 1, 0, 0));
	}

	/// <summary>A look-ahead cannot see the terminator or the next line: <c>(?!\n)</c> succeeds and <c>(?=\n)</c> fails at the end of every line.</summary>
	[Fact]
	public void Extract_LookAheadAtTheEndOfTheLine_SeesNoTerminator()
	{
		AssertVector(
			"""
			textextract 1

			field F  `\d`

			state Start
					match `a{{F}}(?=\n)` then emit
					match `b{{F}}(?!\n)` then emit
			""",
			"""
			a1
			b2
			""",
			"""
			{"F": "2"}
			""",
			Stats(2, 1, 1, 1, 0));
	}

	/// <summary><c>$</c> means the end of the line for a single line.</summary>
	[Fact]
	public void Extract_DollarAnchor_MeansTheEndOfTheLine()
	{
		AssertVector(
			"""
			textextract 1

			field F  `\S+`

			state Start
					match `{{F}}$` then emit
			""",
			"""
			abc
			abc def
			""",
			"""
			{"F": "abc"}
			""",
			Stats(2, 1, 1, 1, 0));
	}

	/// <summary>The first alternative of an alternation is preferred, as in the backtracking engine, even when a later one is longer.</summary>
	[Fact]
	public void Extract_AlternationInFragment_PrefersTheFirstAlternative()
	{
		AssertVector(
			"""
			textextract 1

			field A  `a|ab`

			state Start
					match `{{A}}` then emit
			""",
			"""
			ab
			""",
			"""
			{"A": "a"}
			""",
			Stats(1, 0, 1, 1, 0));
	}

	/// <summary>The alternative that lets the rest of the rule match is taken when the first one does not.</summary>
	[Fact]
	public void Extract_AlternationInFragment_FallsBackToTheLaterAlternativeWhenNeeded()
	{
		AssertVector(
			"""
			textextract 1

			field A  `a|ab`

			state Start
					match `{{A}}c` then emit
			""",
			"""
			abc
			""",
			"""
			{"A": "ab"}
			""",
			Stats(1, 0, 1, 1, 0));
	}

	/// <summary>A lazy quantifier written in a field fragment is lazy: the captures follow backtracking semantics.</summary>
	[Fact]
	public void Extract_LazyFragmentFollowedByGreedyTail_CapturesTheShortestText()
	{
		AssertVector(
			"""
			textextract 1

			field N  `\d+?`

			state Start
					match `x{{N}}\d*` then emit
			""",
			"""
			x123
			""",
			"""
			{"N": "1"}
			""",
			Stats(1, 0, 1, 1, 0));
	}

	/// <summary>A greedy quantifier takes as much as the rest of the rule allows.</summary>
	[Fact]
	public void Extract_GreedyFragmentFollowedByTail_CapturesTheLongestText()
	{
		AssertVector(
			"""
			textextract 1

			field N  `\d+`

			state Start
					match `x{{N}}\d*` then emit
			""",
			"""
			x123
			""",
			"""
			{"N": "123"}
			""",
			Stats(1, 0, 1, 1, 0));
	}

	/// <summary>A lazy rule capture followed by optional trailing text takes the shortest text that lets the rule match.</summary>
	[Fact]
	public void Extract_LazyCaptureWithOptionalTrailingText_FollowsBacktrackingSemantics()
	{
		AssertVector(
			"""
			textextract 1

			field NAME  `\S+?`

			state Start
					match `{{NAME}}(/\d+)?\s*$` then emit
			""",
			"""
			10.192.0.129/27
			RTR2
			""",
			"""
			{"NAME": "10.192.0.129"}
			{"NAME": "RTR2"}
			""",
			Stats(2, 0, 2, 2, 0));
	}

	/// <summary>The character classes <c>\d</c> and <c>\w</c> have the Unicode-aware meaning of the platform.</summary>
	[Fact]
	public void Extract_UnicodeDigitsAndLetters_MatchTheShorthandClasses()
	{
		// Arrange
		TextExtractTemplate template = Compile(
			"""
			textextract 1

			field N  `\d+`
			field W  `\w+`

			state Start
					match `n{{N}}` then emit
					match `w{{W}}` then emit
			""");

		// Act
		ExtractResult result = template.Extract("n٣٤\nwété\n");

		// Assert
		Assert.Equal(2, result.Records.Count);
		Assert.Equal("٣٤", result.Records[0]["N"].Text);
		Assert.Equal("été", result.Records[1]["W"].Text);
	}

	/// <summary>The dot matches one UTF-16 code unit, so a character outside the BMP is two matches of the dot.</summary>
	[Fact]
	public void Extract_DotOnACharacterOutsideTheBmp_MatchesOneUtf16Unit()
	{
		// Arrange
		TextExtractTemplate template = Compile(
			"""
			textextract 1

			field C  `.`
			field D  `..`

			state Start
					match `c{{C}}` then emit
					match `d{{D}}` then emit
			""");
		string face = char.ConvertFromUtf32(0x1F600);

		// Act
		ExtractResult result = template.Extract("c" + face + "\nd" + face + "\n");

		// Assert
		Assert.Equal(2, result.Records.Count);
		Assert.Equal(1, result.Records[0]["C"].Text.Length);
		Assert.Equal(face[0].ToString(), result.Records[0]["C"].Text);
		Assert.Equal(face, result.Records[1]["D"].Text);
	}

	/// <summary>NUL and other control characters in the input are ordinary characters.</summary>
	[Fact]
	public void Extract_ControlCharactersInTheInput_AreOrdinaryCharacters()
	{
		// Arrange
		TextExtractTemplate template = Compile(
			"""
			textextract 1

			field L  `.*`

			state Start
					match `{{L}}` then emit
			""");

		// Act
		ExtractResult result = template.Extract("a\0b\u0001c\u007F\n");

		// Assert
		Assert.Equal("a\0b\u0001c\u007F", Assert.Single(result.Records)["L"].Text);
	}

	/// <summary>The rules do not depend on the current culture: a case-insensitive match works for the dotless and dotted I under a Turkish culture.</summary>
	[Fact]
	public void Extract_InlineIgnoreCaseUnderTurkishCulture_StillMatchesInvariantly()
	{
		// Arrange
		TextExtractTemplate template = Compile(
			"""
			textextract 1

			field A  `\d`

			state Start
					match `(?i)title{{A}}` then emit
			""");
		CultureInfo original = CultureInfo.CurrentCulture;
		CultureInfo originalUi = CultureInfo.CurrentUICulture;
		try
		{
			CultureInfo turkish;
			try
			{
				turkish = CultureInfo.GetCultureInfo("tr-TR");
			}
			catch (CultureNotFoundException)
			{
				turkish = CultureInfo.InvariantCulture;
			}

			CultureInfo.CurrentCulture = turkish;
			CultureInfo.CurrentUICulture = turkish;

			// Act
			ExtractResult result = template.Extract("TITLE1\ntitle2\n");

			// Assert
			Assert.Equal(["""{"A": "1"}""", """{"A": "2"}"""], Render(result));
		}
		finally
		{
			CultureInfo.CurrentCulture = original;
			CultureInfo.CurrentUICulture = originalUi;
		}
	}

	/// <summary>A repeated group may hold a reference together with text after it: the last iteration decides the capture.</summary>
	[Fact]
	public void Extract_ReferenceInRepeatedGroupWithTail_CapturesTheLastIteration()
	{
		AssertVector(
			"""
			textextract 1

			field D  `\d`

			state Start
					match `(?:{{D}},)+end` then emit
			""",
			"""
			1,2,3,end
			""",
			"""
			{"D": "3"}
			""",
			Stats(1, 0, 1, 1, 0));
	}
}
