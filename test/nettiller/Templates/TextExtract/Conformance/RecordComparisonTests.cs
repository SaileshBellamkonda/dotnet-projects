// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract.Conformance;

/// <summary>
/// Tests of the comparison between the expected records of a fixture and the records of the parser: the count and the order of the records, the
/// key sets, the kind of a value, and the texts and the lists, with a report that names the record and the key.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RecordComparisonTests
{
	private static ExpectedRecord Expect(params ReadOnlySpan<(string Name, FieldValue Value)> cells) => ExpectedRecord.Of(cells);

	private static FieldValue Text(string text) => FieldValue.FromText(text);

	private static FieldValue Items(params IReadOnlyList<string> items) => FieldValue.FromItems(items);

	/// <summary>Records with the same keys, texts and lists are equal.</summary>
	[Fact]
	public void FindFirstDifference_EqualRecords_ReturnsNull()
	{
		// Arrange
		ExpectedRecord[] expected = [Expect(("name", Text("a")), ("ips", Items("1", "2"))), Expect(("name", Text("b")), ("ips", Items()))];
		ParsedRecord[] actual =
		[
			ParsedRecords.Of(new Dictionary<string, string> { ["name"] = "a" }, new Dictionary<string, IReadOnlyList<string>> { ["ips"] = ["1", "2"] }),
			ParsedRecords.Of(new Dictionary<string, string> { ["name"] = "b" }, new Dictionary<string, IReadOnlyList<string>> { ["ips"] = [] }),
		];

		// Act
		string? difference = RecordComparison.FindFirstDifference(expected, actual);

		// Assert
		Assert.Null(difference);
		Assert.True(RecordComparison.AreEqual(expected, actual));
	}

	/// <summary>Two empty sequences are equal.</summary>
	[Fact]
	public void FindFirstDifference_NoRecordsOnBothSides_ReturnsNull()
	{
		// Arrange & Act
		string? difference = RecordComparison.FindFirstDifference([], []);

		// Assert
		Assert.Null(difference);
	}

	/// <summary>The order of the keys of a record does not matter.</summary>
	[Fact]
	public void FindFirstDifference_KeysInAnotherOrder_ReturnsNull()
	{
		// Arrange
		ExpectedRecord[] expected = [Expect(("b", Text("2")), ("a", Text("1")))];
		ParsedRecord[] actual = [ParsedRecords.Scalars(("a", "1"), ("b", "2"))];

		// Act
		string? difference = RecordComparison.FindFirstDifference(expected, actual);

		// Assert
		Assert.Null(difference);
	}

	/// <summary>A key that the parser did not return is reported by name, with the record.</summary>
	[Fact]
	public void FindFirstDifference_KeyMissingFromTheParser_NamesTheRecordAndTheKey()
	{
		// Arrange
		ExpectedRecord[] expected = [Expect(("a", Text("1"))), Expect(("a", Text("1")), ("b", Text("2")))];
		ParsedRecord[] actual = [ParsedRecords.Scalars(("a", "1")), ParsedRecords.Scalars(("a", "1"))];

		// Act
		string? difference = RecordComparison.FindFirstDifference(expected, actual);

		// Assert
		Assert.NotNull(difference);
		Assert.StartsWith("record 2 of 2, key 'b' is missing", difference, StringComparison.Ordinal);
	}

	/// <summary>A key that the parser returned and the fixture does not expect is reported by name.</summary>
	[Fact]
	public void FindFirstDifference_KeyThatIsNotExpected_NamesTheRecordAndTheKey()
	{
		// Arrange
		ExpectedRecord[] expected = [Expect(("a", Text("1")))];
		ParsedRecord[] actual = [ParsedRecords.Scalars(("a", "1"), ("extra", "x"))];

		// Act
		string? difference = RecordComparison.FindFirstDifference(expected, actual);

		// Assert
		Assert.NotNull(difference);
		Assert.StartsWith("record 1 of 1, key 'extra' is not expected", difference, StringComparison.Ordinal);
	}

	/// <summary>The keys of the parser must be lower case: an upper-case key is neither the expected one nor ignored.</summary>
	[Fact]
	public void FindFirstDifference_UpperCaseKeyFromTheParser_IsReportedAsMissingAndUnexpected()
	{
		// Arrange
		ExpectedRecord[] expected = [Expect(("name", Text("a")))];
		ParsedRecord[] actual = [ParsedRecords.Scalars(("NAME", "a"))];

		// Act
		string? difference = RecordComparison.FindFirstDifference(expected, actual);

		// Assert
		Assert.NotNull(difference);
		Assert.Contains("key 'NAME' is not expected", difference, StringComparison.Ordinal);
	}

	/// <summary>A text that differs is reported with the key and the position of the first differing character.</summary>
	[Fact]
	public void FindFirstDifference_TextThatDiffers_NamesTheKeyAndThePosition()
	{
		// Arrange
		ExpectedRecord[] expected = [Expect(("name", Text("router-1")))];
		ParsedRecord[] actual = [ParsedRecords.Scalars(("name", "router-2"))];

		// Act
		string? difference = RecordComparison.FindFirstDifference(expected, actual);

		// Assert
		Assert.NotNull(difference);
		Assert.StartsWith("record 1 of 1, key 'name': expected \"router-1\" but was \"router-2\"", difference, StringComparison.Ordinal);
		Assert.Contains("first difference at character 7", difference, StringComparison.Ordinal);
	}

	/// <summary>Texts are compared ordinally: a difference in case or in trailing white space is a difference.</summary>
	[Theory]
	[InlineData("Up", "up")]
	[InlineData("up", "up ")]
	[InlineData("", " ")]
	public void FindFirstDifference_TextsThatDifferInCaseOrWhiteSpace_AreDifferent(string expectedText, string actualText)
	{
		// Arrange
		ExpectedRecord[] expected = [Expect(("state", Text(expectedText)))];
		ParsedRecord[] actual = [ParsedRecords.Scalars(("state", actualText))];

		// Act
		string? difference = RecordComparison.FindFirstDifference(expected, actual);

		// Assert
		Assert.NotNull(difference);
		Assert.Contains("key 'state'", difference, StringComparison.Ordinal);
	}

	/// <summary>A list item that differs is reported with the key and the number of the item.</summary>
	[Fact]
	public void FindFirstDifference_ListItemThatDiffers_NamesTheKeyAndTheItem()
	{
		// Arrange
		ExpectedRecord[] expected = [Expect(("ips", Items("10.0.0.1", "10.0.0.2")))];
		ParsedRecord[] actual = [ParsedRecords.List("ips", "10.0.0.1", "10.0.0.9")];

		// Act
		string? difference = RecordComparison.FindFirstDifference(expected, actual);

		// Assert
		Assert.NotNull(difference);
		Assert.StartsWith("record 1 of 1, key 'ips': list item 2 ", difference, StringComparison.Ordinal);
	}

	/// <summary>A list with an extra item is reported with the length of both lists.</summary>
	[Fact]
	public void FindFirstDifference_ListWithAnExtraItem_NamesTheKeyAndBothLengths()
	{
		// Arrange
		ExpectedRecord[] expected = [Expect(("ips", Items("a")))];
		ParsedRecord[] actual = [ParsedRecords.List("ips", "a", "b")];

		// Act
		string? difference = RecordComparison.FindFirstDifference(expected, actual);

		// Assert
		Assert.NotNull(difference);
		Assert.Contains("key 'ips': expected a list of 1 items but was a list of 2 items", difference, StringComparison.Ordinal);
		Assert.Contains("the first extra item is \"b\"", difference, StringComparison.Ordinal);
	}

	/// <summary>A list with a missing item is reported with the length of both lists.</summary>
	[Fact]
	public void FindFirstDifference_ListWithAMissingItem_NamesTheKeyAndBothLengths()
	{
		// Arrange
		ExpectedRecord[] expected = [Expect(("ips", Items("a", "b")))];
		ParsedRecord[] actual = [ParsedRecords.List("ips", "a")];

		// Act
		string? difference = RecordComparison.FindFirstDifference(expected, actual);

		// Assert
		Assert.NotNull(difference);
		Assert.Contains("key 'ips': expected a list of 2 items but was a list of 1 items", difference, StringComparison.Ordinal);
		Assert.Contains("the first missing item is \"b\"", difference, StringComparison.Ordinal);
	}

	/// <summary>The order of the items of a list is significant.</summary>
	[Fact]
	public void FindFirstDifference_ListItemsInAnotherOrder_AreDifferent()
	{
		// Arrange
		ExpectedRecord[] expected = [Expect(("ips", Items("a", "b")))];
		ParsedRecord[] actual = [ParsedRecords.List("ips", "b", "a")];

		// Act
		string? difference = RecordComparison.FindFirstDifference(expected, actual);

		// Assert
		Assert.NotNull(difference);
		Assert.Contains("list item 1", difference, StringComparison.Ordinal);
	}

	/// <summary>A list is not a text: a list with one item does not equal the text of that item, in both directions.</summary>
	[Fact]
	public void FindFirstDifference_TextWhereAListIsExpected_IsDifferentInBothDirections()
	{
		// Arrange
		ExpectedRecord[] expectedList = [Expect(("k", Items("x")))];
		ExpectedRecord[] expectedText = [Expect(("k", Text("x")))];
		ParsedRecord[] actualText = [ParsedRecords.Scalars(("k", "x"))];
		ParsedRecord[] actualList = [ParsedRecords.List("k", "x")];

		// Act
		string? listExpected = RecordComparison.FindFirstDifference(expectedList, actualText);
		string? textExpected = RecordComparison.FindFirstDifference(expectedText, actualList);

		// Assert
		Assert.NotNull(listExpected);
		Assert.Contains("key 'k': expected a list", listExpected, StringComparison.Ordinal);
		Assert.NotNull(textExpected);
		Assert.Contains("key 'k': expected a text", textExpected, StringComparison.Ordinal);
	}

	/// <summary>The empty list is not the empty text.</summary>
	[Fact]
	public void FindFirstDifference_EmptyTextWhereAnEmptyListIsExpected_IsDifferent()
	{
		// Arrange
		ExpectedRecord[] expected = [Expect(("k", Items()))];
		ParsedRecord[] actual = [ParsedRecords.Scalars(("k", string.Empty))];

		// Act
		string? difference = RecordComparison.FindFirstDifference(expected, actual);

		// Assert
		Assert.NotNull(difference);
		Assert.Contains("key 'k': expected a list", difference, StringComparison.Ordinal);
	}

	/// <summary>A key that is in both maps of a record is a defect of the parser and is reported as such.</summary>
	[Fact]
	public void FindFirstDifference_KeyInBothMapsOfTheRecord_IsReported()
	{
		// Arrange
		ExpectedRecord[] expected = [Expect(("k", Text("x")))];
		ParsedRecord[] actual =
		[
			ParsedRecords.Of(new Dictionary<string, string> { ["k"] = "x" }, new Dictionary<string, IReadOnlyList<string>> { ["k"] = ["x"] }),
		];

		// Act
		string? difference = RecordComparison.FindFirstDifference(expected, actual);

		// Assert
		Assert.NotNull(difference);
		Assert.Contains("key 'k' is in both Values and ListValues", difference, StringComparison.Ordinal);
	}

	/// <summary>The order of the records is significant.</summary>
	[Fact]
	public void FindFirstDifference_RecordsInAnotherOrder_NamesTheFirstRecord()
	{
		// Arrange
		ExpectedRecord[] expected = [Expect(("n", Text("1"))), Expect(("n", Text("2")))];
		ParsedRecord[] actual = [ParsedRecords.Scalars(("n", "2")), ParsedRecords.Scalars(("n", "1"))];

		// Act
		string? difference = RecordComparison.FindFirstDifference(expected, actual);

		// Assert
		Assert.NotNull(difference);
		Assert.StartsWith("record 1 of 2, key 'n'", difference, StringComparison.Ordinal);
	}

	/// <summary>More records than expected is reported with both counts and the first extra record.</summary>
	[Fact]
	public void FindFirstDifference_MoreRecordsThanExpected_NamesTheFirstExtraRecord()
	{
		// Arrange
		ExpectedRecord[] expected = [Expect(("n", Text("1")))];
		ParsedRecord[] actual = [ParsedRecords.Scalars(("n", "1")), ParsedRecords.Scalars(("n", "2"))];

		// Act
		string? difference = RecordComparison.FindFirstDifference(expected, actual);

		// Assert
		Assert.NotNull(difference);
		Assert.StartsWith("expected 1 records but got 2; the first extra record is record 2 {n=\"2\"}", difference, StringComparison.Ordinal);
	}

	/// <summary>Fewer records than expected is reported with both counts and the first missing record.</summary>
	[Fact]
	public void FindFirstDifference_FewerRecordsThanExpected_NamesTheFirstMissingRecord()
	{
		// Arrange
		ExpectedRecord[] expected = [Expect(("n", Text("1"))), Expect(("n", Text("2")))];
		ParsedRecord[] actual = [ParsedRecords.Scalars(("n", "1"))];

		// Act
		string? difference = RecordComparison.FindFirstDifference(expected, actual);

		// Assert
		Assert.NotNull(difference);
		Assert.StartsWith("expected 2 records but got 1; the first missing record is record 2 {n=\"2\"}", difference, StringComparison.Ordinal);
	}

	/// <summary>When a record differs and the counts differ too, the report names the record and mentions both counts.</summary>
	[Fact]
	public void FindFirstDifference_RecordDiffersAndCountsDiffer_NamesTheRecordAndTheCounts()
	{
		// Arrange
		ExpectedRecord[] expected = [Expect(("n", Text("1"))), Expect(("n", Text("2")))];
		ParsedRecord[] actual = [ParsedRecords.Scalars(("n", "9"))];

		// Act
		string? difference = RecordComparison.FindFirstDifference(expected, actual);

		// Assert
		Assert.NotNull(difference);
		Assert.StartsWith("record 1 of 2, key 'n'", difference, StringComparison.Ordinal);
		Assert.EndsWith("(the record counts also differ: expected 2, actual 1)", difference, StringComparison.Ordinal);
	}

	/// <summary>The report quotes a bounded window of a long text and escapes the control characters, never the whole text.</summary>
	[Fact]
	public void FindFirstDifference_LongTextWithControlCharacters_QuotesAnEscapedWindow()
	{
		// Arrange
		string prefix = new('a', 100);
		ExpectedRecord[] expected = [Expect(("t", Text(prefix + "\tX" + new string('z', 100))))];
		ParsedRecord[] actual = [ParsedRecords.Scalars(("t", prefix + "\tY" + new string('z', 100)))];

		// Act
		string? difference = RecordComparison.FindFirstDifference(expected, actual);

		// Assert
		Assert.NotNull(difference);
		Assert.Contains("\\tX", difference, StringComparison.Ordinal);
		Assert.Contains("\\tY", difference, StringComparison.Ordinal);
		Assert.Contains("...", difference, StringComparison.Ordinal);
		Assert.True(difference.Length < 400, "the report must not quote the whole text");
	}

	/// <summary>Null arguments are refused with the name of the parameter.</summary>
	[Fact]
	public void FindFirstDifference_NullArguments_ThrowWithTheParameterName()
	{
		// Arrange & Act
		ArgumentNullException expectedNull = Assert.Throws<ArgumentNullException>(() => RecordComparison.FindFirstDifference(null!, []));
		ArgumentNullException actualNull = Assert.Throws<ArgumentNullException>(() => RecordComparison.FindFirstDifference([], null!));

		// Assert
		Assert.Equal("expected", expectedNull.ParamName);
		Assert.Equal("actual", actualNull.ParamName);
	}
}
