// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;
using System.Text.Json.Nodes;

using GoldBull.Workflow.Serializing;

namespace GoldBull.OpsRotaPlus.Workflow;

/// <summary>
/// Covers <see cref="MaskedJson"/> and the JSON form of both masked types, the plain value the engine records.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class MaskedJsonTests
{
	private sealed record Contact(string Mail);

	[Fact]
	public void Constructor_MasksStringValuesAndPropertyNames_AtEveryDepth()
	{
		JsonNode source = JsonNode.Parse(
			"""{"jane@example.com":{"calls":["+12025550143",{"202-555-0143":"x"}]},"count":12025550143,"ok":true,"none":null}""")!;
		string before = source.ToJsonString();

		MaskedJson masked = new(source);

		Assert.Equal(
			"""{"[email]":{"calls":["[phone]",{"[phone]":"x"}]},"count":12025550143,"ok":true,"none":null}""",
			masked.ToString());
		Assert.Equal(before, source.ToJsonString());
	}

	[Fact]
	public void Constructor_KeepsNamesApart_ThatBecomeEqual()
	{
		JsonObject source = new() { ["a@example.com"] = 1, ["[email]#2"] = 2, ["b@example.com"] = 3, ["c@example.com"] = 4 };

		MaskedJson masked = new(source);

		Assert.Equal("""{"[email]":1,"[email]#2":2,"[email]#3":3,"[email]#4":4}""", masked.ToString());
		Assert.Equal(masked.ToString(), new MaskedJson(masked.Value).ToString());
	}

	[Fact]
	public void Constructor_MasksValuesThatAreNotPlainStrings()
	{
		JsonArray source = [JsonValue.Create(new Contact("jane@example.com")), JsonValue.Create("+12025550143")];

		Assert.Equal("""[{"Mail":"[email]"},"[phone]"]""", new MaskedJson(source).ToString());
	}

	[Fact]
	public void Value_IsACopy_SoChangingItDoesNotChangeTheMaskedValue()
	{
		MaskedJson masked = new(new JsonObject { ["a"] = "b" });

		masked.Value["a"] = "jane@example.com";

		Assert.Equal("""{"a":"b"}""", masked.ToString());
	}

	[Fact]
	public void Constructor_RefusesAValueThatIsTooLong()
	{
		JsonArray source = [.. Enumerable.Range(0, 5).Select(_ => (JsonNode)new string('a', MaskedText.MaxLength))];

		Assert.Throws<ArgumentException>(() => new MaskedJson(source));
	}

	[Fact]
	public void TheEnginesSerializer_RecordsNoSeededValue_AndWritesThePlainForm()
	{
		MaskedText text = "mail jane@example.com";
		MaskedJson json = new JsonObject { ["phone"] = "+12025550143", ["name"] = "Zoë <zoe@example.com>" };

		string recorded = JsonPayloadSerializer.Default.Serialize(new object[] { text, json })!;

		Assert.DoesNotContain("example.com", recorded, StringComparison.Ordinal);
		Assert.DoesNotContain("12025550143", recorded, StringComparison.Ordinal);

		using JsonDocument document = JsonDocument.Parse(recorded);
		Assert.Equal("mail [email]", document.RootElement[0].GetString());
		Assert.Equal("[phone]", document.RootElement[1].GetProperty("phone").GetString());
		Assert.Equal("Zoë <[email]>", document.RootElement[1].GetProperty("name").GetString());
	}

	[Fact]
	public void TheEnginesSerializer_MasksWhatItReads()
	{
		MaskedText text = (MaskedText)JsonPayloadSerializer.Default.Deserialize("\"jane@example.com\"", typeof(MaskedText))!;
		MaskedJson json = (MaskedJson)JsonPayloadSerializer.Default.Deserialize("""["+12025550143"]""", typeof(MaskedJson))!;

		Assert.Equal("[email]", text.Value);
		Assert.Equal("""["[phone]"]""", json.ToString());
		Assert.Null(JsonPayloadSerializer.Default.Deserialize("null", typeof(MaskedJson)));
		Assert.Throws<JsonException>(() => JsonPayloadSerializer.Default.Deserialize("1", typeof(MaskedText)));
	}
}
