// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.TextExtract.Support;
using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.Semantics;

/// <summary>Tests of the <c>carry</c> field option (section 3.7 of the TextExtract specification), with the vector D.2 of Appendix D.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Usage", "xUnit1051:Calls to methods which accept CancellationToken should use TestContext.Current.CancellationToken", Justification = "The extraction under test is synchronous CPU-bound work that observes its token only every 64 lines; the tests of cancellation pass tokens of their own.")]
public sealed class CarryOptionTests
{
	/// <summary>D.2: <c>reset</c> keeps a carried cell, <c>reset-all</c> clears it.</summary>
	[Fact]
	public void Extract_D2_ResetKeepsCarriedCellAndResetAllClearsIt()
	{
		AssertVector(
			"""
			textextract 1

			field SITE  `\S+`  carry
			field HOST  `\S+`

			state Start
					match `site\s+{{SITE}}`
					match `host\s+{{HOST}}` then emit
					match `clear` then reset
					match `wipe` then reset-all
			""",
			"""
			site east
			host a
			clear
			host b
			wipe
			host c
			""",
			"""
			{"SITE": "east", "HOST": "a"}
			{"SITE": "east", "HOST": "b"}
			{"SITE": "", "HOST": "c"}
			""",
			Stats(6, 0, 6, 3, 0));
	}

	/// <summary>A carried scalar starts every later record with its value until it is assigned again.</summary>
	[Fact]
	public void Extract_CarriedScalar_StartsLaterRecordsWithItsValue()
	{
		AssertVector(
			"""
			textextract 1

			field SITE  `\S+`  carry
			field HOST  `\S+`

			at-end discard

			state Start
					match `site\s+{{SITE}}`
					match `host\s+{{HOST}}` then emit
			""",
			"""
			site east
			host a
			host b
			site west
			host c
			""",
			"""
			{"SITE": "east", "HOST": "a"}
			{"SITE": "east", "HOST": "b"}
			{"SITE": "west", "HOST": "c"}
			""",
			Stats(5, 0, 5, 3, 0));
	}

	/// <summary>A carried field is empty until it is first assigned.</summary>
	[Fact]
	public void Extract_CarriedFieldBeforeFirstAssignment_IsEmpty()
	{
		AssertVector(
			"""
			textextract 1

			field SITE  `\S+`  carry
			field HOST  `\S+`

			at-end discard

			state Start
					match `site\s+{{SITE}}`
					match `host\s+{{HOST}}` then emit
			""",
			"""
			host a
			site east
			host b
			""",
			"""
			{"SITE": "", "HOST": "a"}
			{"SITE": "east", "HOST": "b"}
			""",
			Stats(3, 0, 3, 2, 0));
	}

	/// <summary>An <c>emit</c> that is suppressed by an unsatisfied <c>required</c> field still keeps the carried cells.</summary>
	[Fact]
	public void Extract_SuppressedEmit_KeepsCarriedCellsAndClearsTheRest()
	{
		AssertVector(
			"""
			textextract 1

			field SITE  `\S+`  carry
			field HOST  `\S+`  required

			at-end discard

			state Start
					match `site\s+{{SITE}}`
					match `host\s+{{HOST}}`
					match `go` then emit
			""",
			"""
			site east
			go
			host a
			go
			""",
			"""
			{"SITE": "east", "HOST": "a"}
			""",
			Stats(4, 0, 4, 1, 1));
	}

	/// <summary><c>reset-all</c> in the middle of a record drops the pending cells as well, so a later <c>emit</c> finds nothing.</summary>
	[Fact]
	public void Extract_ResetAllInTheMiddleOfARecord_DropsPendingAndCarriedCells()
	{
		AssertVector(
			"""
			textextract 1

			field SITE  `\S+`  carry
			field HOST  `\S+`

			state Start
					match `site\s+{{SITE}}`
					match `host\s+{{HOST}}`
					match `wipe` then reset-all
					match `go` then emit
			""",
			"""
			site east
			host a
			wipe
			go
			""",
			string.Empty,
			Stats(4, 0, 4, 0, 0));
	}

	/// <summary>A carried field of one run does not leak into the next run of the same template.</summary>
	[Fact]
	public void Extract_TwoRunsOfOneTemplate_DoNotShareCarriedCells()
	{
		// Arrange
		TextExtractTemplate template = Compile(
			"""
			textextract 1

			field SITE  `\S+`  carry
			field HOST  `\S+`

			at-end discard

			state Start
					match `site\s+{{SITE}}`
					match `host\s+{{HOST}}` then emit
			""");

		// Act
		ExtractResult first = template.Extract("site east\nhost a\n");
		ExtractResult second = template.Extract("host b\n");

		// Assert
		Assert.Equal(["""{"SITE": "east", "HOST": "a"}"""], Render(first));
		Assert.Equal(["""{"SITE": "", "HOST": "b"}"""], Render(second));
	}
}
