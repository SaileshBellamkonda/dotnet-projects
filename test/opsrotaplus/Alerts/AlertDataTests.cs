// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.OpsRotaPlus.Alerts;

[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AlertDataTests
{
	private const int LIMIT = 64 * 1024;

	private static int Size(JsonNode node)
		=> Encoding.UTF8.GetByteCount(node.ToJsonString());

	[Fact]
	public void ToJson_HasTheDocumentedShape()
	{
		JsonObject data = AlertDataV1.FromSignal(AlertmanagerParser.Parse(Payload.Fixture("alertmanager-firing"), "prod")).ToJson(LIMIT);

		Assert.Equal(
			["source", "groupKey", "labels", "annotations", "members", "memberCount", "truncated"],
			data.Select(p => p.Key));
		Assert.Equal(
			["fingerprint", "status", "labels", "annotations", "startsAt", "generatorURL"],
			data["members"]![0]!.AsObject().Select(p => p.Key));
		Assert.Equal("firing", data["members"]![0]!["status"]!.GetValue<string>());
		Assert.Equal(2, data["memberCount"]!.GetValue<int>());
		Assert.False(data["truncated"]!.GetValue<bool>());
	}

	// Level conditions and automation rules read the data with JSON Logic.
	[Theory]
	[InlineData(AlertFormat.Alertmanager, "alertmanager-firing", "labels.team", "db")]
	[InlineData(AlertFormat.Grafana, "grafana-firing", "labels.severity", "medium")]
	[InlineData(AlertFormat.Generic, "generic-event", "labels.service", "backup")]
	public void ToJson_ALevelConditionOnALabel_Matches(AlertFormat format, string fixture, string path, string value)
	{
		AlertSourceOptions source = new() { Format = format };
		source.Generic.KeyPath = "id";
		source.Generic.LabelsPath = "tags";

		JsonObject data = AlertDataV1.FromSignal(AlertParser.Parse(Payload.Fixture(fixture), "hook", source)).ToJson(LIMIT);

		Assert.True(JsonLogic.Parse($$$"""{"==":[{"var":"{{{path}}}"},"{{{value}}}"]}""").IsMatch(data));
	}

	[Fact]
	public void ToJson_TruncatedBySender_RecordsTheCount()
	{
		JsonObject data = AlertDataV1.FromSignal(AlertmanagerParser.Parse(Payload.Fixture("alertmanager-truncated"), "prod")).ToJson(LIMIT);

		Assert.Equal(8, data["memberCount"]!.GetValue<int>());
		Assert.True(data["truncated"]!.GetValue<bool>());
	}

	[Theory]
	[InlineData("4")]
	[InlineData("1")]
	public void ToJson_ALargeGroup_DropsMemberAnnotationsFirst(string version)
	{
		JsonObject body = Payload.Envelope(version, [.. Enumerable.Range(0, 120).Select(i => Payload.Member(i, 2048))]);
		Assert.True(Size(body) > 256 * 1024);
		AlertSignalV1 signal = version == "4" ? AlertmanagerParser.Parse(body, "prod") : GrafanaParser.Parse(body, "graf");

		JsonObject data = AlertDataV1.FromSignal(signal).ToJson(LIMIT);

		Assert.True(Size(data) <= LIMIT);
		Assert.Equal(120, data["members"]!.AsArray().Count);
		Assert.Equal(120, data["memberCount"]!.GetValue<int>());
		Assert.True(data["truncated"]!.GetValue<bool>());
	}

	[Fact]
	public void ToJson_ALargeGenericBody_TrimsTheLongestAnnotations()
	{
		JsonObject body = Payload.Object("generic-event");
		JsonObject details = [];
		foreach (int i in Enumerable.Range(0, 100))
		{
			details[string.Create(CultureInfo.InvariantCulture, $"a{i}")] = new string('x', 4000);
		}

		body["details"] = details;
		Assert.True(Size(body) > 256 * 1024);
		GenericAlertOptions options = new() { KeyPath = "id", LabelsPath = "tags", AnnotationsPath = "details" };

		JsonObject data = AlertDataV1.FromSignal(GenericAlertParser.Parse(body, "jobs", options)).ToJson(LIMIT);

		Assert.True(Size(data) <= LIMIT);
		Assert.Equal("backup", data["labels"]!["service"]!.GetValue<string>());
		Assert.NotEmpty(data["annotations"]!.AsObject());
		Assert.True(data["truncated"]!.GetValue<bool>());
	}

	[Fact]
	public void ToJson_ManyMembers_DropsResolvedOnesFirstAndKeepsTheCount()
	{
		JsonObject[] members = [.. Enumerable.Range(0, 500).Select(i => Payload.Member(i))];
		members[0]["status"] = "resolved";
		AlertSignalV1 signal = AlertmanagerParser.Parse(Payload.Envelope("4", members), "prod");

		JsonObject data = AlertDataV1.FromSignal(signal).ToJson(8 * 1024);

		JsonArray kept = data["members"]!.AsArray();
		Assert.True(Size(data) <= 8 * 1024);
		Assert.NotEmpty(kept);
		Assert.All(kept, m => Assert.Equal("firing", m!["status"]!.GetValue<string>()));
		Assert.Equal(500, data["memberCount"]!.GetValue<int>());
		Assert.True(data["truncated"]!.GetValue<bool>());
	}

	// Labels of this size go beyond the limit by themselves, and size never fails a delivery.
	[Theory]
	[InlineData(64 * 1024)]
	[InlineData(2048)]
	[InlineData(256)]
	public void ToJson_AlwaysFitsTheLimit(int limit)
	{
		Dictionary<string, string> labels = Enumerable.Range(0, 128)
			.ToDictionary(i => string.Create(CultureInfo.InvariantCulture, $"l{i}"), _ => new string('\u00e9', 1024));
		AlertSignalV1 signal = new()
		{
			Source = "prod",
			GroupKey = new string('\u00e9', 1024),
			Status = AlertSignalStatusV1.Firing,
			Labels = labels,
			Annotations = labels
		};

		Assert.True(Size(AlertDataV1.FromSignal(signal).ToJson(limit)) <= limit);
	}

	[Fact]
	public void ToJson_DoesNotChangeTheSignal()
	{
		AlertSignalV1 signal = AlertmanagerParser.Parse(Payload.Fixture("alertmanager-firing"), "prod");

		AlertDataV1.FromSignal(signal).ToJson(256);

		Assert.Equal(2, signal.Members.Count);
		Assert.NotEmpty(signal.Labels);
		Assert.NotEmpty(signal.Members[0].Annotations);
	}

	[Fact]
	public void Signal_SurvivesSerialization()
	{
		AlertSignalV1 signal = AlertmanagerParser.Parse(Payload.Fixture("alertmanager-mixed"), "prod");

		AlertSignalV1 copy = JsonSerializer.Deserialize<AlertSignalV1>(JsonSerializer.Serialize(signal, JsonSerializerOptions.Web), JsonSerializerOptions.Web)!;

		Assert.Equal(signal.GroupKey, copy.GroupKey);
		Assert.Equal(signal.Members[1].Status, copy.Members[1].Status);
		Assert.Equal(signal.Members[0].Labels, copy.Members[0].Labels);
	}
}
