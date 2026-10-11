// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using YamlDotNet.Core;
using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.Conformance;

/// <summary>
/// Tests of the reading of the expected records (section 11.1 of the TextExtract internals specification) with a YAML loader: double-quoted texts, folded and joined lines,
/// lists, <c>[]</c>, <c>parsed_sample: []</c>, quoted keys and unindented sequences, and the rejection of what is not that shape.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ExpectedRecordsReaderTests
{
	private static IReadOnlyList<RecordModel> Read(string yaml)
	{
		return ExpectedRecordsReader.Read(Lf(yaml));
	}

	private static FieldValue ValueOf(RecordModel record, string key)
	{
		Assert.True(record.TryGetValue(key, out FieldValue value), "The record has no key '" + key + "'.");
		return value;
	}

	/// <summary>The common shape: a sequence of mappings of lower-case names to double-quoted texts.</summary>
	[Fact]
	public void Read_RecordsOfTexts_ReturnsTheRecordsInOrder()
	{
		// Arrange
		const string yaml =
			"parsed_sample:\r\n" +
			"  - label: \"alpha\"\r\n" +
			"    revision: \"r4-x9\"\r\n" +
			"  - label: \"beta\"\r\n" +
			"    revision: \"r5\"";

		// Act
		IReadOnlyList<RecordModel> records = Read(yaml);

		// Assert
		Assert.Equal(2, records.Count);
		Assert.Equal(["label", "revision"], records[0].Keys.ToArray());
		Assert.Equal(FieldValue.FromText("alpha"), ValueOf(records[0], "label"));
		Assert.Equal(FieldValue.FromText("r4-x9"), ValueOf(records[0], "revision"));
		Assert.Equal(FieldValue.FromText("beta"), ValueOf(records[1], "label"));
		Assert.Equal(FieldValue.FromText("r5"), ValueOf(records[1], "revision"));
	}

	/// <summary>An empty sequence of records is written <c>parsed_sample: []</c>; it is zero records, not an error.</summary>
	[Fact]
	public void Read_EmptySequenceOfRecords_ReturnsNoRecords()
	{
		// Arrange
		const string yaml = "parsed_sample: []\n";

		// Act
		IReadOnlyList<RecordModel> records = Read(yaml);

		// Assert
		Assert.Empty(records);
	}

	/// <summary>The marker that starts a YAML document is accepted (the recorded files start with one in some cases).</summary>
	[Fact]
	public void Read_DocumentStartMarker_IsAccepted()
	{
		// Arrange
		const string yaml =
			"---\r\n" +
			"parsed_sample:\r\n" +
			"  - name: \"a\"";

		// Act
		IReadOnlyList<RecordModel> records = Read(yaml);

		// Assert
		Assert.Single(records);
		Assert.Equal(FieldValue.FromText("a"), ValueOf(records[0], "name"));
	}

	/// <summary>A sequence of double-quoted texts is a list; <c>[]</c> is a list without items, not an empty text.</summary>
	[Fact]
	public void Read_ListsAndEmptyLists_AreListsOfTheirItems()
	{
		// Arrange
		const string yaml =
			"parsed_sample:\r\n" +
			"  - ids:\r\n" +
			"      - \"k-0041\"\r\n" +
			"      - \"k-0042\"\r\n" +
			"    parts:\r\n" +
			"      - \"p-7\"\r\n" +
			"    extras: []\r\n" +
			"    note: \"\"";

		// Act
		IReadOnlyList<RecordModel> records = Read(yaml);

		// Assert
		RecordModel record = Assert.Single(records);
		FieldValue ids = ValueOf(record, "ids");
		Assert.True(ids.IsList);
		Assert.Equal(["k-0041", "k-0042"], ids.Items.ToArray());
		Assert.Equal(["p-7"], ValueOf(record, "parts").Items.ToArray());
		FieldValue empty = ValueOf(record, "extras");
		Assert.True(empty.IsList);
		Assert.Empty(empty.Items);
		FieldValue note = ValueOf(record, "note");
		Assert.False(note.IsList);
		Assert.Equal(string.Empty, note.Text);
		Assert.NotEqual(empty, note);
	}

	/// <summary>Thirteen recorded files write the sequences without indentation under their key; that is the same YAML.</summary>
	[Fact]
	public void Read_UnindentedSequences_AreReadLikeIndentedOnes()
	{
		// Arrange
		const string yaml =
			"parsed_sample:\r\n" +
			"- name: \"a\"\r\n" +
			"  tags:\r\n" +
			"  - \"x\"\r\n" +
			"  - \"y\"\r\n" +
			"- name: \"b\"\r\n" +
			"  tags: []";

		// Act
		IReadOnlyList<RecordModel> records = Read(yaml);

		// Assert
		Assert.Equal(2, records.Count);
		Assert.Equal(["x", "y"], ValueOf(records[0], "tags").Items.ToArray());
		Assert.Empty(ValueOf(records[1], "tags").Items);
	}

	/// <summary>Keys may be quoted; the quotes are not part of the name.</summary>
	[Fact]
	public void Read_QuotedKeys_AreReadWithoutTheirQuotes()
	{
		// Arrange
		const string yaml =
			"parsed_sample:\r\n" +
			"  - \"marker\": \"*\"\r\n" +
			"    \"mode_x\": \"On\"";

		// Act
		IReadOnlyList<RecordModel> records = Read(yaml);

		// Assert
		RecordModel record = Assert.Single(records);
		Assert.Equal(["marker", "mode_x"], record.Keys.ToArray());
		Assert.Equal(FieldValue.FromText("*"), ValueOf(record, "marker"));
	}

	/// <summary>Keys are lower-cased by the model, so a file that writes a name in capitals compares like one in lower case.</summary>
	[Fact]
	public void Read_KeysInCapitals_AreLowerCased()
	{
		// Arrange
		const string yaml =
			"parsed_sample:\r\n" +
			"  - LABEL: \"r1\"";

		// Act
		IReadOnlyList<RecordModel> records = Read(yaml);

		// Assert
		Assert.Equal(["label"], Assert.Single(records).Keys.ToArray());
	}

	/// <summary>A double-quoted text over several lines: YAML folds each line break to a single space and drops the indentation of the next line.</summary>
	[Fact]
	public void Read_DoubleQuotedTextOverSeveralLines_FoldsTheLineBreaksToSingleSpaces()
	{
		// Arrange
		const string yaml =
			"parsed_sample:\r\n" +
			"  - description: \"first part\r\n" +
			"      second part\r\n" +
			"      third part\"\r\n" +
			"    next: \"x\"";

		// Act
		IReadOnlyList<RecordModel> records = Read(yaml);

		// Assert
		RecordModel record = Assert.Single(records);
		Assert.Equal(FieldValue.FromText("first part second part third part"), ValueOf(record, "description"));
		Assert.Equal(FieldValue.FromText("x"), ValueOf(record, "next"));
	}

	/// <summary>A backslash at the end of a line in a double-quoted text joins the lines without a space.</summary>
	[Fact]
	public void Read_BackslashAtTheEndOfALine_JoinsTheLines()
	{
		// Arrange
		const string yaml =
			"parsed_sample:\r\n" +
			"  - description: \"abc\\\r\n" +
			"      def\"";

		// Act
		IReadOnlyList<RecordModel> records = Read(yaml);

		// Assert
		Assert.Equal(FieldValue.FromText("abcdef"), ValueOf(Assert.Single(records), "description"));
	}

	/// <summary>The escapes of a double-quoted text are decoded.</summary>
	[Fact]
	public void Read_EscapesInDoubleQuotedTexts_AreDecoded()
	{
		// Arrange
		const string yaml =
			"parsed_sample:\r\n" +
			"  - path: \"C:\\\\temp\\\\x\"\r\n" +
			"    quote: \"say \\\"hi\\\"\"\r\n" +
			"    tab: \"a\\tb\"\r\n" +
			"    accent: \"caf\\u00e9\"";

		// Act
		IReadOnlyList<RecordModel> records = Read(yaml);

		// Assert
		RecordModel record = Assert.Single(records);
		Assert.Equal(FieldValue.FromText("C:\\temp\\x"), ValueOf(record, "path"));
		Assert.Equal(FieldValue.FromText("say \"hi\""), ValueOf(record, "quote"));
		Assert.Equal(FieldValue.FromText("a\tb"), ValueOf(record, "tab"));
		Assert.Equal(FieldValue.FromText("caf\u00E9"), ValueOf(record, "accent"));
	}

	/// <summary>A double-quoted text is a text whatever it looks like: no number, boolean or null is made of it.</summary>
	/// <param name="text">The text that is written in double quotes.</param>
	[Theory]
	[InlineData("true")]
	[InlineData("null")]
	[InlineData("~")]
	[InlineData("0x2102")]
	[InlineData("010")]
	[InlineData("1e3")]
	[InlineData("yes")]
	[InlineData("12:30")]
	public void Read_DoubleQuotedTextThatLooksLikeAnotherType_IsTheText(string text)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(text);
		string yaml = "parsed_sample:\n  - value: \"" + text + "\"\n";

		// Act
		IReadOnlyList<RecordModel> records = ExpectedRecordsReader.Read(yaml);

		// Assert
		Assert.Equal(FieldValue.FromText(text), ValueOf(Assert.Single(records), "value"));
	}

	/// <summary>The text of a value is not trimmed: blanks inside the quotes are kept.</summary>
	[Fact]
	public void Read_BlanksInsideTheQuotes_AreKept()
	{
		// Arrange
		const string yaml = "parsed_sample:\n  - value: \"  padded  \"\n";

		// Act
		IReadOnlyList<RecordModel> records = Read(yaml);

		// Assert
		Assert.Equal(FieldValue.FromText("  padded  "), ValueOf(Assert.Single(records), "value"));
	}

	/// <summary>A file with CR LF line ends reads the same as one with LF.</summary>
	[Fact]
	public void Read_CrLfLineEnds_ReadsTheSameRecords()
	{
		// Arrange
		string yaml = "parsed_sample:\r\n  - name: \"a\"\r\n    tags:\r\n      - \"x\"\r\n";

		// Act
		IReadOnlyList<RecordModel> records = ExpectedRecordsReader.Read(yaml);

		// Assert
		RecordModel record = Assert.Single(records);
		Assert.Equal(FieldValue.FromText("a"), ValueOf(record, "name"));
		Assert.Equal(["x"], ValueOf(record, "tags").Items.ToArray());
	}

	/// <summary>What is not the shape of section 11.1 is rejected with a message that says which part is wrong.</summary>
	/// <param name="yaml">The YAML text.</param>
	/// <param name="messagePart">A part of the message.</param>
	[Theory]
	[InlineData("parsed_sample:\n  - name: x\n", "Record 1, key 'name': a value is not a double-quoted text.")]
	[InlineData("parsed_sample:\n  - name: 'x'\n", "Record 1, key 'name': a value is not a double-quoted text.")]
	[InlineData("parsed_sample:\n  - name: ~\n", "Record 1, key 'name': a value is not a double-quoted text.")]
	[InlineData("parsed_sample:\n  - name:\n", "Record 1, key 'name': a value is not a double-quoted text.")]
	[InlineData("parsed_sample:\n  - \"a\": \"1\"\n  - tags:\n      - x\n", "Record 2, key 'tags': a value is not a double-quoted text.")]
	[InlineData("parsed_sample:\n  - tags:\n      - - \"x\"\n", "Record 1, key 'tags': a list item is not a text.")]
	[InlineData("parsed_sample:\n  - name:\n      inner: \"x\"\n", "Record 1, key 'name': the value is neither a text nor a list.")]
	[InlineData("parsed_sample:\n  - \"x\"\n", "Record 1 is not a mapping.")]
	[InlineData("parsed_sample: \"x\"\n", "The value of 'parsed_sample' is not a sequence.")]
	[InlineData("parsed_sample:\n", "The value of 'parsed_sample' is not a sequence.")]
	[InlineData("other: []\n", "The one key of the document is not 'parsed_sample'.")]
	[InlineData("parsed_sample: []\nextra: []\n", "The document is not a mapping with the one key 'parsed_sample'.")]
	[InlineData("- parsed_sample\n", "The document is not a mapping with the one key 'parsed_sample'.")]
	[InlineData("", "Expected one YAML document but found 0.")]
	[InlineData("---\nparsed_sample: []\n---\nparsed_sample: []\n", "Expected one YAML document but found 2.")]
	[InlineData("parsed_sample:\n  - Name: \"a\"\n    NAME: \"b\"\n", "Record 1: The field name 'NAME' is the same as another name after lower-casing")]
	[InlineData("parsed_sample:\n  - ? [a, b]\n    : \"x\"\n", "Record 1 has a key that is not a text.")]
	public void Read_DocumentOfAnotherShape_IsRejected(string yaml, string messagePart)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(yaml);
		ArgumentNullException.ThrowIfNull(messagePart);

		// Act
		InvalidDataException exception = Assert.Throws<InvalidDataException>(() => ExpectedRecordsReader.Read(yaml));

		// Assert
		Assert.Contains(messagePart, exception.Message, StringComparison.Ordinal);
	}

	/// <summary>Text that is not YAML is the loader's own error, not a hand-made one.</summary>
	[Fact]
	public void Read_InvalidYaml_ThrowsTheLoadersError()
	{
		// Arrange
		const string yaml = "parsed_sample: [\n";

		// Act & Assert
		Assert.ThrowsAny<YamlException>(() => ExpectedRecordsReader.Read(yaml));
	}

	/// <summary>The text is checked for null.</summary>
	[Fact]
	public void Read_NullText_Throws()
	{
		// Arrange & Act & Assert
		Assert.Throws<ArgumentNullException>(() => ExpectedRecordsReader.Read(null!));
	}
}
