// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.TextExtract.Support;
using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.Semantics;

/// <summary>Tests of the end-of-input handling and the <c>at-end</c> policy (sections 2.5.2 and 3.8), with the vectors D.13 and D.25 of Appendix D.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Usage", "xUnit1051:Calls to methods which accept CancellationToken should use TestContext.Current.CancellationToken", Justification = "The extraction under test is synchronous CPU-bound work that observes its token only every 64 lines; the tests of cancellation pass tokens of their own.")]
public sealed class EndOfInputTests
{
	/// <summary>D.13: <c>at-end discard</c> leaves the pending record unemitted.</summary>
	[Fact]
	public void Extract_D13_AtEndDiscard_NeverEmitsThePendingRecord()
	{
		AssertVector(
			"""
			textextract 1

			field N  `\d+`

			at-end discard

			state Start
					match `n\s+{{N}}`
			""",
			"""
			n 1
			""",
			string.Empty,
			Stats(1, 0, 1, 0, 0));
	}

	/// <summary>D.13 without the <c>at-end</c> line: the record <c>{"N": "1"}</c> appears.</summary>
	[Fact]
	public void Extract_D13WithoutAtEnd_EmitsThePendingRecord()
	{
		AssertVector(
			"""
			textextract 1

			field N  `\d+`

			state Start
					match `n\s+{{N}}`
			""",
			"""
			n 1
			""",
			"""
			{"N": "1"}
			""",
			Stats(1, 0, 1, 1, 0));
	}

	/// <summary>D.25: a carried cell gives the pending record content at the end of the input.</summary>
	[Fact]
	public void Extract_D25_CarriedCell_GivesThePendingRecordContentAtTheEnd()
	{
		AssertVector(
			"""
			textextract 1

			field SITE  `\S+`  carry
			field HOST  `\S+`

			state Start
					match `site\s+{{SITE}}`
					match `host\s+{{HOST}}` then emit
			""",
			"""
			site east
			host a
			""",
			"""
			{"SITE": "east", "HOST": "a"}
			{"SITE": "east", "HOST": ""}
			""",
			Stats(2, 0, 2, 2, 0));
	}

	/// <summary>D.25 with <c>at-end discard</c>: the trailing record produced by the carried cell is not emitted.</summary>
	[Fact]
	public void Extract_D25WithAtEndDiscard_DoesNotEmitTheTrailingRecord()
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
			""",
			"""
			{"SITE": "east", "HOST": "a"}
			""",
			Stats(2, 0, 2, 1, 0));
	}

	/// <summary>An explicit <c>at-end emit</c> behaves exactly like the default.</summary>
	[Fact]
	public void Extract_ExplicitAtEndEmit_BehavesLikeTheDefault()
	{
		AssertVector(
			"""
			textextract 1

			field N  `\d+`

			at-end emit

			state Start
					match `n\s+{{N}}`
			""",
			"""
			n 1
			""",
			"""
			{"N": "1"}
			""",
			Stats(1, 0, 1, 1, 0));
	}

	/// <summary>The <c>at-end</c> directive may stand after the states and still applies.</summary>
	[Fact]
	public void Extract_AtEndDeclaredAfterTheStates_StillApplies()
	{
		AssertVector(
			"""
			textextract 1

			field N  `\d+`

			state Start
					match `n\s+{{N}}`

			at-end discard
			""",
			"""
			n 1
			""",
			string.Empty,
			Stats(1, 0, 1, 0, 0));
	}

	/// <summary>The policy of the template is exposed as <see cref="TextExtractTemplate.AtEnd"/> and matches what a run does.</summary>
	[Fact]
	public void AtEnd_OfTemplates_ReflectsTheDeclaredPolicy()
	{
		// Arrange
		TextExtractTemplate defaulted = Compile("textextract 1\nfield N `\\d+`\nstate Start\n  match `{{N}}`\n");
		TextExtractTemplate discarding = Compile("textextract 1\nfield N `\\d+`\nat-end discard\nstate Start\n  match `{{N}}`\n");

		// Act
		ExtractResult defaultedResult = defaulted.Extract("5\n");
		ExtractResult discardingResult = discarding.Extract("5\n");

		// Assert
		Assert.Equal(AtEndBehavior.Emit, defaulted.AtEnd);
		Assert.Equal(AtEndBehavior.Discard, discarding.AtEnd);
		Assert.Single(defaultedResult.Records);
		Assert.Empty(discardingResult.Records);
	}

	/// <summary>The end-of-input <c>emit</c> counts a pending record with content and an unsatisfied <c>required</c> field as suppressed.</summary>
	[Fact]
	public void Extract_PendingRecordWithUnsatisfiedRequiredAtTheEnd_IsSuppressed()
	{
		AssertVector(
			"""
			textextract 1

			field A  `\S+`  required
			field B  `\S+`

			state Start
					match `a\s+{{A}}` then emit
					match `b\s+{{B}}`
			""",
			"""
			a 1
			b 2
			""",
			"""
			{"A": "1", "B": ""}
			""",
			Stats(2, 0, 2, 1, 1));
	}

	/// <summary>With nothing pending, the end-of-input handling adds nothing and counts nothing.</summary>
	[Fact]
	public void Extract_NothingPendingAtTheEnd_AddsNothing()
	{
		AssertVector(
			"""
			textextract 1

			field A  `\S+`

			state Start
					match `a\s+{{A}}` then emit
			""",
			"""
			a 1
			""",
			"""
			{"A": "1"}
			""",
			Stats(1, 0, 1, 1, 0));
	}

	/// <summary><c>finish</c> together with <c>at-end discard</c> leaves the pending record unemitted.</summary>
	[Fact]
	public void Extract_FinishWithAtEndDiscard_DoesNotEmit()
	{
		AssertVector(
			"""
			textextract 1

			field A  `\S+`

			at-end discard

			state Start
					match `a\s+{{A}}`
					match `end` then finish
			""",
			"""
			a 1
			end
			a 2
			""",
			string.Empty,
			Stats(2, 0, 2, 0, 0));
	}

	/// <summary>The end-of-input handling runs once and a second extraction over the same template starts clean.</summary>
	[Fact]
	public void Extract_SameTemplateTwice_EachRunHandlesItsOwnEnd()
	{
		// Arrange
		TextExtractTemplate template = Compile(
			"""
			textextract 1

			field N  `\d+`

			state Start
					match `n\s+{{N}}`
			""");

		// Act
		ExtractResult first = template.Extract("n 1\n");
		ExtractResult second = template.Extract("n 2\n");

		// Assert
		Assert.Equal(["""{"N": "1"}"""], Render(first));
		Assert.Equal(["""{"N": "2"}"""], Render(second));
	}
}
