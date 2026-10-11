// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.TextExtract.Support;
using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.Semantics;

/// <summary>Tests of the <c>collect</c> field option (sections 3.4 and 3.7), with the vector D.3 of Appendix D.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Usage", "xUnit1051:Calls to methods which accept CancellationToken should use TestContext.Current.CancellationToken", Justification = "The extraction under test is synchronous CPU-bound work that observes its token only every 64 lines; the tests of cancellation pass tokens of their own.")]
public sealed class CollectOptionTests
{
	/// <summary>D.3: lists accumulate, are copied at <c>emit</c>, and a carried list keeps growing.</summary>
	[Fact]
	public void Extract_D3_CarriedList_RowsHoldSnapshotsWhileTheListKeepsGrowing()
	{
		AssertVector(
			"""
			textextract 1

			field TAG   `\S+`  collect carry
			field HOST  `\S+`

			at-end discard

			state Start
					match `tag\s+{{TAG}}`
					match `host\s+{{HOST}}` then emit
			""",
			"""
			tag a
			tag b
			host x
			host y
			tag c
			host z
			""",
			"""
			{"TAG": ["a", "b"], "HOST": "x"}
			{"TAG": ["a", "b"], "HOST": "y"}
			{"TAG": ["a", "b", "c"], "HOST": "z"}
			""",
			Stats(6, 0, 6, 3, 0));
	}

	/// <summary>The items of a list are kept in append order and duplicates are kept.</summary>
	[Fact]
	public void Extract_ListWithDuplicates_KeepsAppendOrderAndDuplicates()
	{
		AssertVector(
			"""
			textextract 1

			field TAG   `\S+`  collect
			field HOST  `\S+`

			state Start
					match `tag\s+{{TAG}}`
					match `host\s+{{HOST}}` then emit
			""",
			"""
			tag b
			tag a
			tag b
			host x
			""",
			"""
			{"TAG": ["b", "a", "b"], "HOST": "x"}
			""",
			Stats(4, 0, 4, 1, 0));
	}

	/// <summary>A list that was never assigned is an empty list (not an empty text) in the row.</summary>
	[Fact]
	public void Extract_ListNeverAssigned_IsAnEmptyListInTheRow()
	{
		// Arrange
		TextExtractTemplate template = Compile(
			"""
			textextract 1

			field TAG   `\S+`  collect
			field HOST  `\S+`

			state Start
					match `host\s+{{HOST}}` then emit
			""");

		// Act
		ExtractResult result = template.Extract("host x\n");

		// Assert
		ExtractRecord record = Assert.Single(result.Records);
		Assert.True(record["TAG"].IsList);
		Assert.Empty(record["TAG"].Items);
		Assert.Equal(["""{"TAG": [], "HOST": "x"}"""], Render(result));
	}

	/// <summary>A list that is not carried is cleared by <c>emit</c>, so the next record starts with an empty list.</summary>
	[Fact]
	public void Extract_ListThatIsNotCarried_IsClearedByEmit()
	{
		AssertVector(
			"""
			textextract 1

			field TAG   `\S+`  collect
			field HOST  `\S+`

			state Start
					match `tag\s+{{TAG}}`
					match `host\s+{{HOST}}` then emit
			""",
			"""
			tag a
			host x
			host y
			""",
			"""
			{"TAG": ["a"], "HOST": "x"}
			{"TAG": [], "HOST": "y"}
			""",
			Stats(3, 0, 3, 2, 0));
	}

	/// <summary>A list is cleared by <c>reset</c> and, if carried, kept by it.</summary>
	[Fact]
	public void Extract_ListAndReset_ClearsOnlyTheListThatIsNotCarried()
	{
		AssertVector(
			"""
			textextract 1

			field KEPT  `\S+`  collect carry
			field LOST  `\S+`  collect
			field HOST  `\S+`

			at-end discard

			state Start
					match `kept\s+{{KEPT}}`
					match `lost\s+{{LOST}}`
					match `host\s+{{HOST}}` then emit
					match `clear` then reset
			""",
			"""
			kept a
			lost b
			clear
			host x
			""",
			"""
			{"KEPT": ["a"], "LOST": [], "HOST": "x"}
			""",
			Stats(4, 0, 4, 1, 0));
	}

	/// <summary>The list of a row is a list value and a scalar of another field is a text value, in the same record.</summary>
	[Fact]
	public void Extract_RecordWithListAndScalar_ExposesTheMatchingValueKinds()
	{
		// Arrange
		TextExtractTemplate template = Compile(
			"""
			textextract 1

			field TAG   `\S+`  collect
			field HOST  `\S+`

			state Start
					match `tag\s+{{TAG}}`
					match `host\s+{{HOST}}` then emit
			""");

		// Act
		ExtractResult result = template.Extract("tag a\ntag b\nhost x\n");

		// Assert
		ExtractRecord record = Assert.Single(result.Records);
		Assert.Equal(FieldValue.FromItems(["a", "b"]), record[0]);
		Assert.Equal(FieldValue.FromText("x"), record[1]);
		Assert.NotEqual(FieldValue.FromText("a"), FieldValue.FromItems(["a"]));
	}
}
