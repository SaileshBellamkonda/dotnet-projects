// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json.Nodes;

using GoldBull.OpsRotaPlus.Alerts;
using GoldBull.OpsRotaPlus.Workflow.Internal;

namespace GoldBull.OpsRotaPlus.Workflow.Intake;

/// <summary>
/// Tests the steps that read a delivery and apply it to the alerts. Each step is also run twice, because the engine may
/// run one again. The expectations follow one rule: a page that is lost without anyone noticing is the worst outcome, so
/// whatever is unsure keeps an alert open or opens one.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
public sealed class IntakeStepsTests
{
	private static Task<IntakeHost> HostAsync(Action<OpsRotaPlusStepsOptions>? steps = null, Action<OpsRotaPlusIntakeOptions>? intake = null)
		=> IntakeHost.StartAsync(steps, intake, worker: false);

	private static JsonArray Members(Alert alert) => alert.Data["members"]!.AsArray();

	[Fact]
	public async Task AFiringDelivery_AppliedTwice_OpensOneAlertInTheDocumentedShape()
	{
		IntakeHost host = await HostAsync();
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		JsonObject member = Deliveries.Member("a");
		member["labels"]!["ticket"] = "INC0001";
		JsonObject body = Deliveries.Group(member);

		ParseAlertResultV1 parsed = await host.Steps.ParseAlertAsync(new ParseAlertRequestV1(Deliveries.HOOK, body), host.Token);
		ApplyAlertRequestV1 request = new(Deliveries.HOOK, parsed.Routes);
		ApplyAlertResultV1 first = await host.Steps.ApplyAlertAsync(request, host.Token);
		ApplyAlertResultV1 second = await host.Steps.ApplyAlertAsync(request, host.Token);

		Assert.Equal((1, 0), (first.Opened, first.Updated));
		Assert.Equal((0, 1), (second.Opened, second.Updated));
		Alert alert = Assert.Single(host.Alerts.Alerts);
		Assert.Equal(IntakeHost.GroupId, alert.AssignmentGroupId);
		Assert.Equal(AlertSeverity.Critical, alert.Severity);
		Assert.Equal("INC0001", alert.TicketReference);
		Assert.Equal(Deliveries.HOOK, alert.Data["source"]!.GetValue<string>());
		Assert.Equal("DiskFull", alert.Data["labels"]!["alertname"]!.GetValue<string>());
		Assert.Equal("a", Assert.Single(Members(alert))!["fingerprint"]!.GetValue<string>());
		Assert.Equal(1, alert.Data["memberCount"]!.GetValue<int>());
		Assert.False(alert.Data["truncated"]!.GetValue<bool>());
	}

	[Fact]
	public async Task ARepeatWithAnotherMember_MergesByFingerprint()
	{
		IntakeHost host = await HostAsync();
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		await host.DeliverAsync(Deliveries.Group(Deliveries.Member("a"), Deliveries.Member("b")));

		await host.DeliverAsync(Deliveries.Group(Deliveries.Member("b", firing: false), Deliveries.Member("c")));

		Alert alert = Assert.Single(host.Alerts.Alerts);
		Assert.Equal(AlertStatus.Open, alert.Status);
		Dictionary<string, string> states = Members(alert).ToDictionary(
			member => member!["fingerprint"]!.GetValue<string>(), member => member!["status"]!.GetValue<string>(), StringComparer.Ordinal);
		Assert.Equal(3, states.Count);
		Assert.Equal(("firing", "resolved", "firing"), (states["a"], states["b"], states["c"]));
		Assert.Equal(3, alert.Data["memberCount"]!.GetValue<int>());
	}

	// The level conditions of the escalation read the data with JSON Logic, so a label has to sit where they look.
	[Theory]
	[InlineData(AlertFormat.Alertmanager)]
	[InlineData(AlertFormat.Grafana)]
	[InlineData(AlertFormat.Generic)]
	public async Task ALevelConditionOnALabel_MatchesTheDataOfEveryParser(AlertFormat format)
	{
		IntakeHost host = await HostAsync(intake: options =>
		{
			AlertSourceOptions source = new() { Format = format, DefaultAssignmentGroup = IntakeHost.GroupId };
			source.Generic.KeyPath = "id";
			source.Generic.LabelsPath = "tags";
			options.Sources["any"] = source;
		});
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		JsonNode body = format switch
		{
			AlertFormat.Alertmanager => Deliveries.Group(Deliveries.Member("a")),
			AlertFormat.Grafana => Grafana(),
			_ => new JsonObject { ["id"] = "disk-1", ["tags"] = new JsonObject { ["alertname"] = "DiskFull" } },
		};

		await host.DeliverAsync(body, "any");

		JsonNode condition = JsonNode.Parse("""{"==":[{"var":"labels.alertname"},"DiskFull"]}""")!;
		Assert.Equal(EscalationConditionResult.Matched, EscalationConditions.Evaluate(condition, Assert.Single(host.Alerts.Alerts).Data));

		static JsonObject Grafana()
		{
			JsonObject body = Deliveries.Group(Deliveries.Member("a"));
			body["version"] = "1";
			return body;
		}
	}

	[Fact]
	public async Task ALargeGroup_IsTrimmedOnOpenAndOnUpdate_AndKeepsItsCount()
	{
		IntakeHost host = await HostAsync();
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		string text = new('x', 1800);
		JsonObject body = Deliveries.Group([.. Enumerable.Range(0, 130).Select(index => Deliveries.Member($"m{index}", description: text))]);
		Assert.True(Encoding.UTF8.GetByteCount(body.ToJsonString()) > 256 * 1024);

		await host.DeliverAsync(body);
		Alert opened = Assert.Single(host.Alerts.Alerts);
		AssertTrimmed(opened, 130);

		await host.DeliverAsync(Deliveries.Group([.. Enumerable.Range(130, 130).Select(index => Deliveries.Member($"m{index}", description: text))]));

		Alert updated = Assert.Single(host.Alerts.Alerts);
		Assert.True(updated.Data["memberCount"]!.GetValue<int>() >= 130);
		AssertTrimmed(updated, updated.Data["memberCount"]!.GetValue<int>());

		static void AssertTrimmed(Alert alert, int count)
		{
			Assert.True(Encoding.UTF8.GetByteCount(alert.Data.ToJsonString()) <= 64 * 1024);
			Assert.True(alert.Data["truncated"]!.GetValue<bool>());
			Assert.Equal(count, alert.Data["memberCount"]!.GetValue<int>());
		}
	}

	[Fact]
	public async Task AResolvedDelivery_ResolvesTheOpenAlertOnceAsTheSource()
	{
		IntakeHost host = await HostAsync();
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		await host.DeliverAsync(Deliveries.Group(Deliveries.Member("a")));
		JsonObject resolved = Deliveries.Group(Deliveries.Member("a", firing: false));

		ApplyAlertResultV1 first = await host.DeliverAsync(resolved);
		ApplyAlertResultV1 second = await host.DeliverAsync(resolved);

		Assert.Equal((1, 0), (first.Resolved, second.Resolved));
		Alert alert = Assert.Single(host.Alerts.Alerts);
		Assert.Equal(AlertStatus.Resolved, alert.Status);
		Assert.Equal("source:alertmanager", alert.ResolvedBy!.Name);
		Assert.Equal("resolved", Assert.Single(Members(alert))!["status"]!.GetValue<string>());
		Assert.Single(host.Alerts.Events, entry => entry.Kind == AlertEventKind.Resolved);
	}

	[Fact]
	public async Task AResolvedDeliveryWithoutAnOpenAlert_CreatesNothing()
	{
		IntakeHost host = await HostAsync();
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);

		ApplyAlertResultV1 result = await host.DeliverAsync(Deliveries.Group(Deliveries.Member("a", firing: false)));

		Assert.Equal(1, result.Ignored);
		Assert.Empty(host.Alerts.Alerts);
	}

	// The sender repeats the firing it sent before the resolve; the times are the sender's only, years behind ours.
	[Fact]
	public async Task AFiringTheSourceAlreadyResolved_IsIgnored_AndANewStartOpensAgain()
	{
		IntakeHost host = await HostAsync();
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		JsonObject firing = Deliveries.Group(Deliveries.Member("a"), Deliveries.Member("b"));
		await host.DeliverAsync(firing);
		await host.DeliverAsync(Deliveries.Group(Deliveries.Member("a", firing: false), Deliveries.Member("b", firing: false)));

		ApplyAlertResultV1 late = await host.DeliverAsync(firing);

		Assert.Equal((0, 1), (late.Opened, late.Ignored));
		Assert.Single(host.Alerts.Alerts);

		ApplyAlertResultV1 again = await host.DeliverAsync(Deliveries.Group(Deliveries.Member("a", startsAt: Deliveries.Start.AddHours(1))));

		Assert.Equal(1, again.Opened);
		Assert.Equal(2, host.Alerts.Alerts.Count);
	}

	[Fact]
	public async Task AFiringWithOneMemberNotResolved_Opens()
	{
		IntakeHost host = await HostAsync();
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		await host.DeliverAsync(Deliveries.Group(Deliveries.Member("a")));
		await host.DeliverAsync(Deliveries.Group(Deliveries.Member("a", firing: false)));

		ApplyAlertResultV1 result = await host.DeliverAsync(Deliveries.Group(Deliveries.Member("a"), Deliveries.Member("b")));

		Assert.Equal(1, result.Opened);
	}

	[Fact]
	public async Task AMemberWithoutAStartTime_IsNeverIgnored()
	{
		IntakeHost host = await HostAsync();
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		await host.DeliverAsync(Deliveries.Group(Deliveries.Member("a", noStart: true)));
		await host.DeliverAsync(Deliveries.Group(Deliveries.Member("a", firing: false, noStart: true)));

		ApplyAlertResultV1 result = await host.DeliverAsync(Deliveries.Group(Deliveries.Member("a", noStart: true)));

		Assert.Equal(1, result.Opened);
	}

	// A member the sender cut from the delivery may be one that started again.
	[Fact]
	public async Task ATruncatedFiring_IsNeverIgnored()
	{
		IntakeHost host = await HostAsync();
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		await host.DeliverAsync(Deliveries.Group(Deliveries.Member("a")));
		await host.DeliverAsync(Deliveries.Group(Deliveries.Member("a", firing: false)));

		ApplyAlertResultV1 result = await host.DeliverAsync(Deliveries.Group(3, Deliveries.Member("a")));

		Assert.Equal(1, result.Opened);
	}

	// The sender fired, resolved and fired again, and the resolve arrives after the second firing.
	[Fact]
	public async Task AResolveOlderThanAFiringMember_KeepsTheAlertOpen()
	{
		IntakeHost host = await HostAsync();
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		await host.DeliverAsync(Deliveries.Group(Deliveries.Member("a")));
		await host.DeliverAsync(Deliveries.Group(Deliveries.Member("a", startsAt: Deliveries.Start.AddHours(1))));

		ApplyAlertResultV1 result = await host.DeliverAsync(Deliveries.Group(Deliveries.Member("a", firing: false)));

		Assert.Equal(0, result.Resolved);
		Alert alert = Assert.Single(host.Alerts.Alerts);
		Assert.Equal(AlertStatus.Open, alert.Status);
		Assert.Equal("firing", Assert.Single(Members(alert))!["status"]!.GetValue<string>());
	}

	// A second delivery is applied between the look at the alert and its resolve.
	[Fact]
	public async Task AFiringAppliedWhileItsOlderResolveRuns_LeavesAnOpenAlert()
	{
		IntakeHost host = await HostAsync();
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		await host.DeliverAsync(Deliveries.Group(Deliveries.Member("a")));
		host.Alerts.BeforeResolve = () => host.DeliverAsync(Deliveries.Group(Deliveries.Member("a", startsAt: Deliveries.Start.AddHours(1))));

		await host.DeliverAsync(Deliveries.Group(Deliveries.Member("a", firing: false)));

		Alert open = Assert.Single(host.Alerts.Alerts, alert => alert.Status == AlertStatus.Open);
		Assert.Equal("firing", Assert.Single(Members(open))!["status"]!.GetValue<string>());
	}

	// The alert is resolved between the report of a repeat and the update of its data.
	[Fact]
	public async Task AFiringWhoseAlertIsResolvedMeanwhile_OpensAgain()
	{
		IntakeHost host = await HostAsync();
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		await host.DeliverAsync(Deliveries.Group(Deliveries.Member("a")));
		host.Alerts.BeforeUpdate = () => host.Alerts.Store.ResolveAsync(host.Alerts.Alerts[0].Id, new AlertActor { Name = "person" }, host.Token);

		ApplyAlertResultV1 result = await host.DeliverAsync(Deliveries.Group(Deliveries.Member("a"), Deliveries.Member("b")));

		Assert.Equal(1, result.Opened);
		Assert.Single(host.Alerts.Alerts, alert => alert.Status == AlertStatus.Open);
	}

	[Fact]
	public async Task AFiringAfterAManualResolve_OpensANewAlert()
	{
		IntakeHost host = await HostAsync();
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		JsonObject firing = Deliveries.Group(Deliveries.Member("a"));
		await host.DeliverAsync(firing);
		await host.Alerts.Store.ResolveAsync(host.Alerts.Alerts[0].Id, new AlertActor { Name = "person" }, host.Token);

		ApplyAlertResultV1 result = await host.DeliverAsync(firing);

		Assert.Equal(1, result.Opened);
	}

	// Alertmanager works out the status of a delivery after cutting it, so alerts that were cut may still fire.
	[Fact]
	public async Task ATruncatedResolvedDelivery_ResolvesNothing_AndRecordsTheCut()
	{
		IntakeHost host = await HostAsync();
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		await host.DeliverAsync(Deliveries.Group(Deliveries.Member("a")));

		ApplyAlertResultV1 result = await host.DeliverAsync(Deliveries.Group(2, Deliveries.Member("a", firing: false)));

		Assert.Equal(0, result.Resolved);
		Alert alert = Assert.Single(host.Alerts.Alerts);
		Assert.Equal(AlertStatus.Open, alert.Status);
		Assert.True(alert.Data["truncated"]!.GetValue<bool>());
		Assert.Equal(3, alert.Data["memberCount"]!.GetValue<int>());
	}

	// With one alert per item, an item the delivery lists as resolved is resolved; only the items it cut are unknown.
	[Fact]
	public async Task ATruncatedResolvedDelivery_WithOneAlertPerItem_ResolvesWhatItLists()
	{
		IntakeHost host = await HostAsync(intake: options =>
		{
			AlertSourceOptions source = IntakeHost.Source(IntakeHost.GroupId);
			source.GroupBy = AlertGrouping.Alert;
			options.Sources["split"] = source;
		});
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		await host.DeliverAsync(Deliveries.Group(Deliveries.Member("a"), Deliveries.Member("b")), "split");

		ApplyAlertResultV1 result = await host.DeliverAsync(Deliveries.Group(2, Deliveries.Member("a", firing: false)), "split");
		ApplyAlertResultV1 late = await host.DeliverAsync(Deliveries.Group(2, Deliveries.Member("a")), "split");

		Assert.Equal(1, result.Resolved);
		Assert.Equal((0, 1), (late.Opened, late.Ignored));
		Alert resolved = Assert.Single(host.Alerts.Alerts, alert => alert.Status == AlertStatus.Resolved);
		Assert.Equal(1, resolved.Data["memberCount"]!.GetValue<int>());
		Assert.False(resolved.Data["truncated"]!.GetValue<bool>());
		Assert.Single(host.Alerts.Alerts, alert => alert.Status == AlertStatus.Open);
	}

	[Fact]
	public async Task AnUnroutableFiringAlert_FailsAfterTheRoutableOnesAreOpened()
	{
		IntakeHost host = await HostAsync(intake: options =>
		{
			AlertSourceOptions source = new() { Format = AlertFormat.Alertmanager, GroupBy = AlertGrouping.Alert };
			source.Rules.Add(new AlertRoutingRule { Condition = """{"==":[{"var":"labels.team"},"web"]}""", AssignmentGroupId = IntakeHost.GroupId });
			options.Sources["split"] = source;
		});
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		JsonObject body = Deliveries.Group(Deliveries.Member("a", team: "db"), Deliveries.Member("b"));

		ParseAlertResultV1 parsed = await host.Steps.ParseAlertAsync(new ParseAlertRequestV1("split", body), host.Token);
		ApplyAlertRequestV1 request = new("split", parsed.Routes);

		Assert.Empty(parsed.InvalidRules);
		await Assert.ThrowsAsync<IntakeUnroutableException>(() => host.Steps.ApplyAlertAsync(request, host.Token));
		await Assert.ThrowsAsync<IntakeUnroutableException>(() => host.Steps.ApplyAlertAsync(request, host.Token));
		Assert.Single(host.Alerts.Alerts);
	}

	[Theory]
	[InlineData("default group")]
	[InlineData("rule")]
	public async Task AnAlertForAGroupThatDoesNotExist_IsUnroutable_AfterTheRoutableOnesAreOpened(string setting)
	{
		bool byRule = setting == "rule";
		Guid unknown = Guid.NewGuid();
		IntakeHost host = await HostAsync(intake: options =>
		{
			AlertSourceOptions source = IntakeHost.Source(byRule ? IntakeHost.GroupId : unknown);
			source.GroupBy = AlertGrouping.Alert;
			source.Rules.Add(new AlertRoutingRule
			{
				Condition = byRule ? """{"==":[{"var":"labels.team"},"web"]}""" : """{"==":[{"var":"labels.team"},"db"]}""",
				AssignmentGroupId = byRule ? unknown : IntakeHost.GroupId,
			});
			options.Sources["split"] = source;
		});
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		JsonObject body = Deliveries.Group(Deliveries.Member("a", team: "web"), Deliveries.Member("b", team: "db"));

		await Assert.ThrowsAsync<IntakeUnroutableException>(() => host.DeliverAsync(body, "split"));

		Assert.Equal(IntakeHost.GroupId, Assert.Single(host.Alerts.Alerts).AssignmentGroupId);
	}

	// Its alert exists and escalates, so the repeat still updates it; a failure page would hold the update back.
	[Fact]
	public async Task ARepeatOfAnOpenAlert_IsApplied_WhenItsRouteNowNamesNoExistingGroup()
	{
		IntakeHost host = await HostAsync();
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		await host.DeliverAsync(Deliveries.Group(Deliveries.Member("a")));
		ParseAlertResultV1 parsed = await host.Steps.ParseAlertAsync(
			new ParseAlertRequestV1(Deliveries.HOOK, Deliveries.Group(Deliveries.Member("a"), Deliveries.Member("b"))), host.Token);

		ApplyAlertResultV1 result = await host.Steps.ApplyAlertAsync(
			new ApplyAlertRequestV1(Deliveries.HOOK, [.. parsed.Routes.Select(route => route with { AssignmentGroupId = Guid.NewGuid() })]),
			host.Token);

		Assert.Equal((0, 1), (result.Opened, result.Updated));
		Assert.Equal(2, Members(Assert.Single(host.Alerts.Alerts)).Count);
	}

	// A new member can take the routing label out of the labels the group shares, so a later delivery matches no rule.
	[Fact]
	public async Task ARepeatOfAnOpenAlert_IsApplied_WhenItNowMatchesNoRuleAndThereIsNoDefaultGroup()
	{
		IntakeHost host = await HostAsync(intake: options =>
		{
			AlertSourceOptions source = IntakeHost.Source(group: null);
			source.Rules.Add(new AlertRoutingRule { Condition = """{"==":[{"var":"labels.team"},"web"]}""", AssignmentGroupId = IntakeHost.GroupId });
			options.Sources["team"] = source;
		});
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		JsonObject shared = Deliveries.Group(Deliveries.Member("a"));
		shared["commonLabels"]!["team"] = "web";
		await host.DeliverAsync(shared, "team");

		ApplyAlertResultV1 result = await host.DeliverAsync(Deliveries.Group(Deliveries.Member("a"), Deliveries.Member("b", team: "db")), "team");

		Assert.Equal((0, 1), (result.Opened, result.Updated));
		Alert alert = Assert.Single(host.Alerts.Alerts);
		Assert.Equal((IntakeHost.GroupId, 2), (alert.AssignmentGroupId, Members(alert).Count));
	}

	// The alert that was open is resolved, so a late copy opens nothing and needs no group to say so.
	[Fact]
	public async Task ALateCopyThatMatchesNoGroup_IsIgnored()
	{
		IntakeHost host = await HostAsync(intake: options =>
		{
			AlertSourceOptions source = IntakeHost.Source(group: null);
			source.Rules.Add(new AlertRoutingRule { Condition = """{"==":[{"var":"labels.team"},"web"]}""", AssignmentGroupId = IntakeHost.GroupId });
			options.Sources["team"] = source;
		});
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		JsonObject shared = Deliveries.Group(Deliveries.Member("a"));
		shared["commonLabels"]!["team"] = "web";
		await host.DeliverAsync(shared, "team");
		await host.DeliverAsync(Deliveries.Group(Deliveries.Member("a", firing: false)), "team");

		ApplyAlertResultV1 result = await host.DeliverAsync(Deliveries.Group(Deliveries.Member("a")), "team");

		Assert.Equal(1, result.Ignored);
		Assert.Single(host.Alerts.Alerts);
	}

	[Fact]
	public async Task AHookWithoutSourceSettings_FailsAndNamesTheHook()
	{
		IntakeHost host = await HostAsync();
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);

		IntakeUnconfiguredException failure = await Assert.ThrowsAsync<IntakeUnconfiguredException>(
			() => host.Steps.ParseAlertAsync(new ParseAlertRequestV1("nagios", new JsonObject()), host.Token));

		Assert.Contains("nagios", failure.Message, StringComparison.Ordinal);
	}

	// A delivery without any alert applies nothing, so it must not count as applied.
	[Theory]
	[InlineData("""{"version":"9","secret":"S3CRET"}""")]
	[InlineData("""{"version":"4","groupKey":"g","status":"firing","alerts":[],"secret":"S3CRET"}""")]
	public async Task AnUnreadableDelivery_FailsWithoutQuotingTheBody(string body)
	{
		IntakeHost host = await HostAsync();
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);

		AlertParseException failure = await Assert.ThrowsAsync<AlertParseException>(
			() => host.Steps.ParseAlertAsync(new ParseAlertRequestV1(Deliveries.HOOK, JsonNode.Parse(body)), host.Token));

		Assert.DoesNotContain("S3CRET", failure.ToString(), StringComparison.Ordinal);
	}

	// The engine records the text of a step failure in history, and a store may quote what it was given.
	[Fact]
	public async Task AStoreFailure_IsReplacedByATextThatHoldsNoneOfIts()
	{
		IntakeHost host = await HostAsync();
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		host.Alerts.CreateFault = _ => new InvalidOperationException("Key (data)=(S3CRET) is wrong.");

		IntakeFailedException failure = await Assert.ThrowsAsync<IntakeFailedException>(
			() => host.DeliverAsync(Deliveries.Group(Deliveries.Member("a"))));

		Assert.Contains(nameof(InvalidOperationException), failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("S3CRET", failure.ToString(), StringComparison.Ordinal);
		Assert.DoesNotContain(host.Logs.Lines, line => line.Contains("S3CRET", StringComparison.Ordinal));
	}
}
