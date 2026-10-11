// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.Linting;

/// <summary>
/// Tests of <see cref="BacktrackingAnalyzer"/> where the table of <c>TX0604</c> leaves a case open: how two alternatives are compared,
/// where the check looks and where it does not, and its bounds.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class BacktrackingAnalyzerTests
{
	// An element that must match: with it after a pattern, the match can fail, so the engine can have to give back what a group matched.
	private const string FAILING_TAIL = "!";

	/// <summary>Patterns, and the shape that the analyzer reports for them once an element that can fail follows them.</summary>
	public static TheoryData<string, string> Risks => new()
	{
		{ @"\A(?:(a+)+)", nameof(BacktrackingRisk.NestedRepetition) },
		{ @"(?:b+(a+)+)", nameof(BacktrackingRisk.NestedRepetition) },
		{ @"(?:(?:a+)+)", nameof(BacktrackingRisk.NestedRepetition) },
		{ @"((?:a+)b?)+", nameof(BacktrackingRisk.NestedRepetition) },
		{ @"(x(?:a+)?)+", nameof(BacktrackingRisk.None) },
		{ @"(a|aa)+", nameof(BacktrackingRisk.OverlappingAlternatives) },
		{ @"(aa|a)+", nameof(BacktrackingRisk.OverlappingAlternatives) },
		{ @"(a|ab?)+", nameof(BacktrackingRisk.OverlappingAlternatives) },
		{ @"(^a|a)+", nameof(BacktrackingRisk.OverlappingAlternatives) },
		{ @"((a|aa)b?)", nameof(BacktrackingRisk.None) },
		{ @"(?:x(a|aa))+", nameof(BacktrackingRisk.None) },
		{ @"(?:(a|aa)b)+", nameof(BacktrackingRisk.None) },
		{ @"(?:(a|aa)\w)+", nameof(BacktrackingRisk.OverlappingAlternatives) },
		{ @"((a)|a)+", nameof(BacktrackingRisk.None) },
		{ @"(a|b)+", nameof(BacktrackingRisk.None) },
		{ @"(a|bc|d)*", nameof(BacktrackingRisk.None) },
		{ @"(ab|ac)+", nameof(BacktrackingRisk.None) },
		{ @"(a{2}|a{3})+", nameof(BacktrackingRisk.OverlappingAlternatives) },
		{ @"a+a+", nameof(BacktrackingRisk.None) },
		{ @".*\s+", nameof(BacktrackingRisk.None) },
		{ @"(?>(a+)+)", nameof(BacktrackingRisk.None) },
		{ @"(?=(a+)+)", nameof(BacktrackingRisk.None) },
		{ @"(a+){1,5}", nameof(BacktrackingRisk.None) },
		{ @"(a+)?", nameof(BacktrackingRisk.None) },
		{ @"(?:a+)(?:a+)", nameof(BacktrackingRisk.None) },
		{ @"(a)(b)*(c)", nameof(BacktrackingRisk.None) },
		{ @"(\w+)(?:\s(\w+))*", nameof(BacktrackingRisk.None) },
		{ @"(a+)\1", nameof(BacktrackingRisk.None) },
		{ @"(?:(?:a)+)+", nameof(BacktrackingRisk.NestedRepetition) },
		{ @"((a)+)+", nameof(BacktrackingRisk.NestedRepetition) },
		{ @"((a)*)*", nameof(BacktrackingRisk.NestedRepetition) },
		{ @"(?:(?:a|b)+)+", nameof(BacktrackingRisk.NestedRepetition) },
		{ @"(?:(?:ab)+c?)+", nameof(BacktrackingRisk.NestedRepetition) },
		{ @"((\d)+(\.)?)+", nameof(BacktrackingRisk.NestedRepetition) },
		{ @"(?:(?:[a-z])+.)+[A-Z]", nameof(BacktrackingRisk.NestedRepetition) },
		{ @"(?:(?:\w|\.)+\s*)+$", nameof(BacktrackingRisk.NestedRepetition) },
		{ @"(?:(?:a)+)*b", nameof(BacktrackingRisk.NestedRepetition) },
		{ @"^(([a-z])+.)+[A-Z]([a-z])+$", nameof(BacktrackingRisk.NestedRepetition) },
		{ @"(?:(?:\.\d+)+\s?)*", nameof(BacktrackingRisk.NestedRepetition) },
		{ @"(?:(?:ab)+c)+", nameof(BacktrackingRisk.None) },
		{ @"(?:(?:\.\d+)+\s)*", nameof(BacktrackingRisk.None) },
		{ @"(?:(?:ab){2}c?)+", nameof(BacktrackingRisk.None) },
		{ @"\S+(?:(?:\s\S+)+,)*", nameof(BacktrackingRisk.None) },
		{ @"(?:(?:\d+|\d+-\d+),)+", nameof(BacktrackingRisk.None) },
		{ @"(?:[a-z]+\.|[a-z]+:)+", nameof(BacktrackingRisk.None) },
		{ @"(?:a+b|a+c)*", nameof(BacktrackingRisk.None) },
		{ @"(?:\d+px|\d+em)+", nameof(BacktrackingRisk.None) },
		{ @"(?:x\d+y|x\d+z)+", nameof(BacktrackingRisk.None) },
		{ @"(\d+\.|\d+,)+", nameof(BacktrackingRisk.None) },
		{ @"(a?b|a?c)+", nameof(BacktrackingRisk.None) },
		{ @"(\w+:|\w*;)*", nameof(BacktrackingRisk.None) },
		{ @"(\d+|\d+\.?)+", nameof(BacktrackingRisk.OverlappingAlternatives) },
		{ @"(?:\d+x|\d+x\d*)*", nameof(BacktrackingRisk.OverlappingAlternatives) },
		{ "(é|ë)+x", nameof(BacktrackingRisk.None) },
		{ "(中|文)*x", nameof(BacktrackingRisk.None) },
		{ "(é|é)+x", nameof(BacktrackingRisk.OverlappingAlternatives) },
		{ "(é|\\w)+x", nameof(BacktrackingRisk.OverlappingAlternatives) },
		{ @"(?:a|A)+x", nameof(BacktrackingRisk.None) },
		{ @"(?i)(?:a|A)+x", nameof(BacktrackingRisk.OverlappingAlternatives) },
		{ @"(?i:a|A)+x", nameof(BacktrackingRisk.OverlappingAlternatives) },
		{ @"(?:(?i)a|A)+x", nameof(BacktrackingRisk.OverlappingAlternatives) },
		{ @"(?i)(?-i:a|A)+x", nameof(BacktrackingRisk.None) },
		{ @"(?:(?i)b)(?:a|A)+x", nameof(BacktrackingRisk.None) },
		{ @"(?i)(?:[a-c]|B)+x", nameof(BacktrackingRisk.OverlappingAlternatives) },
		{ @"(?i)(?:[^a]|A)+x", nameof(BacktrackingRisk.None) },
		{ @"(?i)(a|b)+x", nameof(BacktrackingRisk.None) },
	};

	/// <summary>Patterns that end with a repeated group, the risky shape they hold, and nothing that can fail after the group.</summary>
	public static TheoryData<string, string> EndingGroups => new()
	{
		{ @"(a+)+", nameof(BacktrackingRisk.NestedRepetition) },
		{ @"\A(?:(a+)+)", nameof(BacktrackingRisk.NestedRepetition) },
		{ @"(.*)*", nameof(BacktrackingRisk.NestedRepetition) },
		{ @"(a|aa)+", nameof(BacktrackingRisk.OverlappingAlternatives) },
		{ @"(.*bia\s+X)*", nameof(BacktrackingRisk.NestedRepetition) },
		{ @"(.*MTU\s+(\d+))(.*BW\s+(\d+))*", nameof(BacktrackingRisk.NestedRepetition) },
		{ @"(a+)+\s*", nameof(BacktrackingRisk.NestedRepetition) },
		{ @"(a+)+(?:x)?", nameof(BacktrackingRisk.NestedRepetition) },
		{ @"x(?:(a+)+)", nameof(BacktrackingRisk.NestedRepetition) },
		{ @"(?:(?:a)+)+", nameof(BacktrackingRisk.NestedRepetition) },
		{ @"(?:x(a+)+){1,3}", nameof(BacktrackingRisk.NestedRepetition) },
		{ @"(a|aa){1,}", nameof(BacktrackingRisk.OverlappingAlternatives) },
	};

	/// <summary>Patterns that end with a group that must repeat at least twice: the group cannot stop after its first repetition, so it is reported even though nothing follows it.</summary>
	public static TheoryData<string, string> EndingGroupsThatMustRepeat => new()
	{
		{ @"(?:x(a+)+){2,}", nameof(BacktrackingRisk.NestedRepetition) },
		{ @"(?:x(a+)+){2}", nameof(BacktrackingRisk.NestedRepetition) },
		{ @"(?:x(a+)+){2,5}", nameof(BacktrackingRisk.NestedRepetition) },
		{ @"(?:(a+)+){2}", nameof(BacktrackingRisk.NestedRepetition) },
		{ @"\A(?:x(a+)+){3}", nameof(BacktrackingRisk.NestedRepetition) },
		{ @"(a|aa){2,}", nameof(BacktrackingRisk.OverlappingAlternatives) },
	};

	/// <summary>The analyzer reports the first risky shape in the order of the pattern, and nothing for a pattern that is linear or that it cannot model.</summary>
	/// <param name="pattern">The pattern.</param>
	/// <param name="expected">The name of the expected shape.</param>
	[Theory]
	[MemberData(nameof(Risks))]
	public void Find_PatternFollowedByAnElementThatCanFail_ReportsTheExpectedShape(string pattern, string expected)
	{
		// Arrange & Act
		string actual = BacktrackingAnalyzer.Find(pattern + FAILING_TAIL).ToString();

		// Assert
		Assert.Equal(expected, actual);
	}

	/// <summary>
	/// A repeated group that ends the pattern, with nothing after it that can fail, is not reported: the match succeeds when the loop
	/// ends, so the engine never has to give back what the group matched. The same group is reported as soon as an element that can fail
	/// follows it.
	/// </summary>
	/// <param name="pattern">The pattern.</param>
	/// <param name="expected">The name of the shape that is reported when an element that can fail follows the pattern.</param>
	[Theory]
	[MemberData(nameof(EndingGroups))]
	public void Find_RepeatedGroupThatEndsThePattern_ReportsNothingUntilSomethingCanFailAfterIt(string pattern, string expected)
	{
		// Arrange & Act
		BacktrackingRisk atTheEnd = BacktrackingAnalyzer.Find(pattern);
		BacktrackingRisk beforeAFailingElement = BacktrackingAnalyzer.Find(pattern + FAILING_TAIL);

		// Assert
		Assert.Equal(BacktrackingRisk.None, atTheEnd);
		Assert.Equal(expected, beforeAFailingElement.ToString());
	}

	/// <summary>A group that must repeat at least twice is reported at the end of the pattern: the second repetition can fail, which makes the engine give back the first.</summary>
	/// <param name="pattern">The pattern.</param>
	/// <param name="expected">The name of the shape that is reported.</param>
	[Theory]
	[MemberData(nameof(EndingGroupsThatMustRepeat))]
	public void Find_GroupThatMustRepeatAtLeastTwiceAndEndsThePattern_IsReported(string pattern, string expected)
	{
		// Arrange & Act
		BacktrackingRisk risk = BacktrackingAnalyzer.Find(pattern);

		// Assert
		Assert.Equal(expected, risk.ToString());
	}

	/// <summary>A zero-width assertion after a repeated group can fail, so the group is reported; so is an element that must match.</summary>
	/// <param name="tail">What follows the group.</param>
	[Theory]
	[InlineData("$")]
	[InlineData(@"\z")]
	[InlineData(@"\b")]
	[InlineData("(?=x)")]
	[InlineData("x")]
	[InlineData(@"\s+")]
	[InlineData("(?:x)+")]
	public void Find_RepeatedGroupFollowedByAnElementThatCanFail_IsReported(string tail)
	{
		// Arrange & Act
		BacktrackingRisk risk = BacktrackingAnalyzer.Find("(a+)+" + tail);

		// Assert
		Assert.Equal(BacktrackingRisk.NestedRepetition, risk);
	}

	/// <summary>Inside a repeated group that ends the pattern the body is still examined: a risky group in it that something can fail after is reported.</summary>
	[Fact]
	public void Find_RiskyGroupInsideAnEndingGroup_IsReportedWhenSomethingInTheBodyCanFailAfterIt()
	{
		// Arrange & Act
		BacktrackingRisk inside = BacktrackingAnalyzer.Find(@"((a+)+b)*");
		BacktrackingRisk insideTheEnd = BacktrackingAnalyzer.Find(@"(b(a+)+)*");

		// Assert
		Assert.Equal(BacktrackingRisk.NestedRepetition, inside);
		Assert.Equal(BacktrackingRisk.None, insideTheEnd);
	}

	/// <summary>Only the alternatives within the bound are compared with each other: a pair beyond it is not seen, and a pair within it is.</summary>
	[Fact]
	public void Find_AlternativesBeyondTheBound_AreNotCompared()
	{
		// Arrange
		string[] distinct = [.. Enumerable.Range(0, BacktrackingAnalyzer.MAX_ALTERNATIVES).Select(static index => "x" + Inv(index) + "y")];
		string overlappingBeyond = "(" + string.Join('|', distinct) + "|x0y)+" + FAILING_TAIL;
		string overlappingWithin = "(" + string.Join('|', distinct.Take(BacktrackingAnalyzer.MAX_ALTERNATIVES - 1)) + "|x0y)+" + FAILING_TAIL;

		// Act
		BacktrackingRisk beyond = BacktrackingAnalyzer.Find(overlappingBeyond);
		BacktrackingRisk within = BacktrackingAnalyzer.Find(overlappingWithin);

		// Assert
		Assert.Equal(BacktrackingRisk.None, beyond);
		Assert.Equal(BacktrackingRisk.OverlappingAlternatives, within);
	}

	/// <summary>A pattern that is over a bound of the parser is not analysed: the analyzer reports nothing and does not throw.</summary>
	[Fact]
	public void Find_PatternOverTheBounds_ReportsNothing()
	{
		// Arrange
		string tooDeep = new string('(', PatternParser.MAX_DEPTH + 1) + "a+" + new string(')', PatternParser.MAX_DEPTH + 1) + "+";
		string tooLong = "(a+)+" + new string('b', PatternParser.MAX_ITEMS);

		// Act & Assert
		Assert.Equal(BacktrackingRisk.None, BacktrackingAnalyzer.Find(tooDeep));
		Assert.Equal(BacktrackingRisk.None, BacktrackingAnalyzer.Find(tooLong));
	}

	/// <summary>The analyzer takes any text: it never throws, however the text is cut.</summary>
	[Fact]
	public void Find_EveryPrefixOfRiskyPatterns_DoesNotThrow()
	{
		// Arrange
		string[] patterns = [@"\A(?:(?<n>\w+\s?)*(?i:[a-z-[aeiou]]|\p{L}|\x41|A|\k<n>|(?(x)a|b))+)", @"((?#c)(?=a)(?<!b)(?'q'c)(?>d)(?i-s:e)){2,5}?x{,3}[^\]a-c\d]+\0\012"];

		// Act
		int checkedPrefixes = 0;
		foreach (string pattern in patterns)
		{
			for (int length = 0; length <= pattern.Length; length++)
			{
				_ = BacktrackingAnalyzer.Find(pattern[..length]);
				checkedPrefixes++;
			}
		}

		// Assert
		Assert.Equal(patterns.Sum(static pattern => pattern.Length + 1), checkedPrefixes);
	}

	private static string Inv(int value) => value.ToString(CultureInfo.InvariantCulture);
}
