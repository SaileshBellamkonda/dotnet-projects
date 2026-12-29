// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.OpsRotaPlus.Alerts;

[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AlertRouterTests
{
	private static readonly Guid DbTeam = new("aaaaaaaa-0000-0000-0000-000000000001");

	private static readonly Guid WebTeam = new("aaaaaaaa-0000-0000-0000-000000000002");

	private static readonly Guid Everyone = new("aaaaaaaa-0000-0000-0000-000000000003");

	private static AlertSignalV1 Signal(string fixture)
		=> AlertmanagerParser.Parse(Payload.Fixture(fixture), "prod");

	private static AlertRoutingRule Rule(string condition, Guid group)
		=> new() { Condition = condition, AssignmentGroupId = group };

	private static AlertRoutingRule Team(string team, Guid group)
		=> Rule($$$"""{"==":[{"var":"labels.team"},"{{{team}}}"]}""", group);

	[Fact]
	public void Route_Rules_AreTriedInOrder()
	{
		AlertSourceOptions source = new() { DefaultAssignmentGroup = Everyone };
		source.Rules.Add(Team("web", WebTeam));
		source.Rules.Add(Team("db", DbTeam));
		source.Rules.Add(Rule("""{"==":[1,1]}""", WebTeam));

		AlertRouteV1 route = Assert.Single(AlertRouter.Route(Signal("alertmanager-firing"), source).Routes);

		Assert.Equal(DbTeam, route.AssignmentGroupId);
		Assert.False(route.IsUnroutable);
	}

	[Fact]
	public void Route_NoMatch_UsesTheDefaultGroup()
	{
		AlertSourceOptions source = new() { DefaultAssignmentGroup = Everyone };
		source.Rules.Add(Team("web", WebTeam));

		Assert.Equal(Everyone, Assert.Single(AlertRouter.Route(Signal("alertmanager-firing"), source).Routes).AssignmentGroupId);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("00000000-0000-0000-0000-000000000000")]
	public void Route_NoMatchAndNoDefault_IsUnroutable(string? defaultGroup)
	{
		AlertSourceOptions source = new() { DefaultAssignmentGroup = defaultGroup is null ? null : Guid.Parse(defaultGroup) };

		AlertRouteV1 route = Assert.Single(AlertRouter.Route(Signal("alertmanager-firing"), source).Routes);

		Assert.True(route.IsUnroutable);
		Assert.Null(route.AssignmentGroupId);
	}

	[Fact]
	public void Route_ResolvedWithoutAGroup_IsNotUnroutable()
		=> Assert.False(Assert.Single(AlertRouter.Route(Signal("alertmanager-resolved"), new()).Routes).IsUnroutable);

	[Theory]
	[InlineData("")]
	[InlineData("not json")]
	[InlineData("{}")]
	[InlineData("\"yes\"")]
	[InlineData("""{"==":[1,1],"!=":[1,2]}""")]
	[InlineData("""{"no_such_operator":[1]}""")]
	[InlineData("""{"+":["a","b"],"x":1}""")]
	public void Route_ARuleThatCannotBeEvaluated_IsReportedAndDoesNotMatch(string condition)
	{
		AlertSourceOptions source = new() { DefaultAssignmentGroup = Everyone };
		source.Rules.Add(Rule(condition, DbTeam));

		AlertRouteResultV1 result = AlertRouter.Route(Signal("alertmanager-firing"), source);

		Assert.Equal([0], result.InvalidRules);
		Assert.Equal(Everyone, Assert.Single(result.Routes).AssignmentGroupId);
	}

	[Fact]
	public void Route_ARuleWithoutAGroup_IsReported()
	{
		AlertSourceOptions source = new();
		source.Rules.Add(Rule("""{"==":[1,1]}""", Guid.Empty));

		Assert.Equal([0], AlertRouter.Route(Signal("alertmanager-firing"), source).InvalidRules);
	}

	[Fact]
	public void Route_GroupByGroup_KeysOnSourceAndGroupKey()
	{
		AlertSourceOptions source = new();
		string firing = AlertRouter.Route(Signal("alertmanager-firing"), source).Routes[0].DedupKey;
		string resolved = AlertRouter.Route(Signal("alertmanager-resolved"), source).Routes[0].DedupKey;
		string other = AlertRouter.Route(Signal("alertmanager-mixed"), source).Routes[0].DedupKey;
		string otherSource = AlertRouter.Route(Signal("alertmanager-firing") with { Source = "test" }, source).Routes[0].DedupKey;

		Assert.Equal(firing, resolved);
		Assert.NotEqual(firing, other);
		Assert.NotEqual(firing, otherSource);
		Assert.StartsWith("alert:", firing, StringComparison.Ordinal);
		Assert.True(firing.Length <= 512);
	}

	[Fact]
	public void Route_GroupByAlert_GivesOneAlertForEachMember()
	{
		AlertSourceOptions source = new() { GroupBy = AlertGrouping.Alert, DefaultAssignmentGroup = Everyone };
		source.Rules.Add(Team("db", DbTeam));
		source.Rules.Add(Team("web", WebTeam));

		IReadOnlyList<AlertRouteV1> routes = AlertRouter.Route(Signal("alertmanager-mixed"), source).Routes;

		Assert.Equal(2, routes.Count);
		Assert.Equal([WebTeam, DbTeam], routes.Select(r => r.AssignmentGroupId!.Value));
		Assert.Equal([AlertSignalStatusV1.Firing, AlertSignalStatusV1.Resolved], routes.Select(r => r.Signal.Status));
		Assert.Equal("web", routes[0].Signal.Labels["team"]);
		Assert.Single(routes[0].Signal.Members);
		Assert.NotEqual(routes[0].DedupKey, routes[1].DedupKey);
	}

	// The cut alerts are others; an alert of its own holds its member in full, so nothing of it was lost.
	[Fact]
	public void Route_GroupByAlert_NoAlertCountsTheAlertsTheSenderCut()
	{
		AlertSignalV1 signal = Signal("alertmanager-mixed") with { TruncatedCount = 7 };

		IReadOnlyList<AlertRouteV1> split = AlertRouter.Route(signal, new() { GroupBy = AlertGrouping.Alert }).Routes;
		AlertRouteV1 grouped = Assert.Single(AlertRouter.Route(signal, new()).Routes);

		Assert.All(split, route => Assert.Equal(0, route.Signal.TruncatedCount));
		Assert.Equal(7, grouped.Signal.TruncatedCount);
	}

	[Fact]
	public void Route_GroupByAlert_MembersWithOneFingerprintShareAnAlert()
	{
		JsonObject body = Payload.Envelope("4", Payload.Member(1), Payload.Member(1));
		body["alerts"]![0]!["status"] = "resolved";

		AlertRouteV1 route = Assert.Single(
			AlertRouter.Route(AlertmanagerParser.Parse(body, "prod"), new() { GroupBy = AlertGrouping.Alert }).Routes);

		Assert.Equal(AlertSignalStatusV1.Firing, route.Signal.Status);
		Assert.Equal(2, route.Signal.Members.Count);
	}

	[Fact]
	public void Route_GroupByAlert_WithoutFingerprints_KeysOnTheLabels()
	{
		JsonObject first = Payload.Member(1);
		JsonObject second = Payload.Member(2);
		first.Remove("fingerprint");
		second.Remove("fingerprint");
		AlertSignalV1 signal = AlertmanagerParser.Parse(Payload.Envelope("4", first, second), "prod");
		AlertSourceOptions source = new() { GroupBy = AlertGrouping.Alert };

		IReadOnlyList<AlertRouteV1> routes = AlertRouter.Route(signal, source).Routes;

		Assert.Equal(2, routes.Count);
		Assert.Equal(routes.Select(r => r.DedupKey), AlertRouter.Route(signal, source).Routes.Select(r => r.DedupKey));
	}

	[Theory]
	[InlineData("CRITICAL", AlertSeverity.Critical)]
	[InlineData("low", AlertSeverity.Low)]
	[InlineData("P1", AlertSeverity.Critical)]
	[InlineData("odd", AlertSeverity.Medium)]
	[InlineData(null, AlertSeverity.Medium)]
	public void Route_Severity_ComesFromTheLabelThroughTheMap(string? value, AlertSeverity expected)
	{
		AlertSourceOptions source = new() { DefaultSeverity = AlertSeverity.Medium };
		source.SeverityMap["p1"] = AlertSeverity.Critical;
		AlertSignalV1 signal = Signal("alertmanager-firing") with
		{
			Labels = value is null ? new Dictionary<string, string>() : new Dictionary<string, string> { ["severity"] = value },
			Members = []
		};

		Assert.Equal(expected, AlertRouter.Route(signal, source).Routes[0].Signal.Severity);
	}

	[Fact]
	public void Route_NoSeverityAndNoDefault_LeavesItToTheService()
		=> Assert.Null(AlertRouter.Route(Signal("alertmanager-truncated"), new()).Routes[0].Signal.Severity);

	// The labels of a mixed group do not share a severity, so the highest of the firing members counts.
	[Fact]
	public void Route_Group_TakesTheHighestSeverityOfTheFiringMembers()
		=> Assert.Equal(AlertSeverity.Low, AlertRouter.Route(Signal("alertmanager-mixed"), new()).Routes[0].Signal.Severity);

	[Fact]
	public void Route_Ticket_ComesFromTheConfiguredLabel()
	{
		AlertRouteV1 route = AlertRouter.Route(Signal("alertmanager-mixed"), new() { TicketLabel = "ticket" }).Routes[0];

		Assert.Equal("INC0001", route.Signal.TicketReference);
		Assert.Null(AlertRouter.Route(Signal("alertmanager-mixed"), new()).Routes[0].Signal.TicketReference);
	}

	// The alert store refuses a longer reference, and a cut one would name another ticket.
	[Fact]
	public void Route_ATicketThatTheStoreRefuses_IsLeftOut()
	{
		AlertSignalV1 signal = Signal("alertmanager-firing") with
		{
			Labels = new Dictionary<string, string> { ["ticket"] = new string('1', 256) },
			Members = []
		};

		Assert.Null(AlertRouter.Route(signal, new() { TicketLabel = "ticket" }).Routes[0].Signal.TicketReference);
	}

	// The rule is well formed and fails only against the labels of an alert.
	[Fact]
	public void Route_ARuleThatFailsOnTheLabels_IsReportedAndDoesNotMatch()
	{
		AlertSourceOptions source = new() { DefaultAssignmentGroup = Everyone };
		source.Rules.Add(Rule("""{"~=":[{"var":"labels.nothing"},"a"]}""", DbTeam));

		AlertRouteResultV1 result = AlertRouter.Route(Signal("alertmanager-firing"), source);

		Assert.Equal([0], result.InvalidRules);
		Assert.Equal(Everyone, result.Routes[0].AssignmentGroupId);
	}
}
