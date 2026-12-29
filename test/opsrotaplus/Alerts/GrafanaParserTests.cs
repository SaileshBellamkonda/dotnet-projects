// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.OpsRotaPlus.Alerts;

// Grafana sends the envelope of Alertmanager with version "1" and adds orgId, title, state and message.
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class GrafanaParserTests
{
	private static AlertSignalV1 Parse(JsonNode? body)
		=> GrafanaParser.Parse(body, "graf");

	[Fact]
	public void Parse_Firing_PutsTheOrganisationIntoTheSource()
	{
		AlertSignalV1 signal = Parse(Payload.Fixture("grafana-firing"));

		Assert.Equal("graf/org/1", signal.Source);
		Assert.Equal(AlertSignalStatusV1.Firing, signal.Status);
		Assert.Equal("medium", signal.Labels["severity"]);
		Assert.Equal("[FIRING:1] CpuHot", signal.Annotations["title"]);
		Assert.Equal("**Firing** Value: 97", signal.Annotations["message"]);
		Assert.Equal("CPU is hot", signal.Annotations["summary"]);
		AlertSignalMemberV1 member = Assert.Single(signal.Members);
		Assert.Equal("aaaa000011112222", member.Fingerprint);
		Assert.Equal(new DateTimeOffset(2026, 3, 2, 7, 0, 0, TimeSpan.Zero), member.StartsAt);
	}

	[Fact]
	public void Parse_TwoOrganisations_DoNotShareASource()
		=> Assert.NotEqual(Parse(Payload.Fixture("grafana-firing")).Source, Parse(Payload.Fixture("grafana-truncated")).Source);

	[Fact]
	public void Parse_Resolved_IsResolved()
		=> Assert.Equal(AlertSignalStatusV1.Resolved, Parse(Payload.Fixture("grafana-resolved")).Status);

	[Fact]
	public void Parse_Mixed_KeepsTheStateOfEachMember()
		=> Assert.Equal(
			[AlertSignalStatusV1.Firing, AlertSignalStatusV1.Resolved],
			Parse(Payload.Fixture("grafana-mixed")).Members.Select(m => m.Status));

	[Fact]
	public void Parse_Truncated_Counts()
		=> Assert.Equal(3, Parse(Payload.Fixture("grafana-truncated")).TruncatedCount);

	[Fact]
	public void Parse_AnAnnotationNamedTitle_IsNotReplaced()
	{
		JsonObject body = Payload.Object("grafana-firing");
		body["commonAnnotations"] = new JsonObject { ["title"] = "mine" };

		Assert.Equal("mine", Parse(body).Annotations["title"]);
	}

	[Fact]
	public void Parse_AlertmanagerVersion_IsRefused()
		=> Assert.Throws<AlertParseException>(() => Parse(Payload.Fixture("alertmanager-firing")));

	[Fact]
	public void Parse_WithoutOrganisationTitleAndMessage_KeepsTheHookAsSource()
	{
		JsonObject body = Payload.Object("grafana-firing");
		body.Remove("orgId");
		body.Remove("title");
		body.Remove("message");

		AlertSignalV1 signal = Parse(body);

		Assert.Equal("graf", signal.Source);
		Assert.False(signal.Annotations.ContainsKey("title"));
	}

	[Fact]
	public void Parse_HalfACharacterInTheTitle_IsRefused()
	{
		string json = Payload.Fixture("grafana-firing").ToJsonString().Replace("[FIRING:1] CpuHot", "\\ud800", StringComparison.Ordinal);

		Assert.Throws<AlertParseException>(() => Parse(JsonNode.Parse(json)));
	}
}
