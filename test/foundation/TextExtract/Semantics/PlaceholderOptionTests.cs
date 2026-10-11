// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.TextExtract.Support;
using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.Semantics;

/// <summary>
/// Tests of the <c>placeholder</c> field option (sections 3.4, 3.5 and 3.7), with the vectors D.4, D.26, D.29, D.30 and D.31 of
/// Appendix D.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Usage", "xUnit1051:Calls to methods which accept CancellationToken should use TestContext.Current.CancellationToken", Justification = "The extraction under test is synchronous CPU-bound work that observes its token only every 64 lines; the tests of cancellation pass tokens of their own.")]
public sealed class PlaceholderOptionTests
{
	/// <summary>D.4: <c>placeholder</c> stands in for an absent captured item; a list without placeholder stays empty.</summary>
	[Fact]
	public void Extract_D4_AbsentCaptureWithPlaceholder_AppendsThePlaceholderItem()
	{
		AssertVector(
			"""
			textextract 1

			field HOST  `\S+`
			field NOTE  `\S+`  collect placeholder "None"
			field OTHER `\S+`  collect

			state Start
					match `host\s+{{HOST}}(\s+note\s+{{NOTE}})?(\s+other\s+{{OTHER}})?` then emit
			""",
			"""
			host a note n1 other o1
			host b
			""",
			"""
			{"HOST": "a", "NOTE": ["n1"], "OTHER": ["o1"]}
			{"HOST": "b", "NOTE": ["None"], "OTHER": []}
			""",
			Stats(2, 0, 2, 2, 0));
	}

	/// <summary>D.26: <c>placeholder</c> replaces an absent group only; a group that matched the empty text appends the empty text.</summary>
	[Fact]
	public void Extract_D26_GroupThatMatchedEmpty_AppendsEmptyTextNotThePlaceholder()
	{
		AssertVector(
			"""
			textextract 1

			field HOST  `\S+`
			field NOTE  `\S*`  collect placeholder "None"

			state Start
					match `host\s+{{HOST}}(\s+note\s*{{NOTE}})?` then emit
			""",
			"""
			host a note n1
			host b note
			host c
			""",
			"""
			{"HOST": "a", "NOTE": ["n1"]}
			{"HOST": "b", "NOTE": [""]}
			{"HOST": "c", "NOTE": ["None"]}
			""",
			Stats(3, 0, 3, 3, 0));
	}

	/// <summary>D.29: a <c>placeholder</c> item is content.</summary>
	[Fact]
	public void Extract_D29_PlaceholderItem_IsContent()
	{
		AssertVector(
			"""
			textextract 1

			field L  `\S+`  collect placeholder "None"

			state Start
					match `item(\s+{{L}})?` then emit
			""",
			"""
			item a
			item
			""",
			"""
			{"L": ["a"]}
			{"L": ["None"]}
			""",
			Stats(2, 0, 2, 2, 0));
	}

	/// <summary>D.30: a <c>placeholder</c> item satisfies <c>required</c>.</summary>
	[Fact]
	public void Extract_D30_PlaceholderItem_SatisfiesRequired()
	{
		AssertVector(
			"""
			textextract 1

			field HOST  `\S+`
			field TAG   `\S+`  collect required placeholder "None"

			state Start
					match `host\s+{{HOST}}(\s+tag\s+{{TAG}})?` then emit
			""",
			"""
			host a tag x
			host b
			""",
			"""
			{"HOST": "a", "TAG": ["x"]}
			{"HOST": "b", "TAG": ["None"]}
			""",
			Stats(2, 0, 2, 2, 0));
	}

	/// <summary>D.31: an empty <c>placeholder</c> is neither content nor satisfies <c>required</c>.</summary>
	[Fact]
	public void Extract_D31_EmptyPlaceholder_IsNeitherContentNorSatisfiesRequired()
	{
		AssertVector(
			"""
			textextract 1

			field HOST  `\S+`
			field TAG   `\S+`  collect required placeholder ""

			state Start
					match `host\s+{{HOST}}(\s+tag\s+{{TAG}})?` then emit
					match `tag(\s+{{TAG}})?` then emit
			""",
			"""
			host a tag x
			host b
			tag
			""",
			"""
			{"HOST": "a", "TAG": ["x"]}
			""",
			Stats(3, 0, 3, 1, 1));
	}

	/// <summary>A field without a placeholder appends nothing when its group is absent.</summary>
	[Fact]
	public void Extract_AbsentGroupWithoutPlaceholder_AppendsNothing()
	{
		AssertVector(
			"""
			textextract 1

			field HOST  `\S+`
			field TAG   `\S+`  collect

			state Start
					match `host\s+{{HOST}}(\s+tag\s+{{TAG}})?` then emit
			""",
			"""
			host a
			host b tag x
			""",
			"""
			{"HOST": "a", "TAG": []}
			{"HOST": "b", "TAG": ["x"]}
			""",
			Stats(2, 0, 2, 2, 0));
	}

	/// <summary>The placeholder is appended once for each firing of a rule whose group is absent, in order.</summary>
	[Fact]
	public void Extract_PlaceholderOnSeveralFirings_AppendsOneItemPerFiringInOrder()
	{
		AssertVector(
			"""
			textextract 1

			field HOST  `\S+`
			field TAG   `\S+`  collect placeholder "-"

			state Start
					match `tag(\s+{{TAG}})?`
					match `host\s+{{HOST}}` then emit
			""",
			"""
			tag
			tag x
			tag
			host h
			""",
			"""
			{"HOST": "h", "TAG": ["-", "x", "-"]}
			""",
			Stats(4, 0, 4, 1, 0));
	}

	/// <summary>The text of a placeholder is stored as written, with its escapes decoded.</summary>
	[Fact]
	public void Extract_PlaceholderWithEscapes_AppendsTheDecodedText()
	{
		// Arrange
		TextExtractTemplate template = Compile(
			"""
			textextract 1

			field HOST  `\S+`
			field TAG   `\S+`  collect placeholder "a \"b\" \\ c"

			state Start
					match `host\s+{{HOST}}(\s+tag\s+{{TAG}})?` then emit
			""");

		// Act
		ExtractResult result = template.Extract("host a\n");

		// Assert
		ExtractRecord record = Assert.Single(result.Records);
		Assert.Equal(["a \"b\" \\ c"], record["TAG"].Items.ToArray());
		Assert.Equal("a \"b\" \\ c", template.Fields[1].Placeholder);
	}
}
