// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;

using GoldBull.OpsRotaPlus.Alerts;
using GoldBull.Workflow;

namespace GoldBull.OpsRotaPlus.Workflow.Intake;

/// <summary>
/// Tests the intake workflow from the input a webhook hands it. The sender has its answer before the run starts, so a
/// run that does not apply a delivery has to tell the fallback group, and to end failed so that a redelivery runs again.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
public sealed class IntakeWorkflowTests
{
	private const string BODY_SECRET = "BODY-S3CRET";
	private const string ERROR_SECRET = "ERROR-S3CRET";

	[Fact]
	public async Task ADelivery_OpensAnAlertAndItsEscalation()
	{
		IntakeHost host = await IntakeHost.StartAsync();
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);

		WorkflowSnapshot run = await host.RunAsync(Deliveries.Group(Deliveries.Member("a")));

		Assert.Equal(WorkflowStatus.Completed, run.Status);
		Alert alert = Assert.Single(host.Alerts.Alerts);
		Assert.Contains(host.Alerts.Events, entry => entry.AlertId == alert.Id && entry.Kind == AlertEventKind.Opened);
	}

	[Fact]
	public async Task AFlappingProblem_OpensResolvesAndOpensAgain()
	{
		IntakeHost host = await IntakeHost.StartAsync();
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);

		await host.RunAsync(Deliveries.Group(Deliveries.Member("a")), instanceId: "one");
		await host.RunAsync(Deliveries.Group(Deliveries.Member("a", firing: false)), instanceId: "two");
		await host.RunAsync(Deliveries.Group(Deliveries.Member("a", startsAt: Deliveries.Start.AddHours(1))), instanceId: "three");

		Assert.Equal([AlertStatus.Resolved, AlertStatus.Open], host.Alerts.Alerts.Select(alert => alert.Status));
	}

	[Theory]
	[InlineData("unreadable")]
	[InlineData("unconfigured")]
	[InlineData("unroutable")]
	[InlineData("failed")]
	public async Task ADeliveryThatIsNotApplied_PagesTheFallbackGroupAndFails(string reason)
	{
		// A source without a default group whose only rule matches nothing here.
		IntakeHost host = await IntakeHost.StartAsync(intake: options =>
		{
			AlertSourceOptions source = IntakeHost.Source(group: null);
			source.Rules.Add(new AlertRoutingRule { Condition = """{"==":[{"var":"labels.team"},"none"]}""", AssignmentGroupId = IntakeHost.GroupId });
			options.Sources["nowhere"] = source;
		});
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		JsonObject member = Deliveries.Member("a", description: BODY_SECRET);
		JsonObject body = Deliveries.Group(member);
		string hook = Deliveries.HOOK;

		switch (reason)
		{
			case "unreadable":
				body["version"] = BODY_SECRET;
				break;
			case "unconfigured":
				hook = "nagios";
				break;
			case "unroutable":
				hook = "nowhere";
				break;
			default:
				host.Alerts.CreateFault = request => request.AssignmentGroupId == IntakeHost.GroupId
					? new InvalidOperationException(ERROR_SECRET)
					: null;
				break;
		}

		string day = host.AdvanceToNoon();
		WorkflowSnapshot run = await host.RunAsync(body, hook);

		Assert.Equal(WorkflowStatus.Failed, run.Status);
		Alert alert = Assert.Single(host.Alerts.Alerts);
		Assert.Equal(IntakeHost.FailureGroupId, alert.AssignmentGroupId);
		Assert.Equal($"intake:{hook}:{reason}:{day}", alert.DedupKey);
		Assert.Equal(AlertSeverity.High, alert.Severity);
		Assert.Equal($$"""{"hook":"{{hook}}","reason":"{{reason}}"}""", alert.Data.ToJsonString());
		Assert.All(host.Alerts.Events, entry => Assert.Null(entry.Detail));

		IReadOnlyList<string> history = await host.HistoryAsync(run);
		Assert.DoesNotContain(history, payload => payload.Contains(ERROR_SECRET, StringComparison.Ordinal));

		// The input of the run holds the body; nothing about the report may.
		Assert.DoesNotContain(
			history.Where(payload => payload.Contains("ReportIntakeFailure", StringComparison.Ordinal)),
			payload => payload.Contains(BODY_SECRET, StringComparison.Ordinal));
		Assert.DoesNotContain(host.Logs.Lines, line => line.Contains(ERROR_SECRET, StringComparison.Ordinal));
		Assert.DoesNotContain(host.Logs.Lines, line => line.Contains(BODY_SECRET, StringComparison.Ordinal));
	}

	// The database refuses an alert of a group that does not exist on every attempt, so the page must not wait for retries.
	[Theory]
	[InlineData("default group")]
	[InlineData("rule")]
	public async Task AnAssignmentGroupThatDoesNotExist_IsPagedAsUnroutable(string setting)
	{
		Guid unknown = Guid.Parse("00000000-0000-0000-0000-00000000dead");
		IntakeHost host = await IntakeHost.StartAsync(intake: options =>
		{
			AlertSourceOptions source = IntakeHost.Source(setting == "rule" ? null : unknown);
			if (setting == "rule")
			{
				source.Rules.Add(new AlertRoutingRule { Condition = """{"!=":[{"var":"labels.team"},"none"]}""", AssignmentGroupId = unknown });
			}

			options.Sources["nowhere"] = source;
		});
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);

		string day = host.AdvanceToNoon();
		WorkflowSnapshot run = await host.RunAsync(Deliveries.Group(Deliveries.Member("a")), "nowhere");

		Assert.Equal(WorkflowStatus.Failed, run.Status);
		Alert alert = Assert.Single(host.Alerts.Alerts);
		Assert.Equal(IntakeHost.FailureGroupId, alert.AssignmentGroupId);
		Assert.Equal($"intake:nowhere:unroutable:{day}", alert.DedupKey);
	}

	// A failure alert that is acknowledged and never resolved must not take in the failures of every later day.
	[Fact]
	public async Task AFailureOnALaterDay_IsPagedAgain_WhileTheEarlierAlertIsAcknowledged()
	{
		IntakeHost host = await IntakeHost.StartAsync();
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		host.AdvanceToNoon();
		await host.RunAsync(new JsonObject(), instanceId: "one");
		await host.RunAsync(new JsonObject(), instanceId: "two");
		host.Alerts.Set(Assert.Single(host.Alerts.Alerts).Id, AlertStatus.Acknowledged);

		host.AdvanceToNoon();
		await host.RunAsync(new JsonObject(), instanceId: "three");

		Assert.Equal([AlertStatus.Acknowledged, AlertStatus.Open], host.Alerts.Alerts.Select(alert => alert.Status));
	}

	// The day is part of the run, not of the attempt: a report that is retried past midnight stays one alert.
	[Fact]
	public async Task AReportThatIsRetriedPastMidnight_KeepsTheDayOfTheFailure()
	{
		IntakeHost host = await IntakeHost.StartAsync();
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		string day = host.AdvanceToNoon();
		bool failed = false;
		host.Alerts.CreateFault = _ =>
		{
			if (failed)
			{
				return null;
			}

			failed = true;
			host.Advance(TimeSpan.FromDays(1));
			return new TimeoutException();
		};

		await host.RunAsync(new JsonObject());

		Assert.Equal($"intake:{Deliveries.HOOK}:unreadable:{day}", Assert.Single(host.Alerts.Alerts).DedupKey);
	}

	[Fact]
	public async Task WithoutAFallbackGroup_TheRunFailsAndTheFailureIsLogged()
	{
		IntakeHost host = await IntakeHost.StartAsync(fallback: false);
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);

		WorkflowSnapshot run = await host.RunAsync(new JsonObject());

		Assert.Equal(WorkflowStatus.Failed, run.Status);
		Assert.Empty(host.Alerts.Alerts);
		Assert.Contains(host.Logs.Lines, line => line.Contains("Unreadable", StringComparison.Ordinal) && line.Contains(Deliveries.HOOK, StringComparison.Ordinal));
	}

	[Fact]
	public async Task AStoreThatComesBack_IsRetriedAndReportsNothing()
	{
		IntakeHost host = await IntakeHost.StartAsync();
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		int faults = 3;
		host.Alerts.CreateFault = _ => faults-- > 0 ? new TimeoutException() : null;

		WorkflowSnapshot run = await host.RunAsync(Deliveries.Group(Deliveries.Member("a")));

		Assert.Equal(WorkflowStatus.Completed, run.Status);
		Assert.Equal(IntakeHost.GroupId, Assert.Single(host.Alerts.Alerts).AssignmentGroupId);
	}

	// What the failed run already did stays as it was: a redelivery updates it and opens only the rest.
	[Fact]
	public async Task ARedeliveryAfterAFailedRun_DoesNotRepeatWhatWasDone()
	{
		IntakeHost host = await IntakeHost.StartAsync(intake: options =>
		{
			AlertSourceOptions source = IntakeHost.Source(IntakeHost.GroupId);
			source.GroupBy = AlertGrouping.Alert;
			options.Sources[Deliveries.HOOK] = source;
		});
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		JsonObject body = Deliveries.Group(Deliveries.Member("a"), Deliveries.Member("b"));
		bool broken = true;
		int creates = 0;
		host.Alerts.CreateFault = request => request.AssignmentGroupId == IntakeHost.GroupId
			&& request.Data.ToJsonString().Contains("\"b\"", StringComparison.Ordinal) && broken
				? new TimeoutException()
				: null;

		WorkflowSnapshot failed = await host.RunAsync(body, instanceId: "one");
		broken = false;
		creates = host.Alerts.Alerts.Count;
		WorkflowSnapshot applied = await host.RunAsync(body, instanceId: "two");

		Assert.Equal((WorkflowStatus.Failed, WorkflowStatus.Completed), (failed.Status, applied.Status));

		// The first run opened one alert and the failure alert, the second only the missing one.
		Assert.Equal((2, 3), (creates, host.Alerts.Alerts.Count));
	}
}
