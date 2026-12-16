// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.TextExtract.Support;
using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.Semantics;

public sealed partial class FlowActionTests
{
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
