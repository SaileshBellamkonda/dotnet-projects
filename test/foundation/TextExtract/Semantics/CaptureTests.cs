// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.TextExtract.Support;
using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.Semantics;

/// <summary>
/// Tests of how the captures of a rule become the cells of the pending record (sections 3.4 and 4.4), with the vectors D.1, D.16 and D.21
/// of Appendix D.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Usage", "xUnit1051:Calls to methods which accept CancellationToken should use TestContext.Current.CancellationToken", Justification = "The extraction under test is synchronous CPU-bound work that observes its token only every 64 lines; the tests of cancellation pass tokens of their own.")]
public sealed class CaptureTests
{
	/// <summary>D.1: an absent capture overwrites the field, even a carried one.</summary>
	[Fact]
	public void Extract_D1_AbsentCaptureOnCarriedField_OverwritesItWithEmptyText()
	{
		AssertVector(
			"""
			textextract 1

			field NAME  `\S+`
			field PORT  `\d+`  carry

			at-end discard

			state Start
					match `host\s+{{NAME}}(\s+port\s+{{PORT}})?` then emit
			""",
			"""
			host a port 22
			host b
			host c port 80
			""",
			"""
			{"NAME": "a", "PORT": "22"}
			{"NAME": "b", "PORT": ""}
			{"NAME": "c", "PORT": "80"}
			""",
			Stats(3, 0, 3, 3, 0));
	}

	/// <summary>D.16: a reference inside a repeated group captures the last iteration.</summary>
	[Fact]
	public void Extract_D16_ReferenceInRepeatedGroup_CapturesTheLastIteration()
	{
		AssertVector(
			"""
			textextract 1

			field D  `\d`

			state Start
					match `n(\s+{{D}})+` then emit
			""",
			"""
			n 1 2 3
			n
			""",
			"""
			{"D": "3"}
			""",
			Stats(2, 1, 1, 1, 0));
	}

	/// <summary>D.21: a quantifier after a reference with zero iterations leaves the capture absent, which overwrites a carried field.</summary>
	[Fact]
	public void Extract_D21_ZeroIterationsOfQuantifiedReference_AssignsEmptyTextToCarriedField()
	{
		AssertVector(
			"""
			textextract 1

			field A  `\d+`
			field B  `\d+`  carry

			at-end discard

			state Start
					match `a{{A}}x{{B}}*;` then emit
			""",
			"""
			a1x22;
			a2x;
			a3x7;
			""",
			"""
			{"A": "1", "B": "22"}
			{"A": "2", "B": ""}
			{"A": "3", "B": "7"}
			""",
			Stats(3, 0, 3, 3, 0));
	}

	/// <summary>A scalar cell takes the text of its last assignment.</summary>
	[Fact]
	public void Extract_ScalarAssignedTwice_KeepsTheLastText()
	{
		AssertVector(
			"""
			textextract 1

			field A  `\S+`

			state Start
					match `a\s+{{A}}`
			""",
			"""
			a first
			a second
			""",
			"""
			{"A": "second"}
			""",
			Stats(2, 0, 2, 1, 0));
	}

	/// <summary>An empty capture overwrites an earlier text, and a record made only of empty texts has no content.</summary>
	[Fact]
	public void Extract_EmptyCaptureAfterText_OverwritesAndLeavesNoContent()
	{
		AssertVector(
			"""
			textextract 1

			field A  `\S*`

			state Start
					match `a\s*{{A}}`
			""",
			"""
			a 1
			a
			""",
			string.Empty,
			Stats(2, 0, 2, 0, 0));
	}

	/// <summary>A field the rule does not reference keeps its cell.</summary>
	[Fact]
	public void Extract_FieldNotReferencedByRule_KeepsItsCell()
	{
		AssertVector(
			"""
			textextract 1

			field A  `\d+`
			field B  `\d+`

			state Start
					match `a\s+{{A}}`
					match `b\s+{{B}}`
					match `go` then emit
			""",
			"""
			a 1
			b 2
			go
			""",
			"""
			{"A": "1", "B": "2"}
			""",
			Stats(3, 0, 3, 1, 0));
	}

	/// <summary>A field the rule does not reference stays empty in the row, and a row has one cell per field in declaration order.</summary>
	[Fact]
	public void Extract_FieldNeverAssigned_AppearsAsEmptyCellInDeclarationOrder()
	{
		// Arrange
		TextExtractTemplate template = Compile(
			"""
			textextract 1

			field Z  `\d+`
			field L  `\d+`  collect
			field A  `\d+`

			state Start
					match `a\s+{{A}}` then emit
			""");

		// Act
		ExtractResult result = template.Extract("a 5\n");

		// Assert
		Assert.True(result.Succeeded);
		ExtractRecord record = Assert.Single(result.Records);
		Assert.Equal(3, record.Count);
		Assert.Equal(["Z", "L", "A"], record.FieldNames.ToArray());
		Assert.Equal(FieldValue.FromText(string.Empty), record[0]);
		Assert.Equal(FieldValue.FromItems([]), record[1]);
		Assert.Equal(FieldValue.FromText("5"), record[2]);
		Assert.False(record[0].IsList);
		Assert.True(record[1].IsList);
	}

	/// <summary>Two rules of a fall-through chain assign the same fields: a scalar keeps the last assignment, a list gets all of them.</summary>
	[Fact]
	public void Extract_FallThroughAssignsSameFieldsTwice_ScalarKeepsLastAndListKeepsAll()
	{
		AssertVector(
			"""
			textextract 1

			field S  `\d`
			field L  `\d`  collect

			state Start
					match `v{{S}}{{L}}` then fall-through
					match `v{{L}}{{S}}`
			""",
			"""
			v12
			""",
			"""
			{"S": "2", "L": ["2", "1"]}
			""",
			Stats(1, 0, 2, 1, 0));
	}

	/// <summary>The unnamed groups of a rule never capture and never shift the captures of the fields (ExplicitCapture, section 4.1 of the TextExtract specification).</summary>
	[Fact]
	public void Extract_RuleWithUnnamedGroups_CapturesOnlyTheReferencedFields()
	{
		AssertVector(
			"""
			textextract 1

			field X  `\d`
			field Y  `[a-z]`

			state Start
					match `(a)(b)(c|d){{X}}(e)?{{Y}}` then emit
			""",
			"""
			abc7ez
			abd8z
			""",
			"""
			{"X": "7", "Y": "z"}
			{"X": "8", "Y": "z"}
			""",
			Stats(2, 0, 2, 2, 0));
	}

	/// <summary>A field fragment is wrapped in one group, so an alternation inside it does not leak into the rest of the rule (section 4.2).</summary>
	[Fact]
	public void Extract_FragmentWithAlternation_IsOneCaptureAndDoesNotLeak()
	{
		AssertVector(
			"""
			textextract 1

			field X  `a|b`

			state Start
					match `{{X}}x` then emit
			""",
			"""
			ax
			bx
			ay
			""",
			"""
			{"X": "a"}
			{"X": "b"}
			""",
			Stats(3, 1, 2, 2, 0));
	}

	/// <summary>A field fragment that needs backtracking into its own group still captures the text that lets the whole rule match.</summary>
	[Fact]
	public void Extract_FragmentThatMustGiveBack_CapturesWhatLetsTheRuleMatch()
	{
		AssertVector(
			"""
			textextract 1

			field X  `\d+`

			state Start
					match `{{X}}5` then emit
			""",
			"""
			1235
			""",
			"""
			{"X": "123"}
			""",
			Stats(1, 0, 1, 1, 0));
	}

	/// <summary>The captured text is taken from the line unchanged: nothing is trimmed or normalized.</summary>
	[Fact]
	public void Extract_CapturedText_IsNotTrimmedOrNormalized()
	{
		AssertVector(
			"""
			textextract 1

			field L  `.*`

			state Start
					match `{{L}}`
			""",
			"  a \t b  \n",
			"""
			{"L": "  a \t b  "}
			""",
			Stats(1, 0, 1, 1, 0));
	}
}
