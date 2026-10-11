// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.TextExtract.Support;
using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.Semantics;

/// <summary>Tests of the <c>required</c> field option (sections 3.5 and 3.7), with the vectors D.5, D.22, D.23 and D.27 of Appendix D.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Usage", "xUnit1051:Calls to methods which accept CancellationToken should use TestContext.Current.CancellationToken", Justification = "The extraction under test is synchronous CPU-bound work that observes its token only every 64 lines; the tests of cancellation pass tokens of their own.")]
public sealed class RequiredOptionTests
{
	/// <summary>D.5: <c>required</c> on a scalar and on a list.</summary>
	[Fact]
	public void Extract_D5_RequiredScalarAndList_SuppressUnsatisfiedRecords()
	{
		AssertVector(
			"""
			textextract 1

			field A   `\S*`
			field B   `\S+`  collect required
			field C   `\S+`  required

			state Start
					match `a\s+{{A}}`
					match `b\s+{{B}}`
					match `c\s+{{C}}`
					match `go` then emit
			""",
			"""
			a 1
			c x
			go
			a 2
			b y
			c z
			go
			b q
			go
			go
			""",
			"""
			{"A": "2", "B": ["y"], "C": "z"}
			""",
			Stats(10, 0, 10, 1, 2));
	}

	/// <summary>D.22: one non-empty item satisfies <c>required</c> on a list, wherever it stands in the list.</summary>
	[Fact]
	public void Extract_D22_RequiredList_OneNonEmptyItemIsEnoughWhereverItStands()
	{
		AssertVector(
			"""
			textextract 1

			field TAG   `\S*`  collect required
			field HOST  `\S+`

			state Start
					match `tag\s*{{TAG}}`
					match `go\s+{{HOST}}` then emit
			""",
			"""
			tag a
			tag
			go h1
			tag
			tag b
			go h2
			tag
			tag
			go h3
			go h4
			""",
			"""
			{"TAG": ["a", ""], "HOST": "h1"}
			{"TAG": ["", "b"], "HOST": "h2"}
			""",
			Stats(10, 0, 10, 2, 2));
	}

	/// <summary>D.23: <c>required</c> counts carried cells, and an empty carried cell does not satisfy.</summary>
	[Fact]
	public void Extract_D23_RequiredCarriedField_CountsTheCarriedCell()
	{
		AssertVector(
			"""
			textextract 1

			field SITE  `\S+`  carry required
			field HOST  `\S+`

			state Start
					match `site\s+{{SITE}}`
					match `host\s+{{HOST}}` then emit
					match `wipe` then reset-all
			""",
			"""
			host a
			site east
			host b
			host c
			wipe
			host d
			""",
			"""
			{"SITE": "east", "HOST": "b"}
			{"SITE": "east", "HOST": "c"}
			""",
			Stats(6, 0, 6, 2, 2));
	}

	/// <summary>D.27: <c>required</c> is not satisfied by an assigned empty text.</summary>
	[Fact]
	public void Extract_D27_RequiredScalarAssignedEmptyText_IsNotSatisfied()
	{
		AssertVector(
			"""
			textextract 1

			field A  `\S*`  required
			field B  `\S+`

			state Start
					match `a\s*{{A}}`
					match `b\s+{{B}}`
					match `go` then emit
			""",
			"""
			a
			b x
			go
			a 1
			b y
			go
			""",
			"""
			{"A": "1", "B": "y"}
			""",
			Stats(6, 0, 6, 1, 1));
	}

	/// <summary>The check is made at <c>emit</c> time only: a required field filled after the <c>emit</c> does not rescue the suppressed record.</summary>
	[Fact]
	public void Extract_RequiredFieldFilledAfterTheEmit_DoesNotRescueTheSuppressedRecord()
	{
		AssertVector(
			"""
			textextract 1

			field A  `\S+`  required
			field B  `\S+`

			at-end discard

			state Start
					match `a\s+{{A}}`
					match `b\s+{{B}}` then emit
			""",
			"""
			b 1
			a 2
			""",
			string.Empty,
			Stats(2, 0, 2, 0, 1));
	}

	/// <summary>Several required fields must all be satisfied, and one that is missing suppresses the record.</summary>
	[Fact]
	public void Extract_SeveralRequiredFields_AllMustBeNonEmpty()
	{
		AssertVector(
			"""
			textextract 1

			field A  `\S+`  required
			field B  `\S+`  required

			at-end discard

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
			a 3
			b 4
			go
			""",
			"""
			{"A": "3", "B": "4"}
			""",
			Stats(7, 0, 7, 1, 2));
	}

	/// <summary>A required field and a suppressed record at the end of the input are counted as suppressed by the end-of-input <c>emit</c>.</summary>
	[Fact]
	public void Extract_UnsatisfiedRecordAtTheEndOfInput_IsSuppressedByTheDefaultAtEnd()
	{
		AssertVector(
			"""
			textextract 1

			field A  `\S+`  required
			field B  `\S+`

			state Start
					match `b\s+{{B}}`
			""",
			"""
			b 1
			""",
			string.Empty,
			Stats(1, 0, 1, 0, 1));
	}

	/// <summary>A suppressed record is not an error: the extraction succeeds and carries no diagnostic.</summary>
	[Fact]
	public void Extract_SuppressedRecords_DoNotProduceDiagnostics()
	{
		// Arrange
		TextExtractTemplate template = Compile(
			"""
			textextract 1

			field A  `\S+`  required
			field B  `\S+`

			state Start
					match `b\s+{{B}}` then emit
			""");

		// Act
		ExtractResult result = template.Extract("b 1\nb 2\n");

		// Assert
		Assert.True(result.Succeeded);
		Assert.Empty(result.Diagnostics);
		Assert.Empty(result.Records);
		Assert.Equal(2, result.Statistics.RecordsSuppressed);
	}
}
