// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow;

namespace GoldBull.OpsRotaPlus.Workflow.Deadlines;

/// <summary>
/// Tests a watched alert through a registered host while its worker stops or its ticket source is silent: nothing is
/// delayed beyond that, and no reminder or restart is lost or made twice.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeadlineEndToEndTests
{
	private static readonly AlertActor Actor = new() { UserId = AlertServiceHost.UserId, Name = "Jane Roe" };

	private static readonly TimeSpan Recheck = TimeSpan.FromMinutes(5);

	[Fact]
	public async Task DeadlineThatPassesWhileNoWorkerRuns_RestartsOnce()
	{
		AlertServiceHost host = await AlertServiceHost.StartAsync(resolveMinutes: 100);
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		Alert alert = await AcknowledgeAsync(host, AlertServiceHost.Report());
		await host.WaitForAsync(() => Task.FromResult(host.Alerts.Find(alert.Id)!.Deadline.ResolveBy is not null), "the first evaluation");

		await host.StopWorkerAsync();
		host.Clock.Advance(TimeSpan.FromHours(10));
		await host.StartWorkerAsync();

		await ElapseUntilAsync(host, () => host.Providers.Sent.Any(sent => sent.Text.Contains("needs acknowledgement", StringComparison.Ordinal)), "a page");
		Assert.Single(host.Alerts.Events, entry => entry.Kind == AlertEventKind.DeadlinePassed);
		Assert.DoesNotContain(host.Alerts.Events, entry => entry.Kind == AlertEventKind.DeadlineReminder);
		Assert.Equal(alert.OpenedAt.AddMinutes(100), host.Alerts.Find(alert.Id)!.DeadlineBreachedFor);
	}

	// The reminder left, the worker stops before the mark is stored: it is stored afterwards and nothing is sent again.
	[Fact]
	public async Task WorkerThatStopsBetweenReminderAndMark_MarksLaterAndRemindsOnce()
	{
		AlertServiceHost host = await AlertServiceHost.StartAsync(resolveMinutes: 100);
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
		host.Alerts.MarkGate = gate;
		Alert alert = await AcknowledgeAsync(host, AlertServiceHost.Report());
		await ElapseUntilAsync(host, () => host.Alerts.MarksAsked > 0, "the mark");

		await host.StopWorkerAsync(() => gate.SetException(new TimeoutException("The worker stopped.")));
		await host.StartWorkerAsync();

		await ElapseUntilAsync(host, () => host.Alerts.Find(alert.Id)!.DeadlineWarnedFor is not null, "the stored mark");
		Assert.Single(host.Providers.Sent, sent => sent.Text.Contains("deadline reminder", StringComparison.Ordinal));
	}

	[Fact]
	public async Task SourceThatFailsPastTheStaleTimeThenAnswersAgain_IsReportedOnceAndItsNewTimeIsUsed()
	{
		Source source = new() { Minutes = 500 };
		AlertServiceHost host = await AlertServiceHost.StartAsync(source: source);
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		Alert alert = await AcknowledgeAsync(host, AlertServiceHost.Report() with { TicketReference = "INC-1" }, source);
		await host.WaitForAsync(() => Task.FromResult(host.Alerts.Find(alert.Id)!.Deadline.ResolveBy is not null), "the first evaluation");

		source.Fails = true;
		await ElapseUntilAsync(host, () => source.Asked > 20, "a source that is silent for more than an hour");

		Assert.Equal(alert.OpenedAt.AddMinutes(500), host.Alerts.Find(alert.Id)!.Deadline.ResolveBy);
		Assert.Single(host.Providers.Sent, sent => sent.Text.Contains("deadline cannot be read", StringComparison.Ordinal));

		source.Minutes = 900;
		source.Fails = false;
		await ElapseUntilAsync(host, () => host.Alerts.Find(alert.Id)!.Deadline.ResolveBy == alert.OpenedAt.AddMinutes(900), "the new time");

		Assert.DoesNotContain(host.Alerts.Events, entry => entry.Kind == AlertEventKind.DeadlinePassed);
	}

	// The watch is at its last wake: what a refresh says while no worker runs still counts for the next execution.
	[Fact]
	public async Task RefreshRaisedBeforeTheRunContinuesAsNew_IsNotLost()
	{
		Source source = new() { Minutes = 100_000 };
		AlertServiceHost host = await AlertServiceHost.StartAsync(source: source);
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		Alert alert = await AcknowledgeAsync(host, AlertServiceHost.Report() with { TicketReference = "INC-1" }, source);

		for (int wake = 1; wake <= 50; wake++)
		{
			await host.WaitForAsync(() => Task.FromResult(source.Asked >= wake), $"evaluation {wake}");

			if (wake < 50)
			{
				host.Clock.Advance(Recheck);
			}
		}

		// The turn that armed the last wait has to be over before the worker stops.
		await Task.Delay(TimeSpan.FromMilliseconds(500), host.Token);
		string before = (await host.StateAsync(alert, 1))!.Instance.ExecutionId!;
		await host.StopWorkerAsync();
		host.Clock.Advance(Recheck);
		source.Minutes = 90_000;
		await host.Service.RefreshDeadlineAsync(alert.Id, host.Token);
		await host.StartWorkerAsync();

		await host.WaitForAsync(
			() => Task.FromResult(host.Alerts.Find(alert.Id)!.Deadline.ResolveBy == alert.OpenedAt.AddMinutes(90_000)),
			"the refreshed time");
		await host.WaitForAsync(async () => (await host.StateAsync(alert, 1).ConfigureAwait(false))!.Instance.ExecutionId != before, "the next execution");
		Assert.Equal(1, host.Alerts.Find(alert.Id)!.RunNumber);
	}

	private static async Task<Alert> AcknowledgeAsync(AlertServiceHost host, AlertOpenRequest report, Source? source = null)
	{
		Alert alert = (await host.Service.OpenAsync(report, host.Token).ConfigureAwait(false)).Alert;

		if (source is not null)
		{
			source.Opened = alert.OpenedAt;
		}

		await host.Service.AcknowledgeAsync(alert.Id, Actor, host.Token).ConfigureAwait(false);
		return alert;
	}

	private static Task ElapseUntilAsync(AlertServiceHost host, Func<bool> condition, string what)
		=> host.WaitForAsync(
			async () =>
			{
				if (condition())
				{
					return true;
				}

				host.Clock.Advance(Recheck);
				await Task.Delay(TimeSpan.FromMilliseconds(80), host.Token).ConfigureAwait(false);
				return false;
			},
			what);

	private sealed class Source : IOpsRotaPlusAlertDeadlineSource
	{
		private int _asked;

		public int Minutes { get; set; }

		public DateTime Opened { get; set; }

		public bool Fails { get; set; }

		public int Asked => _asked;

		public Task<AlertTicketDeadline?> GetAsync(string ticketReference, CancellationToken cancellationToken = default)
		{
			Interlocked.Increment(ref _asked);
			return Fails
				? throw new TimeoutException("The ticket system is down.")
				: Task.FromResult<AlertTicketDeadline?>(new AlertTicketDeadline { ResolveBy = Opened.AddMinutes(Minutes) });
		}
	}
}
