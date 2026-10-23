// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;
using System.Text.Json.Nodes;

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the typed columns in the document that <see cref="CliOutputParserAdapter"/> builds: integers and Booleans are JSON numbers and Booleans, a text form is a string, an absent
/// typed cell has no property, and a record without typed values gives exactly the document that it always gave.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CliOutputParserAdapterTypedValuesTests
{
	private static ParsedRecord Record(
		IReadOnlyDictionary<string, string> values,
		IReadOnlyDictionary<string, ParsedValue>? typed = null,
		IReadOnlyDictionary<string, IReadOnlyList<string>>? lists = null)
	{
		ParsedRecord record = new(values, lists ?? new Dictionary<string, IReadOnlyList<string>>());
		return typed is null ? record : record with { TypedValues = typed };
	}

	private static JsonNode Document(params IReadOnlyList<ParsedRecord> records)
	{
		CliOutputParserAdapter adapter = new(new FixedParser(new ParseOutcome(ParseStatus.Parsed, records)), AllDrivers.Registry);

		StructuredParseOutcome outcome = adapter.TryParse("lab_os", "show x", "out", cancellationToken: TestContext.Current.CancellationToken);

		Assert.Equal(StructuredParseStatus.Parsed, outcome.Status);
		return outcome.Node!;
	}

	/// <summary>A signed integer is a JSON number with the exact digits, over the whole range of a 64-bit integer.</summary>
	[Theory]
	[InlineData(1500L, "1500")]
	[InlineData(-42L, "-42")]
	[InlineData(0L, "0")]
	[InlineData(long.MinValue, "-9223372036854775808")]
	[InlineData(long.MaxValue, "9223372036854775807")]
	public void TryParse_IntegerValue_IsAJsonNumber(long number, string digits)
	{
		// Arrange
		ParsedRecord record = Record(new Dictionary<string, string> { ["mtu"] = "text" }, new Dictionary<string, ParsedValue> { ["mtu"] = ParsedValue.FromInteger(number) });

		// Act
		JsonNode document = Document(record);

		// Assert
		JsonNode? cell = document[0]!["mtu"];
		Assert.Equal(JsonValueKind.Number, cell!.GetValueKind());
		Assert.Equal(number, cell.GetValue<long>());
		Assert.Equal("[{\"mtu\":" + digits + "}]", document.ToJsonString());
	}

	/// <summary>An unsigned integer is a JSON number with the exact digits, also above the range of a signed 64-bit integer.</summary>
	[Theory]
	[InlineData(0UL, "0")]
	[InlineData(9223372036854775808UL, "9223372036854775808")]
	[InlineData(ulong.MaxValue, "18446744073709551615")]
	public void TryParse_UnsignedIntegerValue_IsAJsonNumber(ulong number, string digits)
	{
		// Arrange
		ParsedRecord record = Record(new Dictionary<string, string> { ["speed"] = "text" }, new Dictionary<string, ParsedValue> { ["speed"] = ParsedValue.FromUnsignedInteger(number) });

		// Act
		JsonNode document = Document(record);

		// Assert
		Assert.Equal(JsonValueKind.Number, document[0]!["speed"]!.GetValueKind());
		Assert.Equal("[{\"speed\":" + digits + "}]", document.ToJsonString());
	}

	/// <summary>A Boolean is the JSON literal true or false.</summary>
	[Theory]
	[InlineData(true, JsonValueKind.True, "true")]
	[InlineData(false, JsonValueKind.False, "false")]
	public void TryParse_BooleanValue_IsAJsonBoolean(bool flag, JsonValueKind kind, string literal)
	{
		// Arrange
		ParsedRecord record = Record(new Dictionary<string, string> { ["admin"] = "yes" }, new Dictionary<string, ParsedValue> { ["admin"] = ParsedValue.FromBoolean(flag) });

		// Act
		JsonNode document = Document(record);

		// Assert
		Assert.Equal(kind, document[0]!["admin"]!.GetValueKind());
		Assert.Equal("[{\"admin\":" + literal + "}]", document.ToJsonString());
	}

	/// <summary>A text form (an address, a hardware address, a duration) is a JSON string with the canonical text, not the captured text.</summary>
	[Fact]
	public void TryParse_TextValue_IsAJsonStringWithTheCanonicalText()
	{
		// Arrange
		ParsedRecord record = Record(
			new Dictionary<string, string> { ["mac"] = "AABB.CCDD.EEFF" },
			new Dictionary<string, ParsedValue> { ["mac"] = ParsedValue.FromText("aa:bb:cc:dd:ee:ff") });

		// Act
		JsonNode document = Document(record);

		// Assert
		Assert.Equal(JsonValueKind.String, document[0]!["mac"]!.GetValueKind());
		Assert.Equal("aa:bb:cc:dd:ee:ff", document[0]!["mac"]!.GetValue<string>());
	}

	/// <summary>An absent typed cell has no property in the document, and the text that the record keeps for it does not appear.</summary>
	[Fact]
	public void TryParse_AbsentValue_HasNoPropertyAndKeepsTheOrderOfTheOthers()
	{
		// Arrange
		ParsedRecord record = Record(
			new Dictionary<string, string> { ["name"] = "eth0", ["mtu"] = "jumbo", ["status"] = "up" },
			new Dictionary<string, ParsedValue> { ["mtu"] = ParsedValue.Absent });

		// Act
		JsonNode document = Document(record);

		// Assert
		JsonObject row = Assert.IsType<JsonObject>(document[0]);
		Assert.False(row.ContainsKey("mtu"));
		Assert.Equal(["name", "status"], row.Select(static property => property.Key));
		Assert.Equal("[{\"name\":\"eth0\",\"status\":\"up\"}]", document.ToJsonString());
	}

	/// <summary>A column without an entry among the typed values is a string as it always was, also in a record that has typed columns.</summary>
	[Fact]
	public void TryParse_ColumnWithoutATypedEntry_IsAString()
	{
		// Arrange
		ParsedRecord record = Record(
			new Dictionary<string, string> { ["name"] = "eth0", ["mtu"] = "1500", ["note"] = string.Empty },
			new Dictionary<string, ParsedValue> { ["mtu"] = ParsedValue.FromInteger(1500) });

		// Act
		JsonNode document = Document(record);

		// Assert
		Assert.Equal("[{\"name\":\"eth0\",\"mtu\":1500,\"note\":\"\"}]", document.ToJsonString());
	}

	/// <summary>A record without typed values gives exactly the document that records gave before the typed values existed.</summary>
	[Fact]
	public void TryParse_RecordWithoutTypedValues_GivesTheDocumentOfStringsAndLists()
	{
		// Arrange
		ParsedRecord record = Record(
			new Dictionary<string, string> { ["name"] = "eth0", ["mtu"] = "1500" },
			lists: new Dictionary<string, IReadOnlyList<string>> { ["addresses"] = ["10.0.0.1", "10.0.0.2"], ["tags"] = [] });

		// Act
		JsonNode document = Document(record);

		// Assert
		Assert.Equal("[{\"name\":\"eth0\",\"mtu\":\"1500\",\"addresses\":[\"10.0.0.1\",\"10.0.0.2\"],\"tags\":[]}]", document.ToJsonString());
	}

	/// <summary>A key of the typed values that the scalar map does not have is ignored: the document is built from the scalar map.</summary>
	[Fact]
	public void TryParse_TypedKeyWithoutAScalar_IsIgnored()
	{
		// Arrange
		ParsedRecord record = Record(
			new Dictionary<string, string> { ["name"] = "eth0" },
			new Dictionary<string, ParsedValue> { ["ghost"] = ParsedValue.FromInteger(1) });

		// Act
		JsonNode document = Document(record);

		// Assert
		Assert.Equal("[{\"name\":\"eth0\"}]", document.ToJsonString());
	}

	/// <summary>A key that is in a list map as well keeps the list, whatever its typed entry says, as it did before.</summary>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void TryParse_KeyInBothMaps_KeepsTheListWhateverTheTypedEntry(bool absent)
	{
		// Arrange
		ParsedValue typed = absent ? ParsedValue.Absent : ParsedValue.FromInteger(3);
		ParsedRecord record = Record(
			new Dictionary<string, string> { ["k"] = "3" },
			new Dictionary<string, ParsedValue> { ["k"] = typed },
			new Dictionary<string, IReadOnlyList<string>> { ["k"] = ["one"] });

		// Act
		JsonNode document = Document(record);

		// Assert
		Assert.Equal("[{\"k\":[\"one\"]}]", document.ToJsonString());
	}

	/// <summary>The same record can be presented again and again: each document holds its own nodes, and the second call does not fail on a node that already has a parent.</summary>
	[Fact]
	public void TryParse_SameRecordTwice_GivesTwoIndependentDocuments()
	{
		// Arrange
		ParsedRecord record = Record(
			new Dictionary<string, string> { ["mtu"] = "1500", ["admin"] = "yes" },
			new Dictionary<string, ParsedValue> { ["mtu"] = ParsedValue.FromInteger(1500), ["admin"] = ParsedValue.FromBoolean(true) });
		CliOutputParserAdapter adapter = new(new FixedParser(new ParseOutcome(ParseStatus.Parsed, [record])), AllDrivers.Registry);

		// Act
		StructuredParseOutcome first = adapter.TryParse("p", "c", "o", cancellationToken: TestContext.Current.CancellationToken);
		StructuredParseOutcome second = adapter.TryParse("p", "c", "o", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.NotSame(first.Node, second.Node);
		Assert.Equal(first.Node!.ToJsonString(), second.Node!.ToJsonString());
		Assert.Equal("[{\"mtu\":1500,\"admin\":true}]", first.Node.ToJsonString());
	}

	/// <summary>Rows of one document can differ in their properties: the row with a value has the key and the row without has none.</summary>
	[Fact]
	public void TryParse_RowsWithAndWithoutAValue_HaveDifferentPropertySets()
	{
		// Arrange
		ParsedRecord valid = Record(new Dictionary<string, string> { ["mtu"] = "9000" }, new Dictionary<string, ParsedValue> { ["mtu"] = ParsedValue.FromInteger(9000) });
		ParsedRecord empty = Record(new Dictionary<string, string> { ["mtu"] = string.Empty }, new Dictionary<string, ParsedValue> { ["mtu"] = ParsedValue.Absent });

		// Act
		JsonNode document = Document(valid, empty);

		// Assert
		Assert.Equal("[{\"mtu\":9000},{}]", document.ToJsonString());
	}

	private sealed class FixedParser(ParseOutcome outcome) : ICliOutputParser
	{
		public ParseOutcome TryParse(string platform, string command, string rawOutput, string? hostname = null, string? templateName = null, CancellationToken cancellationToken = default) => outcome;
	}
}
