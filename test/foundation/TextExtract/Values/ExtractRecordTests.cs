// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.Values;

/// <summary>Tests of the contracts of <see cref="ExtractRecord"/> (section 8.3 of the TextExtract specification). A record is obtained from an extraction.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Usage", "xUnit1051:Calls to methods which accept CancellationToken should use TestContext.Current.CancellationToken", Justification = "The extraction under test is synchronous CPU-bound work that observes its token only every 64 lines; the tests of cancellation pass tokens of their own.")]
public sealed class ExtractRecordTests
{
	private const string TEMPLATE = "textextract 1\nfield NAME `\\S+`\nfield Mixed `\\S+`\nfield LIST `\\S+` collect\nstate Start\n  match `n\\s+{{NAME}}\\s+{{Mixed}}`\n  match `l\\s+{{LIST}}`\n  match `go` then emit\n";

	private static ExtractRecord Sample(string text = "n a b\nl x\nl y\ngo\n")
	{
		ExtractResult result = Compile(TEMPLATE).Extract(text);
		Assert.True(result.Succeeded);
		return Assert.Single(result.Records);
	}

	/// <summary>The record has one cell per field, in declaration order, and the names are the declared ones.</summary>
	[Fact]
	public void Record_OfExtraction_HasOneCellPerFieldInDeclarationOrder()
	{
		// Arrange & Act
		ExtractRecord record = Sample();

		// Assert
		Assert.Equal(3, record.Count);
		Assert.Equal(["NAME", "Mixed", "LIST"], record.FieldNames.ToArray());
		Assert.Equal(FieldValue.FromText("a"), record[0]);
		Assert.Equal(FieldValue.FromText("b"), record[1]);
		Assert.Equal(FieldValue.FromItems(["x", "y"]), record[2]);
	}

	/// <summary>The name indexer finds a cell by its exact name.</summary>
	[Fact]
	public void Indexer_ByName_FindsTheCell()
	{
		// Arrange
		ExtractRecord record = Sample();

		// Act & Assert
		Assert.Equal(FieldValue.FromText("a"), record["NAME"]);
		Assert.Equal(FieldValue.FromText("b"), record["Mixed"]);
		Assert.Equal(["x", "y"], record["LIST"].Items.ToArray());
	}

	/// <summary>The integer indexer throws <see cref="ArgumentOutOfRangeException"/> outside the cells.</summary>
	/// <param name="index">The index.</param>
	[Theory]
	[InlineData(-1)]
	[InlineData(3)]
	[InlineData(100)]
	[InlineData(int.MinValue)]
	[InlineData(int.MaxValue)]
	public void Indexer_ByIntegerOutOfRange_ThrowsArgumentOutOfRange(int index)
	{
		// Arrange
		ExtractRecord record = Sample();

		// Act & Assert
		Assert.Throws<ArgumentOutOfRangeException>(() => record[index]);
	}

	/// <summary>The name indexer throws <see cref="ArgumentNullException"/> for a null name.</summary>
	[Fact]
	public void Indexer_ByNullName_ThrowsArgumentNullException()
	{
		// Arrange
		ExtractRecord record = Sample();

		// Act & Assert
		Assert.Throws<ArgumentNullException>(() => record[(string)null!]);
	}

	/// <summary>The name indexer throws <see cref="KeyNotFoundException"/> for a name that is not a field, the empty name and a different case included.</summary>
	/// <param name="name">The name.</param>
	[Theory]
	[InlineData("")]
	[InlineData("name")]
	[InlineData("Name")]
	[InlineData("MIXED")]
	[InlineData("mixed")]
	[InlineData("NAME ")]
	[InlineData("OTHER")]
	public void Indexer_ByUnknownName_ThrowsKeyNotFound(string name)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(name);
		ExtractRecord record = Sample();

		// Act & Assert
		Assert.Throws<KeyNotFoundException>(() => record[name]);
	}

	/// <summary><see cref="ExtractRecord.TryGetValue(string, out FieldValue)"/> finds a field by its exact name.</summary>
	[Fact]
	public void TryGetValue_KnownName_ReturnsTheValue()
	{
		// Arrange
		ExtractRecord record = Sample();

		// Act
		bool found = record.TryGetValue("LIST", out FieldValue value);

		// Assert
		Assert.True(found);
		Assert.Equal(FieldValue.FromItems(["x", "y"]), value);
	}

	/// <summary><see cref="ExtractRecord.TryGetValue(string, out FieldValue)"/> answers <see langword="false"/> for a name that is not a field.</summary>
	/// <param name="name">The name.</param>
	[Theory]
	[InlineData("")]
	[InlineData("name")]
	[InlineData("OTHER")]
	public void TryGetValue_UnknownName_ReturnsFalse(string name)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(name);
		ExtractRecord record = Sample();

		// Act
		bool found = record.TryGetValue(name, out FieldValue value);

		// Assert
		Assert.False(found);
		Assert.Equal(default, value);
	}

	/// <summary>The field names of a record cannot be modified through the interface.</summary>
	[Fact]
	public void FieldNames_OfRecord_AreReadOnly()
	{
		// Arrange
		ExtractRecord record = Sample();

		// Act & Assert
		AssertReadOnly(record.FieldNames, "X");
	}

	/// <summary>Two records of two extractions of the same text are equal and have equal hash codes.</summary>
	[Fact]
	public void Equals_RecordsOfTheSameExtractionTwice_AreEqual()
	{
		// Arrange
		ExtractRecord first = Sample();
		ExtractRecord second = Sample();

		// Act & Assert
		Assert.NotSame(first, second);
		Assert.True(first.Equals(second));
		Assert.True(first.Equals((object)second));
		Assert.Equal(first, second);
		Assert.Equal(first.GetHashCode(), second.GetHashCode());
		Assert.True(first.Equals(first));
	}

	/// <summary>Records of different templates are equal when they have the same names in the same order and equal values.</summary>
	[Fact]
	public void Equals_RecordsOfDifferentTemplatesWithSameNamesAndValues_AreEqual()
	{
		// Arrange
		ExtractRecord fromFirst = Sample();
		// Act
		ExtractResult second = Compile(
			"""
			textextract 1

			field NAME   `[a-z]`
			field Mixed  `[a-z]`
			field LIST   `[a-z]`  collect

			state Begin
					match `n\s+{{NAME}}\s+{{Mixed}}`
					match `l\s+{{LIST}}`
					match `go` then emit
			""").Extract("n a b\nl x\nl y\ngo\n");

		// Assert
		ExtractRecord fromSecond = Assert.Single(second.Records);
		Assert.Equal(fromFirst, fromSecond);
		Assert.Equal(fromFirst.GetHashCode(), fromSecond.GetHashCode());
	}

	/// <summary>Records that differ in one value, in a name or in the kind of a cell are not equal.</summary>
	[Fact]
	public void Equals_RecordsThatDiffer_AreNotEqual()
	{
		// Arrange
		ExtractRecord baseline = Sample();
		ExtractRecord otherValue = Sample("n a c\nl x\nl y\ngo\n");
		ExtractRecord otherList = Sample("n a b\nl x\ngo\n");
		ExtractRecord otherOrder = Sample("n a b\nl y\nl x\ngo\n");

		// Act & Assert
		Assert.False(baseline.Equals(otherValue));
		Assert.False(baseline.Equals(otherList));
		Assert.False(baseline.Equals(otherOrder));
		Assert.NotEqual(baseline, otherValue);
	}

	/// <summary>Records with the same values but different field names, or names in a different order, are not equal.</summary>
	[Fact]
	public void Equals_RecordsWithDifferentNames_AreNotEqual()
	{
		// Arrange
		ExtractRecord lower = Compile("textextract 1\nfield a `\\d`\nstate S\n  match `{{a}}` then emit\n").Extract("1\n").Records[0];
		ExtractRecord upper = Compile("textextract 1\nfield A `\\d`\nstate S\n  match `{{A}}` then emit\n").Extract("1\n").Records[0];
		ExtractRecord sameAsLower = Compile("textextract 1\nfield a `\\d`\nstate S\n  match `{{a}}` then emit\n").Extract("1\n").Records[0];

		// Act & Assert
		Assert.NotEqual(lower, upper);
		Assert.Equal(lower, sameAsLower);
	}

	/// <summary>A record is not equal to <see langword="null"/> or to an object of another type.</summary>
	[Fact]
	public void Equals_NullAndOtherTypes_AreFalse()
	{
		// Arrange
		ExtractRecord record = Sample();

		// Act & Assert
		Assert.False(record.Equals((ExtractRecord?)null));
		Assert.False(record.Equals((object?)null));
		Assert.False(record.Equals("NAME"));
	}

	/// <summary><see cref="ExtractRecord.ToString"/> names every field and shows its value.</summary>
	[Fact]
	public void ToString_Record_NamesEveryFieldAndShowsItsValue()
	{
		// Arrange
		ExtractRecord record = Sample();

		// Act
		string text = record.ToString();

		// Assert
		Assert.Contains("NAME", text, StringComparison.Ordinal);
		Assert.Contains("Mixed", text, StringComparison.Ordinal);
		Assert.Contains("LIST", text, StringComparison.Ordinal);
		Assert.Contains('a', text);
		Assert.Contains("\"x\"", text, StringComparison.Ordinal);
		Assert.Contains("\"y\"", text, StringComparison.Ordinal);
	}

	/// <summary>A record with a list cell exposes the list as a list and the others as texts.</summary>
	[Fact]
	public void Cells_OfRecord_HaveTheKindOfTheirField()
	{
		// Arrange
		ExtractRecord record = Sample();

		// Act & Assert
		Assert.False(record[0].IsList);
		Assert.False(record[1].IsList);
		Assert.True(record[2].IsList);
	}
}
