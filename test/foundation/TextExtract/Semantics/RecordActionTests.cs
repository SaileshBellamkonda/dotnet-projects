// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.TextExtract.Support;
using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.Semantics;

/// <summary>
/// Tests of the record actions <c>emit</c>, <c>reset</c> and <c>reset-all</c> and of the notions of content and satisfaction
/// (section 3.5 of the TextExtract specification), with the vectors D.6 and D.24 of Appendix D.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Usage", "xUnit1051:Calls to methods which accept CancellationToken should use TestContext.Current.CancellationToken", Justification = "The extraction under test is synchronous CPU-bound work that observes its token only every 64 lines; the tests of cancellation pass tokens of their own.")]
public sealed class RecordActionTests
{
	/// <summary>D.6: an empty capture is not content.</summary>
	[Fact]
	public void Extract_D6_RecordOfEmptyCaptures_HasNoContent()
	{
		AssertVector(
			"""
			textextract 1

			field A  `\S*`
			field B  `\S*`

			state Start
					match `x\s*{{A}}\s*{{B}}` then emit
			""",
			"""
			x
			x 1
			x  2
			""",
			"""
			{"A": "1", "B": ""}
			{"A": "2", "B": ""}
			""",
			Stats(3, 0, 3, 2, 0));
	}

	/// <summary>D.24: a list of empty items is not content, and a list that holds one non-empty item keeps its empty items.</summary>
	[Fact]
	public void Extract_D24_ListOfEmptyItems_HasNoContent()
	{
		AssertVector(
			"""
			textextract 1

			field L  `\S*`  collect

			state Start
					match `l\s*{{L}}`
					match `go` then emit
			""",
			"""
			l
			l
			go
			l x
			l
			go
			""",
			"""
			{"L": ["x", ""]}
			""",
			Stats(6, 0, 6, 1, 0));
	}

	/// <summary><c>emit</c> adds a row for a pending record that has content, in the order of emission.</summary>
	[Fact]
	public void Extract_EmitWithContent_AddsRowsInOrderOfEmission()
	{
		AssertVector(
			"""
			textextract 1

			field A  `\S+`

			state Start
					match `a\s+{{A}}` then emit
			""",
			"""
			a 3
			a 1
			a 2
			""",
			"""
			{"A": "3"}
			{"A": "1"}
			{"A": "2"}
			""",
			Stats(3, 0, 3, 3, 0));
	}

	/// <summary>An <c>emit</c> on a pending record without content adds nothing and counts nothing (neither emitted nor suppressed).</summary>
	[Fact]
	public void Extract_EmitWithoutContent_AddsNothingAndCountsNothing()
	{
		AssertVector(
			"""
			textextract 1

			field A  `\S+`  required

			state Start
					match `a\s+{{A}}`
					match `go` then emit
			""",
			"""
			go
			go
			a 1
			go
			go
			""",
			"""
			{"A": "1"}
			""",
			Stats(5, 0, 5, 1, 0));
	}

	/// <summary><c>emit</c> clears the cells that are not carried, so values do not leak into the next record.</summary>
	[Fact]
	public void Extract_Emit_ClearsNonCarriedCells()
	{
		AssertVector(
			"""
			textextract 1

			field A  `\S+`
			field B  `\S+`

			state Start
					match `a\s+{{A}}`
					match `b\s+{{B}}`
					match `go` then emit
			""",
			"""
			a 1
			b 2
			go
			b 3
			go
			""",
			"""
			{"A": "1", "B": "2"}
			{"A": "", "B": "3"}
			""",
			Stats(5, 0, 5, 2, 0));
	}

	/// <summary>An <c>emit</c> that is suppressed still clears the non-carried cells (section 3.5, step 3).</summary>
	[Fact]
	public void Extract_SuppressedEmit_ClearsThePendingCells()
	{
		AssertVector(
			"""
			textextract 1

			field A  `\S+`
			field B  `\S+`  required

			state Start
					match `a\s+{{A}}`
					match `b\s+{{B}}`
					match `go` then emit
			""",
			"""
			a 1
			go
			b 2
			go
			""",
			"""
			{"A": "", "B": "2"}
			""",
			Stats(4, 0, 4, 1, 1));
	}

	/// <summary>Assignment comes before the record action, so <c>emit</c> in the same rule sees the values of the line.</summary>
	[Fact]
	public void Extract_AssignmentAndEmitInOneRule_EmitSeesTheAssignedValues()
	{
		AssertVector(
			"""
			textextract 1

			field A  `\d+`
			field B  `\d+`

			at-end discard

			state Start
					match `{{A}},{{B}}` then emit
			""",
			"""
			1,2
			3,4
			""",
			"""
			{"A": "1", "B": "2"}
			{"A": "3", "B": "4"}
			""",
			Stats(2, 0, 2, 2, 0));
	}

	/// <summary><c>reset</c> clears the pending cells without emitting anything.</summary>
	[Fact]
	public void Extract_Reset_ClearsPendingCellsWithoutEmitting()
	{
		AssertVector(
			"""
			textextract 1

			field A  `\S+`

			state Start
					match `a\s+{{A}}`
					match `clear` then reset
					match `go` then emit
			""",
			"""
			a 1
			clear
			go
			a 2
			go
			""",
			"""
			{"A": "2"}
			""",
			Stats(5, 0, 5, 1, 0));
	}

	/// <summary><c>reset</c> does not count as an emission, a suppression or an emit of any kind.</summary>
	[Fact]
	public void Extract_ResetOnPendingRecordWithContent_DoesNotCountAsSuppressed()
	{
		// Arrange
		TextExtractTemplate template = Compile(
			"""
			textextract 1

			field A  `\S+`  required
			field B  `\S+`

			state Start
					match `b\s+{{B}}`
					match `clear` then reset
			""");

		// Act
		ExtractResult result = template.Extract("b 1\nclear\n");

		// Assert
		Assert.True(result.Succeeded);
		Assert.Empty(result.Records);
		Assert.Equal(Stats(2, 0, 2, 0, 0), result.Statistics);
	}

	/// <summary>A rule that only matches (no actions) consumes the line and leaves the pending record alone.</summary>
	[Fact]
	public void Extract_RuleWithoutActions_ConsumesTheLineAndKeepsPendingCells()
	{
		AssertVector(
			"""
			textextract 1

			field A  `\S+`

			state Start
					match `a\s+{{A}}`
					match `noise`
					match `go` then emit
			""",
			"""
			a 1
			noise
			go
			""",
			"""
			{"A": "1"}
			""",
			Stats(3, 0, 3, 1, 0));
	}

	/// <summary>A record of a scalar and a list is satisfied by the scalar alone when nothing is <c>required</c>.</summary>
	[Fact]
	public void Extract_RecordWithOnlyAScalar_HasContentAndIsSatisfied()
	{
		// Arrange
		TextExtractTemplate template = Compile(
			"""
			textextract 1

			field A  `\S+`
			field L  `\S+`  collect

			state Start
					match `a\s+{{A}}` then emit
			""");

		// Act
		ExtractResult result = template.Extract("a 1\n");

		// Assert
		Assert.Equal(["""{"A": "1", "L": []}"""], Render(result));
		Assert.Equal(Stats(1, 0, 1, 1, 0), result.Statistics);
	}

	/// <summary>The emitted row is a snapshot: later changes to the pending cells do not alter it.</summary>
	[Fact]
	public void Extract_EmittedRow_IsASnapshotOfTheCells()
	{
		AssertVector(
			"""
			textextract 1

			field A  `\S+`  carry
			field L  `\S+`  collect carry

			at-end discard

			state Start
					match `a\s+{{A}}`
					match `l\s+{{L}}`
					match `go` then emit
			""",
			"""
			a 1
			l x
			go
			a 2
			l y
			go
			""",
			"""
			{"A": "1", "L": ["x"]}
			{"A": "2", "L": ["x", "y"]}
			""",
			Stats(6, 0, 6, 2, 0));
	}
}
