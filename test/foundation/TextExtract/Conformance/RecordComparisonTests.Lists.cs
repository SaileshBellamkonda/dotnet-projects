// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.Conformance;

public sealed partial class RecordComparisonTests
{
	/// <summary>Rule 3: the text <c>"x"</c> does not equal the list <c>["x"]</c>.</summary>
	[Fact]
	public void FindFirstDifference_TextAgainstList_AreDifferent()
	{
		// Arrange
		RecordModel[] expected = Records(RecordModel.Of(("tags", FieldValue.FromText("x"))));
		RecordModel[] actual = Records(RecordModel.Of(("tags", RecordModel.List("x"))));

		// Act
		string? difference = RecordComparison.FindFirstDifference(expected, actual);

		// Assert
		Assert.Equal("record 1 of 1, key 'tags': expected a text \"x\" but was a list [1 item: \"x\"]", difference);
	}

	/// <summary>Rule 3: the list <c>["x"]</c> does not equal the text <c>"x"</c>.</summary>
	[Fact]
	public void FindFirstDifference_ListAgainstText_AreDifferent()
	{
		// Arrange
		RecordModel[] expected = Records(RecordModel.Of(("tags", RecordModel.List("x"))));
		RecordModel[] actual = Records(RecordModel.Of(("tags", FieldValue.FromText("x"))));

		// Act
		string? difference = RecordComparison.FindFirstDifference(expected, actual);

		// Assert
		Assert.Equal("record 1 of 1, key 'tags': expected a list [1 item: \"x\"] but was a text \"x\"", difference);
	}

	/// <summary>Rules 3 and 6: the empty list is not the empty text, in either direction (a set result holds an empty text for a row without a partner).</summary>
	[Fact]
	public void FindFirstDifference_EmptyListAgainstEmptyText_AreDifferent()
	{
		// Arrange
		RecordModel[] withList = Records(RecordModel.Of(("tags", RecordModel.List())));
		RecordModel[] withText = Records(RecordModel.Of(("tags", FieldValue.FromText(string.Empty))));

		// Act
		string? listExpected = RecordComparison.FindFirstDifference(withList, withText);
		string? textExpected = RecordComparison.FindFirstDifference(withText, withList);

		// Assert
		Assert.Equal("record 1 of 1, key 'tags': expected a list [0 items] but was a text \"\"", listExpected);
		Assert.Equal("record 1 of 1, key 'tags': expected a text \"\" but was a list [0 items]", textExpected);
	}

	/// <summary>Rule 6: a column that is a list in some records and an empty text in others compares record by record, following rules 3 and 5.</summary>
	[Fact]
	public void FindFirstDifference_ColumnThatIsAListInSomeRecordsAndATextInOthers_ComparesRecordByRecord()
	{
		// Arrange
		RecordModel[] expected = Records(
			RecordModel.Of(("tags", RecordModel.List("a", "b"))),
			RecordModel.Of(("tags", FieldValue.FromText(string.Empty))));
		RecordModel[] same = Records(
			RecordModel.Of(("tags", RecordModel.List("a", "b"))),
			RecordModel.Of(("tags", FieldValue.FromText(string.Empty))));
		RecordModel[] swapped = Records(
			RecordModel.Of(("tags", RecordModel.List("a", "b"))),
			RecordModel.Of(("tags", RecordModel.List())));

		// Act
		string? equal = RecordComparison.FindFirstDifference(expected, same);
		string? different = RecordComparison.FindFirstDifference(expected, swapped);

		// Assert
		Assert.Null(equal);
		Assert.Equal("record 2 of 2, key 'tags': expected a text \"\" but was a list [0 items]", different);
	}

	/// <summary>Rule 5: lists compare item by item in order; the first item that differs is numbered from 1.</summary>
	[Fact]
	public void FindFirstDifference_ListsInAnotherOrder_NamesTheFirstItemThatDiffers()
	{
		// Arrange
		RecordModel[] expected = Records(RecordModel.Of(("tags", RecordModel.List("a", "b", "c"))));
		RecordModel[] actual = Records(RecordModel.Of(("tags", RecordModel.List("a", "c", "b"))));

		// Act
		string? difference = RecordComparison.FindFirstDifference(expected, actual);

		// Assert
		Assert.Equal("record 1 of 1, key 'tags': list item 2 expected \"b\" but was \"c\" (first difference at character 0)", difference);
	}

	/// <summary>Rule 5: lists must have the same length; the first extra item is shown.</summary>
	[Fact]
	public void FindFirstDifference_ListWithExtraItem_ReportsTheLengthsAndTheExtraItem()
	{
		// Arrange
		RecordModel[] expected = Records(RecordModel.Of(("tags", RecordModel.List("a"))));
		RecordModel[] actual = Records(RecordModel.Of(("tags", RecordModel.List("a", "b"))));

		// Act
		string? difference = RecordComparison.FindFirstDifference(expected, actual);

		// Assert
		Assert.Equal("record 1 of 1, key 'tags': expected a list of 1 items but was a list of 2 items; the first extra item is \"b\"", difference);
	}

	/// <summary>Rule 5: lists must have the same length; the first missing item is shown.</summary>
	[Fact]
	public void FindFirstDifference_ListWithMissingItem_ReportsTheLengthsAndTheMissingItem()
	{
		// Arrange
		RecordModel[] expected = Records(RecordModel.Of(("tags", RecordModel.List("a", "b"))));
		RecordModel[] actual = Records(RecordModel.Of(("tags", RecordModel.List("a"))));

		// Act
		string? difference = RecordComparison.FindFirstDifference(expected, actual);

		// Assert
		Assert.Equal("record 1 of 1, key 'tags': expected a list of 2 items but was a list of 1 items; the first missing item is \"b\"", difference);
	}
}
