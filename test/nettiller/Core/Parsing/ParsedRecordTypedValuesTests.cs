// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of <see cref="ParsedRecord.TypedValues"/>: the optional, additive property that carries the typed form of the typed columns of a record.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ParsedRecordTypedValuesTests
{
	private static ParsedRecord Record() =>
		new(new Dictionary<string, string> { ["name"] = "eth0", ["mtu"] = "1500" }, new Dictionary<string, IReadOnlyList<string>>());

	/// <summary>A record made with the two positional arguments has no typed values, and all such records share one empty dictionary.</summary>
	[Fact]
	public void TypedValues_Default_IsOneSharedEmptyDictionary()
	{
		// Arrange & Act
		ParsedRecord first = Record();
		ParsedRecord second = Record();

		// Assert
		Assert.Empty(first.TypedValues);
		Assert.Same(first.TypedValues, second.TypedValues);
	}

	/// <summary>The dictionary that a caller gives is kept as it is, as the dictionaries of the other two properties are.</summary>
	[Fact]
	public void TypedValues_Init_KeepsTheGivenDictionary()
	{
		// Arrange
		Dictionary<string, ParsedValue> typed = new() { ["mtu"] = ParsedValue.FromInteger(1500) };

		// Act
		ParsedRecord record = Record() with { TypedValues = typed };

		// Assert
		Assert.Same(typed, record.TypedValues);
		Assert.Equal(ParsedValue.FromInteger(1500), record.TypedValues["mtu"]);
	}

	/// <summary>The property is never null: a null is refused when it is set.</summary>
	[Fact]
	public void TypedValues_InitNull_Throws()
	{
		// Arrange
		ParsedRecord record = Record();

		// Act & Assert
		_ = Assert.Throws<ArgumentNullException>(() => record with { TypedValues = null! });
	}

	/// <summary>Copying a record with another scalar map keeps its typed values.</summary>
	[Fact]
	public void With_OtherValues_KeepsTheTypedValues()
	{
		// Arrange
		Dictionary<string, ParsedValue> typed = new() { ["mtu"] = ParsedValue.Absent };
		ParsedRecord record = Record() with { TypedValues = typed };

		// Act
		ParsedRecord copy = record with { Values = new Dictionary<string, string>() };

		// Assert
		Assert.Same(typed, copy.TypedValues);
	}

	/// <summary>A record that sets no typed values serializes to the two maps of text only, as it did before the property existed: a serialized record is a wire shape of the sample host.</summary>
	[Fact]
	public void Serialize_RecordWithoutTypedValues_WritesTheTwoTextMapsOnly()
	{
		// Arrange
		ParsedRecord record = Record();

		// Act
		string json = JsonSerializer.Serialize(record, JsonSerializerOptions.Web);

		// Assert
		Assert.Equal(["listValues", "values"], MemberNames(json));
	}

	/// <summary>A record with typed values serializes to the two maps of text as well: the typed form is not a wire member, since a serializer could write only its kind and none of its content.</summary>
	[Fact]
	public void Serialize_RecordWithTypedValues_WritesTheTwoTextMapsOnly()
	{
		// Arrange
		Dictionary<string, ParsedValue> typed = new() { ["mtu"] = ParsedValue.FromInteger(1500), ["up"] = ParsedValue.FromBoolean(true), ["none"] = ParsedValue.Absent };
		ParsedRecord record = Record() with { TypedValues = typed };

		// Act
		string json = JsonSerializer.Serialize(record, JsonSerializerOptions.Web);
		string pascal = JsonSerializer.Serialize(record);

		// Assert
		Assert.Equal(["listValues", "values"], MemberNames(json));
		Assert.DoesNotContain("kind", json, StringComparison.OrdinalIgnoreCase);
		Assert.Equal(["ListValues", "Values"], MemberNames(pascal));
	}

	/// <summary>A record that is read from JSON has no typed values, whatever the text holds.</summary>
	[Fact]
	public void Deserialize_RecordWithATypedValuesMember_IgnoresIt()
	{
		// Arrange
		const string JSON = "{\"values\":{\"mtu\":\"1500\"},\"listValues\":{},\"typedValues\":{\"mtu\":{\"kind\":2}}}";

		// Act
		ParsedRecord? record = JsonSerializer.Deserialize<ParsedRecord>(JSON, JsonSerializerOptions.Web);

		// Assert
		Assert.NotNull(record);
		Assert.Equal("1500", record.Values["mtu"]);
		Assert.Empty(record.TypedValues);
	}

	private static string[] MemberNames(string json)
	{
		using JsonDocument document = JsonDocument.Parse(json);
		return [.. document.RootElement.EnumerateObject().Select(static member => member.Name).Order(StringComparer.Ordinal)];
	}
}
