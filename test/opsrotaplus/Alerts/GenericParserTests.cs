// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.OpsRotaPlus.Alerts;

[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class GenericParserTests
{
	private static GenericAlertOptions Options()
	{
		GenericAlertOptions options = new()
		{
			KeyPath = "id",
			StatusPath = "state",
			LabelsPath = "tags",
			StartsAtPath = "raised",
			GeneratorUrlPath = "link"
		};
		options.ResolvedValues.Add("closed");
		options.Labels["ticket"] = "ticket";
		options.Annotations["summary"] = "details.summary";
		return options;
	}

	private static AlertSignalV1 Parse(JsonNode? body, GenericAlertOptions? options = null)
		=> GenericAlertParser.Parse(body, "jobs", options ?? Options());

	[Fact]
	public void Parse_ConfiguredPaths_BuildOneMember()
	{
		AlertSignalV1 signal = Parse(Payload.Fixture("generic-event"));

		Assert.Equal("jobs", signal.Source);
		Assert.Equal("backup-nightly-42", signal.GroupKey);
		Assert.Equal(AlertSignalStatusV1.Firing, signal.Status);
		Assert.Equal("backup", signal.Labels["service"]);
		Assert.Equal("3", signal.Labels["attempt"]);
		Assert.Equal("REQ-100", signal.Labels["ticket"]);
		Assert.False(signal.Labels.ContainsKey("nested"));
		Assert.Equal("Backup failed", signal.Annotations["summary"]);
		AlertSignalMemberV1 member = Assert.Single(signal.Members);
		Assert.Equal("backup-nightly-42", member.Fingerprint);
		Assert.Equal(new DateTimeOffset(2026, 3, 3, 1, 2, 3, TimeSpan.Zero), member.StartsAt);
		Assert.Equal("https://backup.example/jobs/42", member.GeneratorUrl);
	}

	[Theory]
	[InlineData("CLOSED", AlertSignalStatusV1.Resolved)]
	[InlineData("resolved", AlertSignalStatusV1.Firing)]
	[InlineData(null, AlertSignalStatusV1.Firing)]
	public void Parse_State_IsResolvedOnlyForAConfiguredValue(string? state, AlertSignalStatusV1 expected)
	{
		JsonObject body = Payload.Object("generic-event");
		body["state"] = state;

		Assert.Equal(expected, Parse(body).Status);
	}

	[Theory]
	[InlineData("resolved")]
	[InlineData("OK")]
	public void Parse_WithoutResolvedValues_UsesResolvedAndOk(string state)
	{
		JsonObject body = Payload.Object("generic-event");
		body["state"] = state;
		GenericAlertOptions options = new() { KeyPath = "id", StatusPath = "state" };

		Assert.Equal(AlertSignalStatusV1.Resolved, Parse(body, options).Status);
	}

	[Theory]
	[InlineData("null")]
	[InlineData("\"\"")]
	[InlineData("{}")]
	[InlineData("[1]")]
	public void Parse_UnusableKey_NamesTheSettingAndNotTheContent(string key)
	{
		JsonObject body = Payload.Object("generic-event");
		body["id"] = JsonNode.Parse(key);

		AlertParseException exception = Assert.Throws<AlertParseException>(() => Parse(body));
		Assert.Contains("Generic:KeyPath", exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("backup", exception.Message, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("")]
	[InlineData("  ")]
	[InlineData("a..b")]
	[InlineData("length(id, id)")]
	[InlineData("abs(id)")]
	public void Parse_BadKeyPath_NamesTheSetting(string path)
	{
		GenericAlertOptions options = new() { KeyPath = path };

		AlertParseException exception = Assert.Throws<AlertParseException>(() => Parse(Payload.Fixture("generic-event"), options));
		Assert.Contains("Generic:KeyPath", exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("backup", exception.Message, StringComparison.Ordinal);
	}

	[Fact]
	public void Parse_BadLabelPath_NamesTheSetting()
	{
		GenericAlertOptions options = new() { KeyPath = "id" };
		options.Labels["team"] = "[";

		AlertParseException exception = Assert.Throws<AlertParseException>(() => Parse(Payload.Fixture("generic-event"), options));
		Assert.Contains("Generic:Labels:team", exception.Message, StringComparison.Ordinal);
	}

	[Fact]
	public void Parse_NoBody_IsRefused()
		=> Assert.Throws<AlertParseException>(() => Parse(null));

	[Theory]
	[InlineData("true", "true")]
	[InlineData("false", "false")]
	[InlineData("12.5", "12.5")]
	public void Parse_AKeyThatIsNotAText_IsWritten(string key, string expected)
	{
		JsonObject body = Payload.Object("generic-event");
		body["id"] = JsonNode.Parse(key);

		Assert.Equal(expected, Parse(body).GroupKey);
	}

	[Fact]
	public void Parse_HalfACharacterInTheKey_IsRefused()
		=> Assert.Throws<AlertParseException>(() => Parse(JsonNode.Parse("""{"id":"\ud800"}""")));
}
