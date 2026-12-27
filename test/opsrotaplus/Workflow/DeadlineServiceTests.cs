// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.OpsRotaPlus.Workflow.Escalation;
using GoldBull.Workflow;
using GoldBull.Workflow.Engine;

namespace GoldBull.OpsRotaPlus.Workflow;

/// <summary>
/// Tests that a linked ticket, a refresh, a raised severity and an acknowledgement lead to a watched alert: a running
/// run looks again at once, and an acknowledged alert without one gets a watch run under a new number.
/// </summary>
/// <remarks>Where a test does not move the clock, it is the event that made the run look again.</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeadlineServiceTests
{
	private static readonly AlertActor Actor = new() { UserId = AlertServiceHost.UserId, Name = "Jane Roe" };

	// No source is registered: the table gives the deadline, and the run that escalated goes on watching.
	[Fact]
	public async Task Acknowledge_WithATarget_TheSameRunWatchesAndReminds()
	{
		AlertServiceHost host = await AlertServiceHost.StartAsync(resolveMinutes: 100);
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		Alert alert = (await host.Service.OpenAsync(AlertServiceHost.Report(), host.Token)).Alert;

		await host.Service.AcknowledgeAsync(alert.Id, Actor, host.Token);

		await DeadlineIsAsync(host, alert, AlertDeadlineOrigin.SlaTarget, 100);
		await ElapseToAReminderAsync(host);
		Assert.Equal(1, host.Alerts.Find(alert.Id)!.RunNumber);
		Assert.Null(await host.StateAsync(alert, 2));
	}

	[Fact]
	public async Task Acknowledge_UnacknowledgedAlert_StartsAWatchRun()
	{
		AlertServiceHost host = await AlertServiceHost.StartAsync(withPolicy: false, resolveMinutes: 100);
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		Alert alert = (await host.Service.OpenAsync(AlertServiceHost.Report(), host.Token)).Alert;
		await host.ResultAsync(alert, 1);

		await host.Service.AcknowledgeAsync(alert.Id, Actor, host.Token);

		await DeadlineIsAsync(host, alert, AlertDeadlineOrigin.SlaTarget, 100);
		Assert.Equal(2, host.Alerts.Find(alert.Id)!.RunNumber);
		await ElapseToAReminderAsync(host);
		Assert.Equal(WorkflowStatus.Running, (await host.StateAsync(alert, 2))!.Status);
	}

	// The first call was cut short after it stored the acknowledgement, or the run was lost: a second one repairs it.
	[Fact]
	public async Task Acknowledge_AgainWithoutARunningRun_StartsAWatchRun()
	{
		AlertServiceHost host = await AlertServiceHost.StartAsync(resolveMinutes: 100);
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		Alert alert = (await host.Service.OpenAsync(AlertServiceHost.Report(), host.Token)).Alert;
		await host.Service.AcknowledgeAsync(alert.Id, Actor, host.Token);
		await DeadlineIsAsync(host, alert, AlertDeadlineOrigin.SlaTarget, 100);
		await TerminateAsync(host, alert, 1);

		await host.Service.AcknowledgeAsync(alert.Id, Actor, host.Token);

		Assert.Equal(2, host.Alerts.Find(alert.Id)!.RunNumber);
		Assert.NotNull(await host.StateAsync(alert, 2));
		Assert.Single(host.Alerts.Events, entry => entry.Kind == AlertEventKind.Acknowledged);
	}

	// A target added later applies to an alert the host refreshes.
	[Fact]
	public async Task Refresh_AcknowledgedAlertWithoutARun_StartsAWatchRunAndRecordsIt()
	{
		AlertServiceHost host = await AlertServiceHost.StartAsync();
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		Alert alert = (await host.Service.OpenAsync(AlertServiceHost.Report(), host.Token)).Alert;
		await host.Service.AcknowledgeAsync(alert.Id, Actor, host.Token);
		await host.ResultAsync(alert, 1);
		host.Sla.Minutes = 100;

		Assert.True(await host.Service.RefreshDeadlineAsync(alert.Id, host.Token));

		await DeadlineIsAsync(host, alert, AlertDeadlineOrigin.SlaTarget, 100);
		Assert.Equal(2, host.Alerts.Find(alert.Id)!.RunNumber);
		Assert.Contains(host.Alerts.Events, entry => entry is { Kind: AlertEventKind.DeadlineChanged, Detail: "Refresh requested" });
	}

	[Fact]
	public async Task Refresh_RunningWatch_LooksAtTheSourceAtOnce()
	{
		Source source = new() { Minutes = 100 };
		AlertServiceHost host = await AlertServiceHost.StartAsync(source: source);
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		Alert alert = (await host.Service.OpenAsync(AlertServiceHost.Report() with { TicketReference = "INC-1" }, host.Token)).Alert;
		source.Opened = alert.OpenedAt;
		await host.Service.AcknowledgeAsync(alert.Id, Actor, host.Token);
		await DeadlineIsAsync(host, alert, AlertDeadlineOrigin.Ticket, 100);

		source.Minutes = 500;
		await host.Service.RefreshDeadlineAsync(alert.Id, host.Token);

		await DeadlineIsAsync(host, alert, AlertDeadlineOrigin.Ticket, 500);
		Assert.Equal(1, host.Alerts.Find(alert.Id)!.RunNumber);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task LinkTicket_AcknowledgedAlert_IsWatchedWithTheTicketTime(bool running)
	{
		Source source = new() { Minutes = 500 };
		AlertServiceHost host = await AlertServiceHost.StartAsync(resolveMinutes: running ? 100 : null, source: source);
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		Alert alert = (await host.Service.OpenAsync(AlertServiceHost.Report(), host.Token)).Alert;
		source.Opened = alert.OpenedAt;
		await host.Service.AcknowledgeAsync(alert.Id, Actor, host.Token);

		if (running)
		{
			await DeadlineIsAsync(host, alert, AlertDeadlineOrigin.SlaTarget, 100);
		}
		else
		{
			await host.ResultAsync(alert, 1);
		}

		Assert.True(await host.Service.LinkTicketAsync(alert.Id, "INC-1", Actor, host.Token));

		await DeadlineIsAsync(host, alert, AlertDeadlineOrigin.Ticket, 500);
		Assert.Equal(running ? 1 : 2, host.Alerts.Find(alert.Id)!.RunNumber);
	}

	[Fact]
	public async Task Report_ThatRaisesTheSeverity_IsEvaluatedAtOnce()
	{
		AlertServiceHost host = await AlertServiceHost.StartAsync(resolveMinutes: 500);
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		host.Sla.CriticalMinutes = 200;
		Alert alert = (await host.Service.OpenAsync(AlertServiceHost.Report(), host.Token)).Alert;
		await host.Service.AcknowledgeAsync(alert.Id, Actor, host.Token);
		await DeadlineIsAsync(host, alert, AlertDeadlineOrigin.SlaTarget, 500);

		await host.Service.OpenAsync(AlertServiceHost.Report(AlertSeverity.Critical), host.Token);

		await DeadlineIsAsync(host, alert, AlertDeadlineOrigin.SlaTarget, 200);
		Assert.Equal(1, host.Alerts.Find(alert.Id)!.RunNumber);
	}

	// Repeated reports of an acknowledged alert start a run only when there is a deadline to watch.
	[Theory]
	[InlineData(100, 2)]
	[InlineData(null, 1)]
	public async Task Report_AcknowledgedAlertWithoutARun_StartsAWatchRunOnlyWhenNeeded(int? minutes, int expectedRun)
	{
		AlertServiceHost host = await AlertServiceHost.StartAsync();
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		Alert alert = (await host.Service.OpenAsync(AlertServiceHost.Report(), host.Token)).Alert;
		await host.Service.AcknowledgeAsync(alert.Id, Actor, host.Token);
		await host.ResultAsync(alert, 1);
		host.Sla.Minutes = minutes;

		await host.Service.OpenAsync(AlertServiceHost.Report(), host.Token);

		Assert.Equal(expectedRun, host.Alerts.Find(alert.Id)!.RunNumber);
		Assert.Equal(expectedRun == 2, await host.StateAsync(alert, 2) is not null);
	}

	[Fact]
	public async Task Refresh_OpenAlert_StartsNoRun()
	{
		AlertServiceHost host = await AlertServiceHost.StartAsync(resolveMinutes: 100);
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		Alert alert = (await host.Service.OpenAsync(AlertServiceHost.Report(), host.Token)).Alert;

		Assert.True(await host.Service.RefreshDeadlineAsync(alert.Id, host.Token));

		Assert.Equal(1, host.Alerts.Find(alert.Id)!.RunNumber);
		Assert.Null(await host.StateAsync(alert, 2));
	}

	private static Task DeadlineIsAsync(AlertServiceHost host, Alert alert, AlertDeadlineOrigin origin, int minutes)
		=> host.WaitForAsync(
			() => Task.FromResult(host.Alerts.Find(alert.Id)!.Deadline is var deadline
				&& deadline.Origin == origin
				&& deadline.ResolveBy == alert.OpenedAt.AddMinutes(minutes)),
			$"a {origin} deadline of {minutes} minutes");

	// Moves the clock on a recheck interval at a time until the acknowledger is reminded.
	private static async Task ElapseToAReminderAsync(AlertServiceHost host)
		=> await host.WaitForAsync(
			() =>
			{
				host.Clock.Advance(TimeSpan.FromMinutes(5));
				return Task.FromResult(host.Providers.Sent.Any(sent => sent.Text.Contains("deadline reminder", StringComparison.Ordinal)));
			},
			"the reminder").ConfigureAwait(false);

	private static async Task TerminateAsync(AlertServiceHost host, Alert alert, int runNumber)
	{
		await host.Client.TerminateAsync(AlertServiceHost.Instance(alert, runNumber), "test", host.Token).ConfigureAwait(false);
		await host.WaitForAsync(async () => (await host.StateAsync(alert, runNumber).ConfigureAwait(false))!.Status == WorkflowStatus.Terminated, "the run to end")
			.ConfigureAwait(false);
	}

	private sealed class Source : IOpsRotaPlusAlertDeadlineSource
	{
		/// <summary>Gets or sets the minutes after <see cref="Opened"/> that the ticket has to be resolved in.</summary>
		public int Minutes { get; set; }

		public DateTime Opened { get; set; }

		public Task<AlertTicketDeadline?> GetAsync(string ticketReference, CancellationToken cancellationToken = default)
			=> Task.FromResult<AlertTicketDeadline?>(new AlertTicketDeadline { ResolveBy = Opened.AddMinutes(Minutes) });
	}
}
