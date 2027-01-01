// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

namespace GoldBull.Dashboards;

/// <summary>The cases of the definition format: the JSON form and what it preserves.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DefinitionFormatTests
{
	private const string MINIMAL = """{"schemaVersion":1,"title":"T","widgets":[{"id":"w1","kind":"text"}]}""";

	// The file is checked out with the line ends of the platform; the format itself writes line feeds and no final one.
	private static string Golden()
		=> File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Goldens", "definition-v1.json")).ReplaceLineEndings("\n").TrimEnd('\n');

	/// <summary>The golden definition reads and writes back byte for byte.</summary>
	[Fact]
	[Trait("Case", "TC-FORMAT-001")]
	public void Golden_RoundTripsByteForByte()
		=> Assert.Equal(Golden(), DashboardDefinitionJson.Serialize(DashboardDefinitionJson.Deserialize(Golden())));

	/// <summary>A kind no version knows is kept with its options.</summary>
	[Fact]
	[Trait("Case", "TC-FORMAT-002")]
	public void WidgetOfAnUnknownKind_IsKeptWithItsOptions()
	{
		DashboardWidget widget = DashboardDefinitionJson.Deserialize(Golden()).Widgets.Single(static widget => widget.Id == "w6");

		Assert.Equal("heatmap", widget.Kind);
		Assert.Equal(5, widget.Options["palette"].GetProperty("steps").GetInt32());
	}

	/// <summary>Properties a later format added are kept at every level.</summary>
	[Fact]
	[Trait("Case", "TC-FORMAT-003")]
	public void UnknownProperties_AreKept()
	{
		DashboardDefinition definition = DashboardDefinitionJson.Deserialize(Golden());

		Assert.Contains("futureDashboard", definition.AdditionalProperties!.Keys);
		Assert.Contains("futureWidget", definition.Widgets[5].AdditionalProperties!.Keys);
		Assert.Contains("futureData", definition.Widgets[3].Data!.AdditionalProperties!.Keys);
		Assert.Contains("futureFilter", definition.Widgets[5].Data!.Filters[0].AdditionalProperties!.Keys);
	}

	/// <summary>A scope the viewer picks is written as null rather than left out.</summary>
	[Fact]
	[Trait("Case", "TC-FORMAT-004")]
	public void UnpickedScope_IsWrittenAsNull()
	{
		DashboardDefinition definition = new()
		{
			SchemaVersion = 1,
			Title = "T",
			Widgets = [new() { Id = "w1", Kind = "stat", Data = new() { Source = "workflow", Dataset = "d" } }],
		};

		Assert.Contains("\"scope\": null", DashboardDefinitionJson.Serialize(definition), StringComparison.Ordinal);
	}

	/// <summary>No property of the format can carry markup, style or an address.</summary>
	[Fact]
	[Trait("Case", "TC-FORMAT-005")]
	public void Format_HasNoPropertyForMarkupStyleOrAddress()
	{
		Type[] types = [typeof(DashboardDefinition), typeof(DashboardTimeRange), typeof(DashboardWidget), typeof(DashboardWidgetData), typeof(DashboardFilter), typeof(DashboardSort)];
		string[] banned = ["Html", "Markup", "Css", "Class", "Style", "Color", "Colour", "Url", "Uri", "Href", "Link"];

		Assert.All(
			types.SelectMany(static type => type.GetProperties()),
			property => Assert.DoesNotContain(banned, word => property.Name.Contains(word, StringComparison.OrdinalIgnoreCase)));
	}

	/// <summary>A definition that lacks what every definition has is refused.</summary>
	/// <param name="json">The damaged definition.</param>
	[Theory]
	[Trait("Case", "TC-FORMAT-006")]
	[InlineData("""{"title":"T"}""")]
	[InlineData("""{"schemaVersion":1}""")]
	[InlineData("""{"schemaVersion":1,"title":"T","widgets":[{"kind":"stat"}]}""")]
	[InlineData("""{"schemaVersion":1,"title":"T","widgets":[{"id":"w1"}]}""")]
	public void MissingRequiredProperty_IsAFormatError(string json)
		=> Assert.Throws<JsonException>(() => DashboardDefinitionJson.Deserialize(json));

	/// <summary>A null where a value belongs is refused instead of read as a partly filled record.</summary>
	/// <param name="json">The damaged definition.</param>
	[Theory]
	[Trait("Case", "TC-FORMAT-007")]
	[InlineData("""{"schemaVersion":1,"title":"T","widgets":null}""")]
	[InlineData("""{"schemaVersion":1,"title":null}""")]
	[InlineData("""{"schemaVersion":1,"title":"T","widgets":[null]}""")]
	[InlineData("""{"schemaVersion":1,"title":"T","widgets":[{"id":"w1","kind":"text","options":null}]}""")]
	public void NullInPlaceOfAValue_IsAFormatError(string json)
		=> Assert.Throws<JsonException>(() => DashboardDefinitionJson.Deserialize(json));

	/// <summary>Text that is no definition is refused, a repeated property included.</summary>
	/// <param name="json">The text.</param>
	[Theory]
	[Trait("Case", "TC-FORMAT-008")]
	[InlineData("null")]
	[InlineData("[]")]
	[InlineData("{")]
	[InlineData("""{"schemaVersion":1,"title":"T","title":"U"}""")]
	public void TextThatIsNoDefinition_IsAFormatError(string json)
		=> Assert.Throws<JsonException>(() => DashboardDefinitionJson.Deserialize(json));

	/// <summary>Properties that are left out take their defaults.</summary>
	[Fact]
	[Trait("Case", "TC-FORMAT-009")]
	public void LeftOutProperties_TakeTheirDefaults()
	{
		DashboardDefinition definition = DashboardDefinitionJson.Deserialize(MINIMAL);

		Assert.Equal(string.Empty, definition.Description);
		Assert.Equal("PT24H", definition.TimeRange.Last);
		Assert.Equal(12, definition.Widgets[0].Width);
		Assert.Equal("medium", definition.Widgets[0].Height);
		Assert.Empty(definition.Widgets[0].Options);
	}
}
