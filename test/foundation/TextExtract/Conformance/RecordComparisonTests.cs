// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.Conformance;

/// <summary>
/// Tests of the equality of section 11.3 of the TextExtract internals specification (<see cref="RecordComparison"/>), rules 1 to 6: sequences of records in order and of the
/// same length, the keys after lower-casing with the invariant culture, a text is not a list, ordinal texts without trimming or case
/// folding, lists item by item, an absent item read as <c>None</c>; and of the line that reports the first difference.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RecordComparisonTests
{
	private static RecordModel Row(params ReadOnlySpan<(string Name, string Text)> cells)
	{
		List<KeyValuePair<string, FieldValue>> pairs = new(cells.Length);
		foreach ((string name, string text) in cells)
		{
			pairs.Add(new KeyValuePair<string, FieldValue>(name, FieldValue.FromText(text)));
		}

		return RecordModel.Create(pairs);
	}

	private static RecordModel[] Records(params ReadOnlySpan<RecordModel> records)
	{
		return records.ToArray();
	}

	/// <summary>Rule 1: a result with zero records equals another with zero records.</summary>
	[Fact]
	public void FindFirstDifference_ZeroRecordsAgainstZeroRecords_IsEqual()
	{
		// Arrange
		RecordModel[] expected = [];
		RecordModel[] actual = [];

		// Act
		string? difference = RecordComparison.FindFirstDifference(expected, actual);

		// Assert
		Assert.Null(difference);
		Assert.True(RecordComparison.AreEqual(expected, actual));
	}

	/// <summary>Rule 1: a result with zero records equals only another with zero records; the extra record is shown.</summary>
	[Fact]
	public void FindFirstDifference_ZeroRecordsAgainstOne_ReportsTheCountsAndTheExtraRecord()
	{
		// Arrange
		RecordModel[] expected = [];
		RecordModel[] actual = Records(Row(("name", "bob")));

		// Act
		string? difference = RecordComparison.FindFirstDifference(expected, actual);

		// Assert
		Assert.Equal("expected 0 records but got 1; the first extra record is record 1 {name=\"bob\"}", difference);
		Assert.False(RecordComparison.AreEqual(expected, actual));
	}

	/// <summary>Rule 1: the number of records must match; a missing record is shown.</summary>
	[Fact]
	public void FindFirstDifference_FewerRecordsThanExpected_ReportsTheFirstMissingRecord()
	{
		// Arrange
		RecordModel[] expected = Records(Row(("name", "a")), Row(("name", "b")), Row(("name", "c")));
		RecordModel[] actual = Records(Row(("name", "a")), Row(("name", "b")));

		// Act
		string? difference = RecordComparison.FindFirstDifference(expected, actual);

		// Assert
		Assert.Equal("expected 3 records but got 2; the first missing record is record 3 {name=\"c\"}", difference);
		Assert.False(RecordComparison.AreEqual(expected, actual));
	}

	/// <summary>Rule 1: the number of records must match; an extra record at the end is shown.</summary>
	[Fact]
	public void FindFirstDifference_MoreRecordsThanExpected_ReportsTheFirstExtraRecord()
	{
		// Arrange
		RecordModel[] expected = Records(Row(("name", "a")));
		RecordModel[] actual = Records(Row(("name", "a")), Row(("name", "b")));

		// Act
		string? difference = RecordComparison.FindFirstDifference(expected, actual);

		// Assert
		Assert.Equal("expected 1 records but got 2; the first extra record is record 2 {name=\"b\"}", difference);
	}

	/// <summary>Rule 1: the order of the records is significant; the first record that differs is named.</summary>
	[Fact]
	public void FindFirstDifference_RecordsInAnotherOrder_ReportsTheFirstRecordThatDiffers()
	{
		// Arrange
		RecordModel[] expected = Records(Row(("name", "a")), Row(("name", "b")));
		RecordModel[] actual = Records(Row(("name", "b")), Row(("name", "a")));

		// Act
		string? difference = RecordComparison.FindFirstDifference(expected, actual);

		// Assert
		Assert.Equal("record 1 of 2, key 'name': expected \"a\" but was \"b\" (first difference at character 0)", difference);
		Assert.False(RecordComparison.AreEqual(expected, actual));
	}

	/// <summary>A difference inside the common part is reported even when the counts differ too, with a note about the counts.</summary>
	[Fact]
	public void FindFirstDifference_DifferentRecordAndDifferentCount_ReportsTheRecordAndNotesTheCounts()
	{
		// Arrange
		RecordModel[] expected = Records(Row(("name", "a")), Row(("name", "b")), Row(("name", "c")));
		RecordModel[] actual = Records(Row(("name", "a")), Row(("name", "x")));

		// Act
		string? difference = RecordComparison.FindFirstDifference(expected, actual);

		// Assert
		Assert.Equal("record 2 of 3, key 'name': expected \"b\" but was \"x\" (first difference at character 0) (the record counts also differ: expected 3, actual 2)", difference);
	}

	/// <summary>Rule 2: the order of the keys is not significant.</summary>
	[Fact]
	public void FindFirstDifference_KeysInAnotherOrder_IsEqual()
	{
		// Arrange
		RecordModel[] expected = Records(Row(("name", "a"), ("port", "1")));
		RecordModel[] actual = Records(Row(("port", "1"), ("name", "a")));

		// Act
		string? difference = RecordComparison.FindFirstDifference(expected, actual);

		// Assert
		Assert.Null(difference);
	}

	/// <summary>Rule 2: the key sets must be identical; a key the actual record lacks is named.</summary>
	[Fact]
	public void FindFirstDifference_KeyMissingFromTheActualRecord_NamesTheKey()
	{
		// Arrange
		RecordModel[] expected = Records(Row(("name", "a"), ("port", "1")));
		RecordModel[] actual = Records(Row(("name", "a")));

		// Act
		string? difference = RecordComparison.FindFirstDifference(expected, actual);

		// Assert
		Assert.Equal("record 1 of 1, key 'port' is missing; expected \"1\"", difference);
	}

	/// <summary>Rule 2: the key sets must be identical; a key the expected record lacks is named.</summary>
	[Fact]
	public void FindFirstDifference_KeyNotExpected_NamesTheKey()
	{
		// Arrange
		RecordModel[] expected = Records(Row(("name", "a")));
		RecordModel[] actual = Records(Row(("name", "a"), ("port", "1")));

		// Act
		string? difference = RecordComparison.FindFirstDifference(expected, actual);

		// Assert
		Assert.Equal("record 1 of 1, key 'port' is not expected; got \"1\"", difference);
	}

	/// <summary>Rule 2: a key with another name is a different key even when the values agree; the first one in ordinal order is named.</summary>
	[Fact]
	public void FindFirstDifference_DifferentKeyNames_NamesTheFirstKeyInOrdinalOrder()
	{
		// Arrange
		RecordModel[] expected = Records(Row(("name", "a")));
		RecordModel[] actual = Records(Row(("title", "a")));

		// Act
		string? difference = RecordComparison.FindFirstDifference(expected, actual);

		// Assert
		Assert.Equal("record 1 of 1, key 'name' is missing; expected \"a\"", difference);
	}

	/// <summary>Rule 2: the names are compared after lower-casing, so keys that differ only in case are the same key.</summary>
	[Fact]
	public void FindFirstDifference_KeysDifferingOnlyInCase_AreEqual()
	{
		// Arrange
		RecordModel[] expected = Records(Row(("Name", "a"), ("PORT", "1")));
		RecordModel[] actual = Records(Row(("NAME", "a"), ("port", "1")));

		// Act
		string? difference = RecordComparison.FindFirstDifference(expected, actual);

		// Assert
		Assert.Null(difference);
	}

	/// <summary>Rule 2: lower-casing uses the invariant culture; the culture of the thread does not change which keys are equal.</summary>
	[Fact]
	public void FindFirstDifference_UnderATurkishCulture_LowerCasesWithTheInvariantCulture()
	{
		// Arrange
		CultureInfo turkish = CultureOrInvariant("tr-TR");
		if (ReferenceEquals(turkish, CultureInfo.InvariantCulture))
		{
			Assert.Skip("The culture tr-TR is not available on this platform.");
		}

		CultureInfo previous = CultureInfo.CurrentCulture;
		try
		{
			CultureInfo.CurrentCulture = turkish;
			RecordModel[] expected = Records(Row(("TITLE", "a")));
			RecordModel[] actual = Records(Row(("title", "a")));

			// Act
			string? difference = RecordComparison.FindFirstDifference(expected, actual);

			// Assert
			Assert.Null(difference);
		}
		finally
		{
			CultureInfo.CurrentCulture = previous;
		}
	}

	/// <summary>Rule 4: no case folding of values.</summary>
	[Fact]
	public void FindFirstDifference_ValuesDifferingOnlyInCase_AreDifferent()
	{
		// Arrange
		RecordModel[] expected = Records(Row(("name", "Gi0/1")));
		RecordModel[] actual = Records(Row(("name", "gi0/1")));

		// Act
		string? difference = RecordComparison.FindFirstDifference(expected, actual);

		// Assert
		Assert.Equal("record 1 of 1, key 'name': expected \"Gi0/1\" but was \"gi0/1\" (first difference at character 0)", difference);
	}

	/// <summary>Rule 4: no trimming; a trailing blank, a leading blank and a tab all make a difference, and a value that is a prefix of the other differs at its end.</summary>
	/// <param name="expectedText">The expected text.</param>
	/// <param name="actualText">The actual text.</param>
	[Theory]
	[InlineData("a", "a ")]
	[InlineData("a ", "a")]
	[InlineData("a", " a")]
	[InlineData("a b", "a\tb")]
	[InlineData("", " ")]
	[InlineData("a", "a\r")]
	public void FindFirstDifference_TextsDifferingInBlanks_AreDifferent(string expectedText, string actualText)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(expectedText);
		ArgumentNullException.ThrowIfNull(actualText);
		RecordModel[] expected = Records(Row(("name", expectedText)));
		RecordModel[] actual = Records(Row(("name", actualText)));

		// Act
		string? difference = RecordComparison.FindFirstDifference(expected, actual);

		// Assert
		Assert.NotNull(difference);
		Assert.StartsWith("record 1 of 1, key 'name': expected ", difference, StringComparison.Ordinal);
	}

	/// <summary>Rule 4: no normalization; a precomposed character is not its decomposed form.</summary>
	[Fact]
	public void FindFirstDifference_PrecomposedAgainstDecomposedCharacter_AreDifferent()
	{
		// Arrange
		RecordModel[] expected = Records(Row(("name", "café")));
		RecordModel[] actual = Records(Row(("name", "café")));

		// Act
		string? difference = RecordComparison.FindFirstDifference(expected, actual);

		// Assert
		Assert.Equal("record 1 of 1, key 'name': expected \"café\" but was \"café\" (first difference at character 3)", difference);
	}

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

	/// <summary>Rule 5: an absent item (a null text) is read as the text <c>None</c>; it equals the text, not another spelling.</summary>
	[Fact]
	public void FindFirstDifference_AbsentItem_IsReadAsTheTextNone()
	{
		// Arrange
		RecordModel[] expected = Records(RecordModel.Of(("tags", RecordModel.List("a", "None"))));
		RecordModel[] absent = Records(RecordModel.Of(("tags", RecordModel.List("a", null))));
		RecordModel[] lowerCase = Records(RecordModel.Of(("tags", RecordModel.List("a", "none"))));

		// Act
		string? equal = RecordComparison.FindFirstDifference(expected, absent);
		string? different = RecordComparison.FindFirstDifference(expected, lowerCase);

		// Assert
		Assert.Null(equal);
		Assert.Equal("record 1 of 1, key 'tags': list item 2 expected \"None\" but was \"none\" (first difference at character 0)", different);
	}

	/// <summary>Equal lists and equal texts of several records, built independently, are equal.</summary>
	[Fact]
	public void FindFirstDifference_EqualRecordsWithTextsAndLists_IsEqual()
	{
		// Arrange
		RecordModel[] expected =
		[
			RecordModel.Of(("name", FieldValue.FromText("a")), ("tags", RecordModel.List("x", "y")), ("empty", FieldValue.FromText(string.Empty))),
			RecordModel.Of(("name", FieldValue.FromText("b")), ("tags", RecordModel.List()), ("empty", FieldValue.FromText(string.Empty))),
		];
		RecordModel[] actual =
		[
			RecordModel.Of(("EMPTY", FieldValue.FromText(string.Empty)), ("NAME", FieldValue.FromText("a")), ("TAGS", RecordModel.List("x", "y"))),
			RecordModel.Of(("EMPTY", FieldValue.FromText(string.Empty)), ("NAME", FieldValue.FromText("b")), ("TAGS", RecordModel.List())),
		];

		// Act
		string? difference = RecordComparison.FindFirstDifference(expected, actual);

		// Assert
		Assert.Null(difference);
	}

	/// <summary>A long text that differs deep inside is reported as a short window around the first differing character, never whole.</summary>
	[Fact]
	public void FindFirstDifference_LongTexts_ReportsAShortWindowAroundTheFirstDifference()
	{
		// Arrange
		string expectedText = new string('a', 500) + "X" + new string('b', 500);
		string actualText = new string('a', 500) + "Y" + new string('b', 500);
		RecordModel[] expected = Records(Row(("name", expectedText)));
		RecordModel[] actual = Records(Row(("name", actualText)));

		// Act
		string? difference = RecordComparison.FindFirstDifference(expected, actual);

		// Assert
		Assert.NotNull(difference);
		Assert.True(difference.Length < 250, "The message is " + Inv(difference.Length) + " characters long.");
		Assert.Contains("(first difference at character 500)", difference, StringComparison.Ordinal);
		Assert.Contains("...", difference, StringComparison.Ordinal);
		Assert.Contains("X", difference, StringComparison.Ordinal);
		Assert.Contains("Y", difference, StringComparison.Ordinal);
	}

	/// <summary>A long list is summarized by its length and its first items.</summary>
	[Fact]
	public void FindFirstDifference_LongListAgainstText_SummarizesTheList()
	{
		// Arrange
		RecordModel[] expected = Records(RecordModel.Of(("tags", RecordModel.List("a", "b", "c", "d", "e"))));
		RecordModel[] actual = Records(RecordModel.Of(("tags", FieldValue.FromText("a"))));

		// Act
		string? difference = RecordComparison.FindFirstDifference(expected, actual);

		// Assert
		Assert.Equal("record 1 of 1, key 'tags': expected a list [5 items: \"a\", \"b\", \"c\", ...] but was a text \"a\"", difference);
	}

	/// <summary>Control characters are written as escapes, so that a message stays on one line.</summary>
	[Fact]
	public void FindFirstDifference_TextsWithControlCharacters_AreEscapedInTheMessage()
	{
		// Arrange
		RecordModel[] expected = Records(Row(("name", "a\r\nb\t\"c\"\\")));
		RecordModel[] actual = Records(Row(("name", "a\r\nb\t\"c\"\\ ")));

		// Act
		string? difference = RecordComparison.FindFirstDifference(expected, actual);

		// Assert
		Assert.NotNull(difference);
		Assert.DoesNotContain("\r", difference, StringComparison.Ordinal);
		Assert.DoesNotContain("\n", difference, StringComparison.Ordinal);
		Assert.DoesNotContain("\t", difference, StringComparison.Ordinal);
		Assert.Contains("\"a\\r\\nb\\t\\\"c\\\"\\\\\"", difference, StringComparison.Ordinal);
	}

	/// <summary>The sequences are checked for null.</summary>
	[Fact]
	public void FindFirstDifference_NullSequence_Throws()
	{
		// Arrange
		RecordModel[] records = [];

		// Act & Assert
		Assert.Throws<ArgumentNullException>(() => RecordComparison.FindFirstDifference(null!, records));
		Assert.Throws<ArgumentNullException>(() => RecordComparison.FindFirstDifference(records, null!));
	}
}
