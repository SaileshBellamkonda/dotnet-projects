// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.TextExtract.Support;
using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.Semantics;

/// <summary>Tests of the <c>backfill</c> field option (section 3.7 of the TextExtract specification), with the vectors D.7 and D.8 of Appendix D.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Usage", "xUnit1051:Calls to methods which accept CancellationToken should use TestContext.Current.CancellationToken", Justification = "The extraction under test is synchronous CPU-bound work that observes its token only every 64 lines; the tests of cancellation pass tokens of their own.")]
public sealed class BackfillOptionTests
{
	/// <summary>D.7: <c>backfill</c> acts when the text is assigned, not when a record is emitted.</summary>
	[Fact]
	public void Extract_D7_BackfillActsAtAssignmentTime_EvenIfThePendingRecordIsDiscarded()
	{
		AssertVector(
			"""
			textextract 1

			field HOST   `\S+`
			field TOTAL  `\d+`  backfill

			at-end discard

			state Start
					match `host\s+{{HOST}}` then emit
					match `total\s+{{TOTAL}}`
			""",
			"""
			host a
			host b
			total 7
			""",
			"""
			{"HOST": "a", "TOTAL": "7"}
			{"HOST": "b", "TOTAL": "7"}
			""",
			Stats(3, 0, 3, 2, 0));
	}

	/// <summary>D.8: <c>backfill</c> walks back only as far as the empty cells reach.</summary>
	[Fact]
	public void Extract_D8_BackfillStopsAtTheFirstRowThatAlreadyHoldsAText()
	{
		AssertVector(
			"""
			textextract 1

			field HOST   `\S+`
			field TOTAL  `\d+`  backfill

			state Start
					match `host\s+{{HOST}}` then emit
					match `total\s+{{TOTAL}}` then reset
			""",
			"""
			host a
			total 1
			host b
			host c
			total 2
			""",
			"""
			{"HOST": "a", "TOTAL": "1"}
			{"HOST": "b", "TOTAL": "2"}
			{"HOST": "c", "TOTAL": "2"}
			""",
			Stats(5, 0, 5, 3, 0));
	}

	/// <summary>Assigning the empty text sets the cell to the empty text but leaves the emitted rows alone.</summary>
	[Fact]
	public void Extract_BackfillFieldAssignedEmptyText_LeavesEmittedRowsAlone()
	{
		AssertVector(
			"""
			textextract 1

			field HOST   `\S+`
			field TOTAL  `\d*`  backfill

			state Start
					match `host\s+{{HOST}}` then emit
					match `total\s*{{TOTAL}}` then reset
			""",
			"""
			host a
			total
			host b
			""",
			"""
			{"HOST": "a", "TOTAL": ""}
			{"HOST": "b", "TOTAL": ""}
			""",
			Stats(3, 0, 3, 2, 0));
	}

	/// <summary>The text reaches the earlier rows even when the pending record is later dropped for an unsatisfied <c>required</c> field.</summary>
	[Fact]
	public void Extract_BackfillThenSuppressedRecord_StillFilledTheEarlierRows()
	{
		AssertVector(
			"""
			textextract 1

			field HOST   `\S+`  required
			field TOTAL  `\d+`  backfill

			state Start
					match `host\s+{{HOST}}` then emit
					match `total\s+{{TOTAL}}` then emit
			""",
			"""
			host a
			host b
			total 7
			""",
			"""
			{"HOST": "a", "TOTAL": "7"}
			{"HOST": "b", "TOTAL": "7"}
			""",
			Stats(3, 0, 3, 2, 1));
	}

	/// <summary>A row that already holds a text is never changed by a later assignment.</summary>
	[Fact]
	public void Extract_BackfillOfARowThatHoldsAText_NeverChangesIt()
	{
		AssertVector(
			"""
			textextract 1

			field HOST   `\S+`
			field TOTAL  `\d+`  backfill

			at-end discard

			state Start
					match `host\s+{{HOST}}` then emit
					match `total\s+{{TOTAL}}`
			""",
			"""
			host a
			total 1
			total 2
			""",
			"""
			{"HOST": "a", "TOTAL": "1"}
			""",
			Stats(3, 0, 3, 1, 0));
	}

	/// <summary>A text assigned while no row exists yet stays in the pending record and goes into the next row.</summary>
	[Fact]
	public void Extract_BackfillAssignedBeforeAnyRow_StaysInThePendingRecord()
	{
		AssertVector(
			"""
			textextract 1

			field HOST   `\S+`
			field TOTAL  `\d+`  backfill

			state Start
					match `host\s+{{HOST}}` then emit
					match `total\s+{{TOTAL}}`
			""",
			"""
			total 5
			host a
			""",
			"""
			{"HOST": "a", "TOTAL": "5"}
			""",
			Stats(2, 0, 2, 1, 0));
	}

	/// <summary>Two <c>backfill</c> fields are filled independently of each other.</summary>
	[Fact]
	public void Extract_TwoBackfillFields_AreFilledIndependently()
	{
		AssertVector(
			"""
			textextract 1

			field HOST  `\S+`
			field X     `\d+`  backfill
			field Y     `\d+`  backfill

			at-end discard

			state Start
					match `host\s+{{HOST}}` then emit
					match `x\s+{{X}}`
					match `y\s+{{Y}}`
			""",
			"""
			host a
			x 1
			host b
			y 2
			host c
			""",
			"""
			{"HOST": "a", "X": "1", "Y": "2"}
			{"HOST": "b", "X": "1", "Y": "2"}
			{"HOST": "c", "X": "", "Y": "2"}
			""",
			Stats(5, 0, 5, 3, 0));
	}
}
