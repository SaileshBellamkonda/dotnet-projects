// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

using GoldBull.OpsRotaPlus.Workflow.Escalation;
using GoldBull.OpsRotaPlus.Workflow.Internal;
using GoldBull.Workflow;
using GoldBull.Workflow.Engine;

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace GoldBull.OpsRotaPlus.Workflow;

/// <summary>
/// Tests the alert service of a registered host: every unresolved alert that needs an escalation has a run, and no call
/// starts a second one. A run that is waited for here ends without the clock moving, so it is the event that ended it.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AlertServiceTests
{
	private static readonly AlertActor Actor = new() { UserId = AlertServiceHost.UserId, Name = "Jane Roe" };

	[Fact]
	public async Task Open_NewAlert_StartsRunOneWithTheOptionsInItsInput()
	{
		AlertServiceHost host = await AlertServiceHost.StartAsync(configure: options =>
		{
			options.MaxRepeats = 2;
			options.MaxReassignments = 4;
			options.DeliveryCheckAfter = TimeSpan.FromSeconds(90);
		});
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);

		AlertOpenResult opened = await host.Service.OpenAsync(AlertServiceHost.Report(), host.Token);

		// The store holds the input from the first turn of the run on.
		WorkflowSnapshot? run = null;
		await host.WaitForAsync(async () => (run = await host.StateAsync(opened.Alert, 1).ConfigureAwait(false))?.Input is not null, "the first turn");
		EscalationInputV1 input = (EscalationInputV1)JsonPayloadSerializer.Default.Deserialize(run!.Input, typeof(EscalationInputV1))!;
		Assert.Equal(
			(opened.Alert.Id, 1, AlertServiceHost.GroupId, 2, 4, TimeSpan.FromSeconds(90), EscalationModeV1.Escalate),
			(input.AlertId, input.RunNumber, input.AssignmentGroupId, input.Repeats, input.MaxReassignments, input.DeliveryCheckAfter, input.Mode));
		Assert.DoesNotContain("db-1", run.Input, StringComparison.Ordinal);
		Assert.Equal(AlertEventKind.Opened, Assert.Single(host.Alerts.Events).Kind);
	}

	[Fact]
	public async Task Open_AgainWhileTheRunIsRunning_KeepsOneRun()
	{
		AlertServiceHost host = await AlertServiceHost.StartAsync();
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);

		AlertOpenResult first = await host.Service.OpenAsync(AlertServiceHost.Report(AlertSeverity.Low), host.Token);
		AlertOpenResult again = await host.Service.OpenAsync(AlertServiceHost.Report(AlertSeverity.Critical), host.Token);

		Assert.False(again.Created);
		Assert.Equal(1, host.Alerts.Find(first.Alert.Id)!.RunNumber);
		Assert.Null(await host.StateAsync(first.Alert, 2));
		Assert.Equal(
			[AlertEventKind.Opened, AlertEventKind.Repeated, AlertEventKind.SeverityRaised],
			host.Alerts.Events.Select(entry => entry.Kind));
	}

	// The alert is written and the host dies before the run exists.
	[Fact]
	public async Task Open_CrashBetweenTheWriteAndTheStart_NextReportStartsTheRunUnderTheSameNumber()
	{
		AlertServiceHost host = await AlertServiceHost.StartAsync();
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		IWorkflowClient crashing = ScriptedProxy.Create<IWorkflowClient>(
			new Dictionary<string, Func<object?[], object?>> { ["StartWorkflowAsync"] = _ => throw new TimeoutException("The host died.") },
			out _);
		OpsRotaPlusAlertService dying = new(host.Alerts.Store, host.Sla.Store, crashing, Options.Create(new OpsRotaPlusStepsOptions()), NullLogger<OpsRotaPlusAlertService>.Instance);
		await Assert.ThrowsAsync<TimeoutException>(() => dying.OpenAsync(AlertServiceHost.Report(), host.Token));
		Alert alert = Assert.Single(host.Alerts.Alerts);
		Assert.Null(await host.StateAsync(alert, 1));

		await host.Service.OpenAsync(AlertServiceHost.Report(), host.Token);

		Assert.NotNull(await host.StateAsync(alert, 1));
		Assert.Equal(1, host.Alerts.Find(alert.Id)!.RunNumber);
	}

	[Fact]
	public async Task Open_AgainAfterTheRunOfAnOpenAlertEnded_StartsANewRun()
	{
		AlertServiceHost host = await AlertServiceHost.StartAsync();
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		Alert alert = (await host.Service.OpenAsync(AlertServiceHost.Report(), host.Token)).Alert;
		await EndRunAsync(host, alert, 1);

		await host.Service.OpenAsync(AlertServiceHost.Report(), host.Token);

		Assert.Equal(2, host.Alerts.Find(alert.Id)!.RunNumber);
		Assert.NotNull(await host.StateAsync(alert, 2));
	}

	// Two reports at once raise the number once.
	[Fact]
	public async Task Open_UnacknowledgedAlertReportedAgain_StartsOneNewRun()
	{
		AlertServiceHost host = await AlertServiceHost.StartAsync();
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		Alert alert = (await host.Service.OpenAsync(AlertServiceHost.Report(), host.Token)).Alert;
		host.Alerts.Set(alert.Id, AlertStatus.Unacknowledged);

		await Task.WhenAll(
			host.Service.OpenAsync(AlertServiceHost.Report(), host.Token),
			host.Service.OpenAsync(AlertServiceHost.Report(), host.Token));

		Alert after = host.Alerts.Find(alert.Id)!;
		Assert.Equal((AlertStatus.Open, 2), (after.Status, after.RunNumber));
		Assert.NotNull(await host.StateAsync(alert, 2));
		Assert.Null(await host.StateAsync(alert, 3));
	}

	[Theory]
	[InlineData(false, nameof(EscalationOutcomeV1.Acknowledged))]
	[InlineData(true, nameof(EscalationOutcomeV1.Resolved))]
	public async Task AcknowledgeOrResolve_EndsTheRunAndRecordsTheActorById(bool resolve, string outcome)
	{
		AlertServiceHost host = await AlertServiceHost.StartAsync();
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		Alert alert = (await host.Service.OpenAsync(AlertServiceHost.Report(), host.Token)).Alert;

		AlertStatus? before = resolve
			? await host.Service.ResolveAsync(alert.Id, Actor, host.Token)
			: await host.Service.AcknowledgeAsync(alert.Id, Actor, host.Token);
		EscalationResultV1 result = await host.ResultAsync(alert, 1);

		Assert.Equal((AlertStatus.Open, outcome), (before, result.Outcome.ToString()));
		AlertEvent recorded = Assert.Single(host.Alerts.Events, entry => entry.Kind == (resolve ? AlertEventKind.Resolved : AlertEventKind.Acknowledged));
		Assert.Equal((AlertServiceHost.UserId, 1), (recorded.ActorUserId!.Value, recorded.RunNumber));
		Assert.DoesNotContain(host.Alerts.Events, entry => entry.Detail?.Contains("Jane", StringComparison.Ordinal) == true);
		Assert.Empty(host.Providers.Sent);
	}

	// The second call changes nothing, so it records and starts nothing.
	[Fact]
	public async Task Acknowledge_Twice_OrOfAnUnknownAlert_DoesNothingMore()
	{
		AlertServiceHost host = await AlertServiceHost.StartAsync();
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		Alert alert = (await host.Service.OpenAsync(AlertServiceHost.Report(), host.Token)).Alert;
		await host.Service.AcknowledgeAsync(alert.Id, Actor, host.Token);
		int events = host.Alerts.Events.Count;

		Assert.Equal(AlertStatus.Acknowledged, await host.Service.AcknowledgeAsync(alert.Id, Actor, host.Token));
		Assert.Null(await host.Service.AcknowledgeAsync(Guid.NewGuid(), Actor, host.Token));
		Assert.Null(await host.Service.ResolveAsync(Guid.NewGuid(), Actor, host.Token));
		Assert.Equal(events, host.Alerts.Events.Count);
		Assert.Equal(1, host.Alerts.Find(alert.Id)!.RunNumber);
	}

	// The old run has no level left and is still sending the fallback page when the acknowledgement or the report lands.
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task AcknowledgeOrReport_WhileTheFallbackPageIsBeingSent_LeavesTheAlertRight(bool acknowledge)
	{
		AlertServiceHost host = await AlertServiceHost.StartAsync(withPolicy: false);
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
		host.Providers.EmailGate = gate.Task;
		Alert alert = (await host.Service.OpenAsync(AlertServiceHost.Report(), host.Token)).Alert;
		await host.WaitForAsync(() => Task.FromResult(host.Providers.EmailsStarted > 0), "the fallback page");
		Assert.Equal(AlertStatus.Unacknowledged, host.Alerts.Find(alert.Id)!.Status);

		if (acknowledge)
		{
			Assert.Equal(AlertStatus.Unacknowledged, await host.Service.AcknowledgeAsync(alert.Id, Actor, host.Token));
		}
		else
		{
			await host.Service.OpenAsync(AlertServiceHost.Report(), host.Token);
		}

		gate.SetResult();
		EscalationResultV1 replaced = await host.ResultAsync(alert, 1);

		Assert.Equal(EscalationOutcomeV1.NoPolicy, replaced.Outcome);

		if (acknowledge)
		{
			// Nothing is left to do for an acknowledged alert, so no run is started for it.
			Assert.Equal(AlertStatus.Acknowledged, host.Alerts.Find(alert.Id)!.Status);
			Assert.Null(await host.StateAsync(alert, 2));
			return;
		}

		Assert.Equal(EscalationOutcomeV1.NoPolicy, (await host.ResultAsync(alert, 2)).Outcome);
		Assert.Equal(AlertStatus.Unacknowledged, host.Alerts.Find(alert.Id)!.Status);
	}

	[Theory]
	[InlineData("running")]
	[InlineData("acknowledged")]
	[InlineData("unacknowledged")]
	[InlineData("no policy")]
	[InlineData("failed run")]
	public async Task Reassign_StartsANewRunOnTheTargetGroup_AndARepeatKeepsIt(string earlier)
	{
		AlertServiceHost host = await AlertServiceHost.StartAsync(withPolicy: earlier != "no policy");
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		Alert alert = (await host.Service.OpenAsync(AlertServiceHost.Report(), host.Token)).Alert;

		switch (earlier)
		{
			case "acknowledged":
				await host.Service.AcknowledgeAsync(alert.Id, Actor, host.Token);
				await host.ResultAsync(alert, 1);
				break;
			case "unacknowledged":
				host.Alerts.Set(alert.Id, AlertStatus.Unacknowledged);
				break;
			case "no policy":
				await host.ResultAsync(alert, 1);
				break;
			case "failed run":
				await EndRunAsync(host, alert, 1);
				break;
		}

		bool moved = await host.Service.ReassignAsync(alert.Id, AlertServiceHost.OtherGroupId, Actor, host.Token);
		await host.Service.OpenAsync(AlertServiceHost.Report(), host.Token);

		Assert.True(moved);
		Alert after = host.Alerts.Find(alert.Id)!;
		Assert.Equal((AlertStatus.Open, 2, AlertServiceHost.OtherGroupId), (after.Status, after.RunNumber, after.AssignmentGroupId));
		Assert.NotNull(await host.StateAsync(alert, 2));
		AlertEvent recorded = Assert.Single(host.Alerts.Events, entry => entry.Kind == AlertEventKind.Reassigned);
		Assert.Equal((AlertServiceHost.UserId, $"Group {AlertServiceHost.OtherGroupId}"), (recorded.ActorUserId!.Value, recorded.Detail));

		if (earlier is "running" or "unacknowledged")
		{
			await host.WaitForAsync(async () => (await host.StateAsync(alert, 1).ConfigureAwait(false))!.Status == WorkflowStatus.Terminated, "the old run to end");
		}
	}

	[Fact]
	public async Task Reassign_UnknownOrResolvedAlert_AnswersFalse()
	{
		AlertServiceHost host = await AlertServiceHost.StartAsync();
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		Alert alert = (await host.Service.OpenAsync(AlertServiceHost.Report(), host.Token)).Alert;
		await host.Service.ResolveAsync(alert.Id, Actor, host.Token);

		Assert.False(await host.Service.ReassignAsync(alert.Id, AlertServiceHost.OtherGroupId, Actor, host.Token));
		Assert.False(await host.Service.ReassignAsync(Guid.NewGuid(), AlertServiceHost.OtherGroupId, Actor, host.Token));
	}

	[Fact]
	public async Task Open_DataLargerThanTheOptionAllows_StoresNothing()
	{
		AlertServiceHost host = await AlertServiceHost.StartAsync(configure: options => options.MaxAlertDataBytes = 32);
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		AlertOpenRequest large = AlertServiceHost.Report() with { Data = new JsonObject { ["log"] = new string('x', 40) } };

		await Assert.ThrowsAsync<ArgumentException>(() => host.Service.OpenAsync(large, host.Token));

		Assert.Empty(host.Alerts.Alerts);
	}

	[Theory]
	[InlineData(null, AlertSeverity.High)]
	[InlineData(AlertSeverity.Low, AlertSeverity.Low)]
	public async Task Open_WithoutASeverity_UsesTheDefaultOfTheOptions(AlertSeverity? configured, AlertSeverity expected)
	{
		AlertServiceHost host = await AlertServiceHost.StartAsync(configure: options => options.DefaultSeverity = configured ?? options.DefaultSeverity);
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);

		AlertOpenResult first = await host.Service.OpenAsync(AlertServiceHost.Report(), host.Token);
		AlertOpenResult again = await host.Service.OpenAsync(AlertServiceHost.Report(), host.Token);

		Assert.Equal(expected, first.Alert.Severity);
		Assert.Equal((expected, false), (again.Alert.Severity, again.SeverityRaised));
	}

	[Fact]
	public async Task LinkTicketAndRefreshDeadline_AnswerWhetherTheAlertIsUnresolved()
	{
		AlertServiceHost host = await AlertServiceHost.StartAsync();
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		Alert alert = (await host.Service.OpenAsync(AlertServiceHost.Report(), host.Token)).Alert;

		Assert.True(await host.Service.LinkTicketAsync(alert.Id, "INC-1", Actor, host.Token));
		Assert.True(await host.Service.RefreshDeadlineAsync(alert.Id, host.Token));
		Assert.Equal("INC-1", host.Alerts.Find(alert.Id)!.TicketReference);
		Assert.Single(host.Alerts.Events, entry => entry.Kind == AlertEventKind.TicketLinked);

		await host.Service.ResolveAsync(alert.Id, Actor, host.Token);
		Assert.False(await host.Service.LinkTicketAsync(alert.Id, "INC-2", Actor, host.Token));
		Assert.False(await host.Service.RefreshDeadlineAsync(alert.Id, host.Token));
	}

	// A terminated run stands for one that no longer runs, however it ended.
	private static async Task EndRunAsync(AlertServiceHost host, Alert alert, int runNumber)
	{
		await host.Client.TerminateAsync(AlertServiceHost.Instance(alert, runNumber), "test", host.Token).ConfigureAwait(false);
		await host.WaitForAsync(async () => (await host.StateAsync(alert, runNumber).ConfigureAwait(false))!.Status == WorkflowStatus.Terminated, "the run to end")
			.ConfigureAwait(false);
	}
}
