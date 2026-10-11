// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.Conformance;

/// <summary>Tests of the record model of section 11.3 of the TextExtract internals specification (<see cref="RecordModel"/>): lower-cased unique names, the reading of an absent item, and the records of an engine result.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RecordModelTests
{
	private const string TEMPLATE =
		"textextract 1\r\n" +
		"\r\n" +
		"field NAME `\\S+`\r\n" +
		"field TAG  `\\S+` collect\r\n" +
		"\r\n" +
		"at-end discard\r\n" +
		"\r\n" +
		"state Start\r\n" +
		"  match `tag\\s+{{TAG}}`\r\n" +
		"  match `name\\s+{{NAME}}` then emit";

	/// <summary>Rule 2: the names are lower-cased and listed in ordinal order, whatever order they were given in.</summary>
	[Fact]
	public void Create_MixedCaseNames_LowerCasesAndOrdersTheKeys()
	{
		// Arrange
		KeyValuePair<string, FieldValue>[] cells =
		[
			new("Zeta", FieldValue.FromText("1")),
			new("ALPHA", FieldValue.FromText("2")),
			new("mid", FieldValue.FromText("3")),
		];

		// Act
		RecordModel record = RecordModel.Create(cells);

		// Assert
		Assert.Equal(3, record.Count);
		Assert.Equal(["alpha", "mid", "zeta"], record.Keys.ToArray());
		Assert.True(record.TryGetValue("zeta", out FieldValue value));
		Assert.Equal(FieldValue.FromText("1"), value);
		Assert.False(record.TryGetValue("Zeta", out _));
	}

	/// <summary>Two names that are the same after lower-casing cannot be told apart by the comparison, so they are rejected.</summary>
	[Fact]
	public void Create_NamesThatDifferOnlyInCase_Throws()
	{
		// Arrange
		KeyValuePair<string, FieldValue>[] cells =
		[
			new("Name", FieldValue.FromText("1")),
			new("NAME", FieldValue.FromText("2")),
		];

		// Act
		ArgumentException exception = Assert.Throws<ArgumentException>(() => RecordModel.Create(cells));

		// Assert
		Assert.Equal("cells", exception.ParamName);
	}

	/// <summary>Rule 5: an absent item is read as the text <c>None</c>.</summary>
	[Fact]
	public void List_AbsentItem_IsReadAsTheTextNone()
	{
		// Arrange & Act
		FieldValue list = RecordModel.List("a", null, "c");

		// Assert
		Assert.True(list.IsList);
		Assert.Equal(["a", "None", "c"], list.Items.ToArray());
	}

	/// <summary>The records of an engine result keep their values, with the declared (upper-case) names lower-cased.</summary>
	[Fact]
	public void FromResult_EngineRecords_LowerCasesTheDeclaredNamesAndKeepsTheKinds()
	{
		// Arrange
		ExtractResult result = Run(TEMPLATE, "tag a\ntag b\nname x\nname y\n");

		// Act
		IReadOnlyList<RecordModel> records = RecordComparison.FromResult(result);

		// Assert
		RecordModel[] expected =
		[
			RecordModel.Of(("name", FieldValue.FromText("x")), ("tag", RecordModel.List("a", "b"))),
			RecordModel.Of(("name", FieldValue.FromText("y")), ("tag", RecordModel.List())),
		];
		Assert.True(result.Succeeded);
		Assert.Null(RecordComparison.FindFirstDifference(expected, records));
		Assert.Equal(["name", "tag"], records[0].Keys.ToArray());
	}

	/// <summary>A result without records gives an empty sequence, which equals another empty sequence.</summary>
	[Fact]
	public void FromResult_ResultWithoutRecords_IsEmpty()
	{
		// Arrange
		ExtractResult result = Run(TEMPLATE, string.Empty);

		// Act
		IReadOnlyList<RecordModel> records = RecordComparison.FromResult(result);

		// Assert
		Assert.True(result.Succeeded);
		Assert.Empty(records);
	}

	/// <summary>The arguments are checked for null.</summary>
	[Fact]
	public void FromResult_NullResult_Throws()
	{
		// Arrange & Act & Assert
		Assert.Throws<ArgumentNullException>(() => RecordComparison.FromResult(null!));
		Assert.Throws<ArgumentNullException>(() => RecordModel.FromRecord(null!));
		Assert.Throws<ArgumentNullException>(() => RecordModel.Create(null!));
	}
}
