// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;

using GoldBull.OpsRotaPlus.Alerts;

namespace GoldBull.OpsRotaPlus.Workflow.Intake;

/// <summary>
/// Tests deliveries and stored data that are less than complete, and deliveries that other callers keep changing the alert
/// of. As everywhere in the intake, whatever is unsure keeps an alert open, opens one or fails so that somebody is told.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
public sealed class IntakeEdgeTests
{
	private static readonly AlertActor Person = new() { Name = "person" };

	private static Task<IntakeHost> HostAsync(Action<OpsRotaPlusStepsOptions>? steps = null)
		=> IntakeHost.StartAsync(steps, worker: false);

	private static JsonArray Members(Alert alert) => alert.Data["members"]!.AsArray();

	private static JsonObject WithoutFingerprint(string instance, bool firing = true)
	{
		JsonObject member = Deliveries.Member(instance, firing);
		member.Remove("fingerprint");
		return member;
	}

	private static async Task<ApplyAlertRequestV1> ParseAsync(IntakeHost host, JsonNode body)
	{
		ParseAlertResultV1 parsed = await host.Steps.ParseAlertAsync(new ParseAlertRequestV1(Deliveries.HOOK, body), host.Token).ConfigureAwait(false);
		return new ApplyAlertRequestV1(Deliveries.HOOK, parsed.Routes);
	}

	// The labels are the identity of an alert that its sender gives no fingerprint.
	[Fact]
	public async Task MembersWithoutFingerprints_MergeByTheirLabels_AndALaterCopyIsNeverIgnored()
	{
		IntakeHost host = await HostAsync();
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		await host.DeliverAsync(Deliveries.Group(WithoutFingerprint("a"), WithoutFingerprint("b")));
		await host.DeliverAsync(Deliveries.Group(WithoutFingerprint("a"), WithoutFingerprint("c")));
		int merged = Members(Assert.Single(host.Alerts.Alerts)).Count;
		await host.DeliverAsync(Deliveries.Group(WithoutFingerprint("a", firing: false)));

		ApplyAlertResultV1 copy = await host.DeliverAsync(Deliveries.Group(WithoutFingerprint("a")));

		Assert.Equal((3, 1), (merged, copy.Opened));
	}

	// The data of an alert that was opened by hand under the key of a delivery has none of the members of the intake.
	[Fact]
	public async Task AnAlertWhoseDataIsNotFromADelivery_TakesTheDataOfTheNextOne()
	{
		IntakeHost host = await HostAsync();
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		ApplyAlertRequestV1 firing = await ParseAsync(host, Deliveries.Group(Deliveries.Member("a")));
		await host.Alerts.Store.CreateOrGetAsync(
			new AlertOpenRequest { AssignmentGroupId = IntakeHost.GroupId, DedupKey = firing.Routes[0].DedupKey }, AlertSeverity.Low, host.Token);

		ApplyAlertResultV1 result = await host.Steps.ApplyAlertAsync(firing, host.Token);

		Assert.Equal(1, result.Updated);
		Alert alert = Assert.Single(host.Alerts.Alerts);
		Assert.Equal("a", Assert.Single(Members(alert))!["fingerprint"]!.GetValue<string>());
		Assert.Equal(1, alert.Data["memberCount"]!.GetValue<int>());
	}

	[Fact]
	public async Task AnAlertOfTheSourceThatAnEarlierDeliveryResolved_CountsAsResolvedByTheSource()
	{
		IntakeHost host = await HostAsync();
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		JsonObject firing = Deliveries.Group(Deliveries.Member("a"), Deliveries.Member("b"));
		await host.DeliverAsync(firing);
		await host.DeliverAsync(Deliveries.Group(Deliveries.Member("a", firing: false), Deliveries.Member("b")));
		await host.DeliverAsync(Deliveries.Group(Deliveries.Member("b", firing: false)));

		ApplyAlertResultV1 late = await host.DeliverAsync(firing);

		Assert.Equal((0, 1), (late.Opened, late.Ignored));
	}

	// The list of what the source resolved has its share of the data limit. What falls off it pages once too often.
	[Fact]
	public async Task WhatFallsOffTheListOfResolvedAlerts_IsOpenedAgainRatherThanIgnored()
	{
		IntakeHost host = await HostAsync(steps: options => options.MaxAlertDataBytes = 2048);
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		JsonObject[] names = [.. Enumerable.Range(0, 40).Select(index => Deliveries.Member($"m{index}"))];
		await host.DeliverAsync(Deliveries.Group(names));
		await host.DeliverAsync(Deliveries.Group([.. Enumerable.Range(0, 40).Select(index => Deliveries.Member($"m{index}", firing: false))]));
		int kept = Assert.Single(host.Alerts.Alerts).Data["sourceResolved"]!.AsArray().Count;

		ApplyAlertResultV1 oldest = await host.DeliverAsync(Deliveries.Group(Deliveries.Member("m0")));

		Assert.InRange(kept, 1, 39);
		Assert.Equal(1, oldest.Opened);
	}

	[Fact]
	public void AFiringDeliveryWithoutAFiringMember_IsNoCopyOfAResolvedAlert()
	{
		IntakeAlertRouteV1 route = new("alert:x", IntakeHost.GroupId, Firing: true, AlertSeverity.High, null, Truncated: false, new JsonObject(), []);

		Assert.False(IntakeAlertData.WasResolved(new JsonObject(), route));
	}

	// Trimming can remove the member that still fires, so the latest start then decides alone.
	[Theory]
	[InlineData("""{"latestStartsAt":"2001-03-01T12:00:00Z","truncated":true,"members":[]}""", true)]
	[InlineData("""{"latestStartsAt":"2001-03-01T12:00:00Z","truncated":false,"members":[]}""", false)]
	[InlineData("""{"latestStartsAt":"2001-03-01T12:00:00Z"}""", false)]
	[InlineData("""{"latestStartsAt":"2001-03-01T12:00:00Z","members":[{}]}""", false)]
	[InlineData("""{"latestStartsAt":"2001-03-01T12:00:00Z","members":[{"status":"firing","startsAt":"2001-03-01T12:00:00Z"}]}""", true)]
	[InlineData("""{}""", false)]
	[InlineData("""[]""", false)]
	public void ResolvedData_HoldsANewerFiring_OnlyWhenItMayStillFire(string data, bool expected)
	{
		IntakeMemberV1 resolved = new("a", Deliveries.Start, Deliveries.Start.AddMinutes(30), Firing: false);
		IntakeAlertRouteV1 route = new("alert:x", null, Firing: false, null, null, Truncated: false, new JsonObject(), [resolved]);

		Assert.Equal(expected, IntakeAlertData.HoldsNewerFiring(JsonNode.Parse(data)!, route));
	}

	[Fact]
	public async Task AResolveThatAPersonWasFasterWith_IsIgnored()
	{
		IntakeHost host = await HostAsync();
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		await host.DeliverAsync(Deliveries.Group(Deliveries.Member("a")));
		host.Alerts.BeforeResolve = () => host.Alerts.Store.ResolveAsync(host.Alerts.Alerts[0].Id, Person, host.Token);

		ApplyAlertResultV1 result = await host.DeliverAsync(Deliveries.Group(Deliveries.Member("a", firing: false)));

		Assert.Equal((0, 1), (result.Resolved, result.Ignored));
		Assert.Equal("person", Assert.Single(host.Alerts.Alerts).ResolvedBy!.Name);
	}

	// The step fails and is retried; reporting the delivery as applied would lose what it holds.
	[Fact]
	public async Task AnAlertWhoseDataKeepsChanging_FailsTheStep()
	{
		IntakeHost host = await HostAsync();
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		await host.DeliverAsync(Deliveries.Group(Deliveries.Member("a")));
		int changes = 0;

		Task ChangeAsync()
		{
			Alert alert = host.Alerts.Alerts[0];
			JsonNode data = alert.Data.DeepClone();
			data["changes"] = ++changes;
			host.Alerts.Alerts[0] = alert with { Data = data };
			host.Alerts.BeforeUpdate = ChangeAsync;
			return Task.CompletedTask;
		}

		host.Alerts.BeforeUpdate = ChangeAsync;

		await Assert.ThrowsAsync<IntakeFailedException>(
			() => host.DeliverAsync(Deliveries.Group(Deliveries.Member("a"), Deliveries.Member("b"))));

		Assert.Equal(20, changes);
	}

	[Fact]
	public async Task AnAlertThatIsResolvedEveryTimeItIsUpdated_FailsTheStep()
	{
		IntakeHost host = await HostAsync();
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		ApplyAlertRequestV1 firing = await ParseAsync(host, Deliveries.Group(Deliveries.Member("a")));
		int resolved = 0;

		async Task ResolveAsync()
		{
			await host.Alerts.Store.ResolveAsync(host.Alerts.Alerts[^1].Id, Person, host.Token).ConfigureAwait(false);
			resolved++;
		}

		// Somebody else opens the alert just before each report, and resolves it before its data is updated.
		host.Alerts.CreateFault = request =>
		{
			host.Alerts.Alerts.Add(new Alert
			{
				Id = Guid.CreateVersion7(),
				AssignmentGroupId = request.AssignmentGroupId,
				DedupKey = request.DedupKey,
				Status = AlertStatus.Open,
				RunNumber = 1,
				Severity = AlertSeverity.Low,
				Data = new JsonObject(),
				OpenedAt = DateTime.UnixEpoch,
			});
			host.Alerts.BeforeUpdate = ResolveAsync;
			return null;
		};

		await Assert.ThrowsAsync<IntakeFailedException>(() => host.Steps.ApplyAlertAsync(firing, host.Token));

		Assert.Equal(3, resolved);
	}

	// A stopping host must not count as a delivery that could not be applied or reported.
	[Fact]
	public async Task ACancelledStep_IsCancelled_AndNotReportedAsFailed()
	{
		IntakeHost host = await HostAsync();
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		ApplyAlertRequestV1 firing = await ParseAsync(host, Deliveries.Group(Deliveries.Member("a")));
		using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(host.Token);
		host.Alerts.CreateFault = _ =>
		{
			stop.Cancel();
			return new OperationCanceledException();
		};

		OperationCanceledException applying = await Assert.ThrowsAnyAsync<OperationCanceledException>(
			() => host.Steps.ApplyAlertAsync(firing, stop.Token));
		OperationCanceledException reporting = await Assert.ThrowsAnyAsync<OperationCanceledException>(
			() => host.Steps.ReportIntakeFailureAsync(
				new ReportIntakeFailureRequestV1(Deliveries.HOOK, IntakeFailureReasonV1.Failed, new DateOnly(2030, 1, 15)), stop.Token));

		Assert.Equal((stop.Token, stop.Token), (applying.CancellationToken, reporting.CancellationToken));
	}
}
