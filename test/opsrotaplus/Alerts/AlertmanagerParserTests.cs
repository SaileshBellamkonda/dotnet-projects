// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.OpsRotaPlus.Alerts;

// Envelope and field names follow the webhook_config payload of Alertmanager, version 4.
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AlertmanagerParserTests
{
	private static AlertSignalV1 Parse(JsonNode? body)
		=> AlertmanagerParser.Parse(body, "prod");

	[Fact]
	public void Parse_Firing_KeepsGroupLabelsAndMembers()
	{
		AlertSignalV1 signal = Parse(Payload.Fixture("alertmanager-firing"));

		Assert.Equal("prod", signal.Source);
		Assert.Equal("{}:{alertname=\"DiskFull\"}", signal.GroupKey);
		Assert.Equal(AlertSignalStatusV1.Firing, signal.Status);
		Assert.Equal("db", signal.Labels["team"]);
		Assert.Equal("A disk is full", signal.Annotations["summary"]);
		Assert.Equal(2, signal.Members.Count);
		Assert.Equal(0, signal.TruncatedCount);
		Assert.False(signal.Trimmed);

		AlertSignalMemberV1 first = signal.Members[0];
		Assert.Equal("1111111111111111", first.Fingerprint);
		Assert.Equal(new DateTimeOffset(2026, 3, 1, 10, 0, 0, TimeSpan.Zero).AddTicks(1234568), first.StartsAt!.Value, TimeSpan.FromTicks(1));
		Assert.Null(first.EndsAt);
		Assert.Equal("http://prometheus.example:9090/graph?g0.expr=disk", first.GeneratorUrl);
		Assert.Null(signal.Members[1].GeneratorUrl);
	}

	[Fact]
	public void Parse_Resolved_KeepsTheEndTime()
	{
		AlertSignalV1 signal = Parse(Payload.Fixture("alertmanager-resolved"));

		Assert.Equal(AlertSignalStatusV1.Resolved, signal.Status);
		AlertSignalMemberV1 member = Assert.Single(signal.Members);
		Assert.Equal(AlertSignalStatusV1.Resolved, member.Status);
		Assert.Equal(new DateTimeOffset(2026, 3, 1, 11, 0, 0, TimeSpan.Zero), member.EndsAt);
	}

	[Fact]
	public void Parse_Mixed_KeepsTheStateOfEachMember()
	{
		AlertSignalV1 signal = Parse(Payload.Fixture("alertmanager-mixed"));

		Assert.Equal(AlertSignalStatusV1.Firing, signal.Status);
		Assert.Equal([AlertSignalStatusV1.Firing, AlertSignalStatusV1.Resolved], signal.Members.Select(m => m.Status));
	}

	[Fact]
	public void Parse_Truncated_CountsAndStripsControlCharacters()
	{
		AlertSignalV1 signal = Parse(Payload.Fixture("alertmanager-truncated"));

		Assert.Equal(7, signal.TruncatedCount);
		Assert.Equal("line one line two", signal.Annotations["summary"]);
		Assert.Null(signal.Members[0].GeneratorUrl);
	}

	[Theory]
	[InlineData("3")]
	[InlineData("5")]
	[InlineData("")]
	public void Parse_OtherVersion_IsRefused(string version)
	{
		JsonObject body = Payload.Object("alertmanager-firing");
		body["version"] = version;

		AlertParseException exception = Assert.Throws<AlertParseException>(() => Parse(body));
		Assert.Contains("version", exception.Message, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("groupKey")]
	[InlineData("status")]
	[InlineData("alerts")]
	[InlineData("version")]
	public void Parse_MissingField_NamesItWithoutTheContent(string field)
	{
		JsonObject body = Payload.Object("alertmanager-firing");
		body.Remove(field);

		AlertParseException exception = Assert.Throws<AlertParseException>(() => Parse(body));
		Assert.Contains(field, exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("DiskFull", exception.Message, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("[]")]
	[InlineData("\"text\"")]
	[InlineData("{\"version\":\"4\",\"version\":\"4\"}")]
	[InlineData("{\"version\":\"4\",\"groupKey\":\"\\ud800\",\"status\":\"firing\",\"alerts\":[{}]}")]
	[InlineData("{\"version\":\"4\",\"groupKey\":\"k\",\"status\":\"firing\",\"alerts\":[]}")]
	[InlineData("{\"version\":\"4\",\"groupKey\":\"k\",\"status\":\"firing\",\"alerts\":[1]}")]
	public void Parse_UnreadableBody_IsRefused(string? json)
		=> Assert.Throws<AlertParseException>(() => Parse(json is null ? null : JsonNode.Parse(json)));

	[Fact]
	public void Parse_TooManyMembers_CutsAndCounts()
	{
		JsonObject body = Payload.Envelope("4", [.. Enumerable.Range(0, 600).Select(i => Payload.Member(i))]);
		body["truncatedAlerts"] = 5;

		AlertSignalV1 signal = Parse(body);

		Assert.Equal(500, signal.Members.Count);
		Assert.Equal(105, signal.TruncatedCount);
	}

	[Fact]
	public void Parse_LongTextsAndManyLabels_AreCutWithoutFailing()
	{
		JsonObject member = Payload.Member(1, 100_000);
		JsonObject labels = member["labels"]!.AsObject();
		foreach (int i in Enumerable.Range(0, 200))
		{
			labels[string.Create(CultureInfo.InvariantCulture, $"l{i}")] = new string('v', 5000);
		}

		labels["emoji"] = "x";

		AlertSignalV1 signal = Parse(Payload.Envelope("4", member));

		AlertSignalMemberV1 cut = signal.Members[0];
		Assert.Equal(128, cut.Labels.Count);
		Assert.All(cut.Labels.Values, v => Assert.True(v.Length <= 1024));
		Assert.Equal(4096, cut.Annotations["description"].Length);
		Assert.True(signal.Trimmed);
	}

	[Fact]
	public void Parse_LongGroupKeys_StayDistinct()
	{
		JsonObject first = Payload.Envelope("4", Payload.Member(1));
		JsonObject second = Payload.Envelope("4", Payload.Member(1));
		first["groupKey"] = new string('k', 5000) + "a";
		second["groupKey"] = new string('k', 5000) + "b";

		string one = Parse(first).GroupKey;
		string two = Parse(second).GroupKey;

		Assert.True(one.Length <= 1024);
		Assert.NotEqual(one, two);
	}

	[Fact]
	public void Parse_ASurrogatePairAtTheCut_IsNotSplit()
	{
		JsonObject body = Payload.Envelope("4", Payload.Member(1));
		body["commonAnnotations"] = new JsonObject { ["summary"] = new string('a', 4095) + "\U0001F600" };

		string summary = Parse(body).Annotations["summary"];

		Assert.Equal(4095, summary.Length);
	}

	[Fact]
	public void Parse_TooManyMembers_CutsResolvedOnesBeforeFiringOnes()
	{
		JsonObject[] members = [.. Enumerable.Range(0, 501).Select(i => Payload.Member(i))];
		members[0]["status"] = "resolved";

		AlertSignalV1 signal = Parse(Payload.Envelope("4", members));

		Assert.All(signal.Members, m => Assert.Equal(AlertSignalStatusV1.Firing, m.Status));
		Assert.Equal(1, signal.TruncatedCount);
	}

	[Theory]
	[InlineData("-1")]
	[InlineData("1.5")]
	[InlineData("\"3\"")]
	public void Parse_AnUnusableTruncatedCount_CountsNothing(string count)
	{
		JsonObject body = Payload.Object("alertmanager-firing");
		body["truncatedAlerts"] = JsonNode.Parse(count);

		Assert.Equal(0, Parse(body).TruncatedCount);
	}

	[Fact]
	public void Parse_UnusableEntries_AreLeftOut()
	{
		JsonObject member = Payload.Member(1);
		member["labels"] = new JsonObject { ["\u0001"] = "no name", ["number"] = 1, ["a\tb"] = "first", ["a b"] = "second" };
		member["annotations"] = "none";
		member["status"] = "pending";
		member["fingerprint"] = "";
		member["startsAt"] = "10:00:00.000";
		member["generatorURL"] = "ftp://files.example/x";

		AlertSignalMemberV1 parsed = Parse(Payload.Envelope("4", member)).Members[0];

		Assert.Equal("first", Assert.Single(parsed.Labels).Value);
		Assert.Empty(parsed.Annotations);
		Assert.Equal(AlertSignalStatusV1.Firing, parsed.Status);
		Assert.Null(parsed.Fingerprint);
		Assert.Null(parsed.StartsAt);
		Assert.Null(parsed.GeneratorUrl);
	}
}
