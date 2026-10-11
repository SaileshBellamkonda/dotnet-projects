// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.TextExtract.Support;
using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.Semantics;

/// <summary>
/// Tests of the flow actions <c>fall-through</c>, <c>goto</c>, <c>stop</c>, <c>finish</c> and <c>abort</c> and of the order in which
/// the rules of a state are tried (sections 3.3 and 3.6), with the vectors D.9 to D.12, D.17 and D.28 of Appendix D.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Usage", "xUnit1051:Calls to methods which accept CancellationToken should use TestContext.Current.CancellationToken", Justification = "The extraction under test is synchronous CPU-bound work that observes its token only every 64 lines; the tests of cancellation pass tokens of their own.")]
public sealed class FlowActionTests
{
	/// <summary>D.9: <c>fall-through</c> offers one line to several rules, and <c>emit</c> inside the chain closes the record in the middle.</summary>
	[Fact]
	public void Extract_D9_FallThroughChainWithEmit_AssignsToTheFollowingRecord()
	{
		AssertVector(
			"""
			textextract 1

			field A  `\d+`
			field B  `\d+`
			field C  `\d+`

			state Start
					match `x\s+{{A}}` then emit, fall-through
					match `x\s+\d+\s+{{B}}` then fall-through
					match `x\s+\d+\s+\d+\s+{{C}}`
			""",
			"""
			x 1 2 3
			x 4
			""",
			"""
			{"A": "1", "B": "", "C": ""}
			{"A": "4", "B": "2", "C": "3"}
			""",
			Stats(2, 0, 4, 2, 0));
	}

	/// <summary>D.10: <c>goto</c> changes the state for the next line, and a state without rules drops every line.</summary>
	[Fact]
	public void Extract_D10_GotoToStateWithoutRules_DropsTheFollowingLines()
	{
		AssertVector(
			"""
			textextract 1

			field N  `\d+`

			state Start
					match `go\s+{{N}}` then goto Skip
					match `n\s+{{N}}` then emit

			state Skip
			""",
			"""
			n 1
			go 2
			n 3
			n 4
			""",
			"""
			{"N": "1"}
			{"N": "2"}
			""",
			Stats(4, 2, 2, 2, 0));
	}

	/// <summary>D.11: <c>stop</c> drops the pending record and skips the end-of-input handling.</summary>
	[Fact]
	public void Extract_D11_Stop_DropsThePendingRecordAndSkipsAtEnd()
	{
		AssertVector(
			"""
			textextract 1

			field N  `\d+`

			state Start
					match `n\s+{{N}}` then emit
					match `v\s+{{N}}`
					match `end` then stop
			""",
			"""
			n 1
			v 2
			end
			n 3
			""",
			"""
			{"N": "1"}
			""",
			Stats(3, 0, 3, 1, 0));
	}

	/// <summary>D.11 with <c>finish</c> instead of <c>stop</c>: the records <c>1</c> and <c>2</c> result.</summary>
	[Fact]
	public void Extract_D11WithFinishInsteadOfStop_EmitsThePendingRecord()
	{
		AssertVector(
			"""
			textextract 1

			field N  `\d+`

			state Start
					match `n\s+{{N}}` then emit
					match `v\s+{{N}}`
					match `end` then finish
			""",
			"""
			n 1
			v 2
			end
			n 3
			""",
			"""
			{"N": "1"}
			{"N": "2"}
			""",
			Stats(3, 0, 3, 2, 0));
	}

	/// <summary>D.12: <c>finish</c> ends reading and applies <c>at-end</c>.</summary>
	[Fact]
	public void Extract_D12_Finish_EndsReadingAndAppliesAtEnd()
	{
		AssertVector(
			"""
			textextract 1

			field N  `\d+`

			state Start
					match `n\s+{{N}}` then emit
					match `v\s+{{N}}`
					match `end` then finish
			""",
			"""
			n 1
			v 2
			end
			n 3
			""",
			"""
			{"N": "1"}
			{"N": "2"}
			""",
			Stats(3, 0, 3, 2, 0));
	}

	/// <summary>D.17: <c>abort</c> fails the extraction and returns no records.</summary>
	[Fact]
	public void Extract_D17_Abort_FailsTheExtractionWithTX1001AndNoRecords()
	{
		AssertFailureVector(
			"""
			textextract 1

			field N  `\d+`

			state Start
					match `n\s+{{N}}` then emit
					match `.` then abort "unexpected text"
			""",
			"n 1\noops\nn 2\n",
			"TX1001",
			2,
			"Extraction aborted by the rule at template line 7 in state 'Start' (unexpected text): input line 2 is 'oops'.",
			Stats(2, 0, 2, 1, 0));
	}

	/// <summary>D.28: <c>fall-through</c> on the last rule of a state consumes the line, which counts as matched.</summary>
	[Fact]
	public void Extract_D28_FallThroughOnTheLastRule_ConsumesTheLine()
	{
		AssertVector(
			"""
			textextract 1

			field A  `\d+`

			state Start
					match `a{{A}}` then emit, fall-through
			""",
			"""
			a1
			zzz
			a2
			""",
			"""
			{"A": "1"}
			{"A": "2"}
			""",
			Stats(3, 1, 2, 2, 0));
	}

	/// <summary>A rule that falls through to a next rule that does not match still consumed the line, which counts as matched.</summary>
	[Fact]
	public void Extract_FallThroughToANonMatchingRule_LineCountsAsMatched()
	{
		AssertVector(
			"""
			textextract 1

			field A  `\w+`

			state Start
					match `a{{A}}` then fall-through
					match `b`
			""",
			"""
			a1
			zzz
			""",
			"""
			{"A": "1"}
			""",
			Stats(2, 1, 1, 1, 0));
	}

	/// <summary>The rules of a state are tried in declaration order and the first one that fires without <c>fall-through</c> consumes the line.</summary>
	[Fact]
	public void Extract_TwoRulesMatchTheLine_OnlyTheFirstFires()
	{
		AssertVector(
			"""
			textextract 1

			field A  `\w+`

			state Start
					match `x{{A}}`
					match `x` then emit
			""",
			"""
			xyz
			""",
			"""
			{"A": "yz"}
			""",
			Stats(1, 0, 1, 1, 0));
	}

	/// <summary>A rule that does not fire has no effect: a later rule of the state is tried.</summary>
	[Fact]
	public void Extract_FirstRuleDoesNotMatch_TheNextRuleIsTried()
	{
		AssertVector(
			"""
			textextract 1

			field A  `\w+`

			state Start
					match `x{{A}}` then emit
					match `y{{A}}` then emit
			""",
			"""
			yq
			xp
			""",
			"""
			{"A": "q"}
			{"A": "p"}
			""",
			Stats(2, 0, 2, 2, 0));
	}

	/// <summary>A line consumed by a rule that changes the state is not offered to the rules of the new state.</summary>
	[Fact]
	public void Extract_GotoConsumesTheLine_TheNewStateDoesNotSeeIt()
	{
		AssertVector(
			"""
			textextract 1

			field A  `\S+`

			state First
					match `go` then goto Second

			state Second
					match `{{A}}` then emit
			""",
			"""
			go
			""",
			string.Empty,
			Stats(1, 0, 1, 0, 0));
	}

	/// <summary>The new state applies from the next line on.</summary>
	[Fact]
	public void Extract_GotoThenAnotherLine_TheNewStateReadsIt()
	{
		AssertVector(
			"""
			textextract 1

			field A  `\S+`

			state First
					match `go` then goto Second

			state Second
					match `{{A}}` then emit
			""",
			"""
			go
			x
			go
			""",
			"""
			{"A": "x"}
			{"A": "go"}
			""",
			Stats(3, 0, 3, 2, 0));
	}

	/// <summary><c>goto</c> to the current state is allowed and changes nothing.</summary>
	[Fact]
	public void Extract_GotoToTheCurrentState_ChangesNothing()
	{
		AssertVector(
			"""
			textextract 1

			field A  `\S+`

			state Start
					match `a\s+{{A}}` then emit, goto Start
			""",
			"""
			a 1
			a 2
			""",
			"""
			{"A": "1"}
			{"A": "2"}
			""",
			Stats(2, 0, 2, 2, 0));
	}

	/// <summary>The record action of a rule is performed before its <c>goto</c>, so the row is added and the state changes.</summary>
	[Fact]
	public void Extract_EmitAndGoto_EmitsBeforeChangingState()
	{
		AssertVector(
			"""
			textextract 1

			field A  `\S+`

			state One
					match `a\s+{{A}}` then emit, goto Two

			state Two
					match `a\s+{{A}}` then reset, goto One
			""",
			"""
			a 1
			a 2
			a 3
			""",
			"""
			{"A": "1"}
			{"A": "3"}
			""",
			Stats(3, 0, 3, 2, 0));
	}

	/// <summary>The state names of a template are case-sensitive, so <c>goto</c> reaches exactly the state of that spelling.</summary>
	[Fact]
	public void Extract_StatesDifferingInCase_AreDistinct()
	{
		AssertVector(
			"""
			textextract 1

			field A  `\S+`

			state Start
					match `a` then goto start

			state start
					match `{{A}}` then emit
			""",
			"""
			a
			b
			""",
			"""
			{"A": "b"}
			""",
			Stats(2, 0, 2, 1, 0));
	}

	/// <summary><c>stop</c> alone keeps the rows emitted earlier and the run is successful.</summary>
	[Fact]
	public void Extract_StopAfterEarlierRows_KeepsThemAndSucceeds()
	{
		// Arrange
		TextExtractTemplate template = Compile(
			"""
			textextract 1

			field A  `\S+`

			state Start
					match `a\s+{{A}}` then emit
					match `end` then stop
			""");

		// Act
		ExtractResult result = template.Extract("a 1\na 2\nend\na 3\n");

		// Assert
		Assert.True(result.Succeeded);
		Assert.Empty(result.Diagnostics);
		Assert.Equal(["""{"A": "1"}""", """{"A": "2"}"""], Render(result));
		Assert.Equal(Stats(3, 0, 3, 2, 0), result.Statistics);
	}

	/// <summary>The record action of a rule is performed before <c>stop</c> takes effect.</summary>
	[Fact]
	public void Extract_EmitAndStop_EmitsThenStops()
	{
		AssertVector(
			"""
			textextract 1

			field A  `\S+`

			state Start
					match `a\s+{{A}}` then emit, stop
			""",
			"""
			a 1
			a 2
			""",
			"""
			{"A": "1"}
			""",
			Stats(1, 0, 1, 1, 0));
	}

	/// <summary>The record action of a rule is performed before <c>finish</c> takes effect, and the line that finishes counts as read.</summary>
	[Fact]
	public void Extract_ResetAllAndFinish_ThePendingRecordIsGoneWhenAtEndRuns()
	{
		AssertVector(
			"""
			textextract 1

			field A  `\S+`

			state Start
					match `a\s+{{A}}`
					match `end` then reset-all, finish
			""",
			"""
			a 1
			end
			a 2
			""",
			string.Empty,
			Stats(2, 0, 2, 0, 0));
	}

	/// <summary><c>finish</c> on the last line behaves like the end of the input.</summary>
	[Fact]
	public void Extract_FinishOnTheLastLine_AppliesAtEndOnce()
	{
		AssertVector(
			"""
			textextract 1

			field A  `\S+`

			state Start
					match `a\s+{{A}}`
					match `end` then finish
			""",
			"""
			a 1
			end
			""",
			"""
			{"A": "1"}
			""",
			Stats(2, 0, 2, 1, 0));
	}

	/// <summary><c>abort</c> assigns the captures of its rule first, but the failed run returns no record.</summary>
	[Fact]
	public void Extract_AbortThatCapturesFields_FailsWithoutRecords()
	{
		// Arrange
		TextExtractTemplate template = Compile(
			"""
			textextract 1

			field A  `\S+`

			state Start
					match `a\s+{{A}}` then abort
			""");

		// Act
		ExtractResult result = template.Extract("a 1\na 2\n");

		// Assert
		AssertFailure(template, result, "TX1001", 1);
		Assert.Equal(Stats(1, 0, 1, 0, 0), result.Statistics);
	}

	/// <summary>An <c>abort</c> rule that never fires leaves the run successful.</summary>
	[Fact]
	public void Extract_AbortRuleThatNeverFires_RunSucceeds()
	{
		AssertVector(
			"""
			textextract 1

			field A  `\d+`

			state Start
					match `a\s+{{A}}` then emit
					match `bad` then abort "bad input"
			""",
			"""
			a 1
			a 2
			""",
			"""
			{"A": "1"}
			{"A": "2"}
			""",
			Stats(2, 0, 2, 2, 0));
	}
}
