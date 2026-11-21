// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using YamlDotNet.Core;

namespace GoldBull.NetTiller.Templates.TextExtract.Conformance;

/// <summary>
/// Tests of the reader of the expected records: the shape of the document, the kind of each value (a double-quoted text or a sequence of them),
/// the lower-casing of the names, and the refusal of every other shape.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ExpectedRecordsReaderTests
{
	private static string Yaml(params IReadOnlyList<string> lines) => string.Join("\n", lines) + "\n";

	private static FieldValue Value(ExpectedRecord record, string key)
	{
		Assert.True(record.TryGetValue(key, out FieldValue value), "the record has no key '" + key + "'");
		return value;
	}

	/// <summary>Texts and lists are read in the order of the records, with the kind of each value kept.</summary>
	[Fact]
	public void Read_RecordsWithTextsAndLists_ReturnsThemInOrderWithTheirKinds()
	{
		// Arrange
		string yaml = Yaml(
			"---",
			"parsed_sample:",
			"  - hostname: \"core-1\"",
			"    ips:",
			"      - \"10.0.0.1\"",
			"      - \"10.0.0.2\"",
			"  - hostname: \"core-2\"",
			"    ips: []");

		// Act
		IReadOnlyList<ExpectedRecord> records = ExpectedRecordsReader.Read(yaml);

		// Assert
		Assert.Equal(2, records.Count);
		Assert.Equal(FieldValue.FromText("core-1"), Value(records[0], "hostname"));
		Assert.Equal(FieldValue.FromItems(["10.0.0.1", "10.0.0.2"]), Value(records[0], "ips"));
		Assert.Equal(FieldValue.FromText("core-2"), Value(records[1], "hostname"));
		Assert.True(Value(records[1], "ips").IsList);
		Assert.Empty(Value(records[1], "ips").Items);
	}

	/// <summary>An empty sequence of records is a fixture that expects no record.</summary>
	[Fact]
	public void Read_EmptySequence_ReturnsNoRecords()
	{
		// Arrange & Act
		IReadOnlyList<ExpectedRecord> records = ExpectedRecordsReader.Read(Yaml("parsed_sample: []"));

		// Assert
		Assert.Empty(records);
	}

	/// <summary>Upper-case names are lower-cased, as the keys of the parser are.</summary>
	[Fact]
	public void Read_UpperCaseNames_AreLowerCased()
	{
		// Arrange & Act
		IReadOnlyList<ExpectedRecord> records = ExpectedRecordsReader.Read(Yaml("parsed_sample:", "  - NAME: \"x\""));

		// Assert
		Assert.Equal(["name"], Assert.Single(records).Keys);
	}

	/// <summary>An empty double-quoted text is an empty scalar, not an absent value and not a list.</summary>
	[Fact]
	public void Read_EmptyQuotedText_IsAnEmptyScalar()
	{
		// Arrange & Act
		IReadOnlyList<ExpectedRecord> records = ExpectedRecordsReader.Read(Yaml("parsed_sample:", "  - name: \"\""));

		// Assert
		FieldValue value = Value(Assert.Single(records), "name");
		Assert.False(value.IsList);
		Assert.Equal(string.Empty, value.Text);
	}

	/// <summary>A double-quoted text over several physical lines is folded to a single space, as YAML defines.</summary>
	[Fact]
	public void Read_DoubleQuotedTextOverSeveralLines_IsFoldedToOneSpace()
	{
		// Arrange
		string yaml = Yaml("parsed_sample:", "  - description: \"first part", "      second part\"");

		// Act
		IReadOnlyList<ExpectedRecord> records = ExpectedRecordsReader.Read(yaml);

		// Assert
		Assert.Equal("first part second part", Value(Assert.Single(records), "description").Text);
	}

	/// <summary>The escapes of a double-quoted text are resolved.</summary>
	[Fact]
	public void Read_EscapesInAQuotedText_AreResolved()
	{
		// Arrange
		string yaml = Yaml("parsed_sample:", "  - text: \"tab\\there \\\"quoted\\\" back\\\\slash\"");

		// Act
		IReadOnlyList<ExpectedRecord> records = ExpectedRecordsReader.Read(yaml);

		// Assert
		Assert.Equal("tab\there \"quoted\" back\\slash", Value(Assert.Single(records), "text").Text);
	}

	/// <summary>A value that is not double-quoted is refused: a plain scalar could hide a number or a null.</summary>
	[Theory]
	[InlineData("  - name: plain")]
	[InlineData("  - name: 'single'")]
	[InlineData("  - name: 12")]
	[InlineData("  - name: ~")]
	public void Read_ValueThatIsNotDoubleQuoted_ThrowsInvalidDataException(string recordLine)
	{
		// Arrange
		string yaml = Yaml("parsed_sample:", recordLine);

		// Act & Assert
		Assert.Throws<InvalidDataException>(() => ExpectedRecordsReader.Read(yaml));
	}

	/// <summary>A list item that is not a double-quoted text is refused.</summary>
	[Theory]
	[InlineData("      - plain")]
	[InlineData("      - [\"nested\"]")]
	public void Read_ListItemThatIsNotAQuotedText_ThrowsInvalidDataException(string itemLine)
	{
		// Arrange
		string yaml = Yaml("parsed_sample:", "  - ips:", itemLine);

		// Act & Assert
		Assert.Throws<InvalidDataException>(() => ExpectedRecordsReader.Read(yaml));
	}

	/// <summary>A value that is a mapping is neither a text nor a list and is refused.</summary>
	[Fact]
	public void Read_ValueThatIsAMapping_ThrowsInvalidDataException()
	{
		// Arrange
		string yaml = Yaml("parsed_sample:", "  - name:", "      inner: \"x\"");

		// Act & Assert
		Assert.Throws<InvalidDataException>(() => ExpectedRecordsReader.Read(yaml));
	}

	/// <summary>A record that is not a mapping is refused.</summary>
	[Fact]
	public void Read_RecordThatIsNotAMapping_ThrowsInvalidDataException()
	{
		// Arrange
		string yaml = Yaml("parsed_sample:", "  - \"just a text\"");

		// Act & Assert
		Assert.Throws<InvalidDataException>(() => ExpectedRecordsReader.Read(yaml));
	}

	/// <summary>Two names of one record that are the same once lower-cased are refused, because the comparison could not tell them apart.</summary>
	[Fact]
	public void Read_NamesEqualAfterLowerCasing_ThrowsInvalidDataException()
	{
		// Arrange
		string yaml = Yaml("parsed_sample:", "  - Name: \"a\"", "    NAME: \"b\"");

		// Act & Assert
		Assert.Throws<InvalidDataException>(() => ExpectedRecordsReader.Read(yaml));
	}

	/// <summary>The document must be a mapping with the one key <c>parsed_sample</c> whose value is a sequence.</summary>
	[Theory]
	[InlineData("other_key: []")]
	[InlineData("parsed_sample: []\nsecond_key: []")]
	[InlineData("- \"a\"")]
	[InlineData("parsed_sample: \"text\"")]
	[InlineData("parsed_sample:\n  inner: \"x\"")]
	public void Read_DocumentWithAnotherShape_ThrowsInvalidDataException(string yaml)
	{
		// Arrange & Act & Assert
		Assert.Throws<InvalidDataException>(() => ExpectedRecordsReader.Read(yaml));
	}

	/// <summary>An empty file and a file with two documents are not one document.</summary>
	[Theory]
	[InlineData("")]
	[InlineData("---\nparsed_sample: []\n---\nparsed_sample: []\n")]
	public void Read_ZeroOrTwoDocuments_ThrowsInvalidDataException(string yaml)
	{
		// Arrange & Act & Assert
		Assert.Throws<InvalidDataException>(() => ExpectedRecordsReader.Read(yaml));
	}

	/// <summary>Text that is not YAML at all is reported as a YAML error and not as a shape error.</summary>
	[Fact]
	public void Read_TextThatIsNotYaml_ThrowsYamlException()
	{
		// Arrange
		string yaml = "parsed_sample: [\"unterminated";

		// Act & Assert
		Assert.ThrowsAny<YamlException>(() => ExpectedRecordsReader.Read(yaml));
	}

	/// <summary>A null text is refused with the name of the parameter.</summary>
	[Fact]
	public void Read_NullText_ThrowsArgumentNullException()
	{
		// Arrange & Act
		ArgumentNullException exception = Assert.Throws<ArgumentNullException>(() => ExpectedRecordsReader.Read(null!));

		// Assert
		Assert.Equal("yaml", exception.ParamName);
	}
}
