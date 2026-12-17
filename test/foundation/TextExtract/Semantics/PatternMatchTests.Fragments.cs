// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.TextExtract.Support;
using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.Semantics;

public sealed partial class PatternMatchTests
{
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
