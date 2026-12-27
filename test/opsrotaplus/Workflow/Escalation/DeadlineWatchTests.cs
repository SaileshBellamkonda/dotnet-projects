// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;

using GoldBull.Workflow;

namespace GoldBull.OpsRotaPlus.Workflow.Escalation;

/// <summary>
/// Tests what a run does once its alert is acknowledged: it waits for the warning point and the deadline, reminds, and
/// escalates again. The steps decide with the real deadline rules over a target of 100 minutes, so the warning point is
/// 75 and the run looks again at least every 5 minutes.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeadlineWatchTests
{
	private static readonly Guid First = Guid.Parse("00000000-0000-0000-0000-000000000001");
	private static readonly TimeSpan Delay = TimeSpan.FromMinutes(5);
	private static readonly TimeSpan Recheck = TimeSpan.FromMinutes(5);

	[Fact]
	public async Task AcknowledgedAlert_IsRemindedOnceThenEscalatedAgainWhenTheDeadlinePasses()
	{
		FakeEscalationSteps steps = Steps(deadlineMinutes: 100);
		EscalationHost host = await StartAcknowledgedAsync(steps);
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);

		await ElapseUntilAsync(host, () => !steps.Reminders.IsEmpty, "the reminder");
		int before = steps.Reopenings.Count;
		await ElapseUntilAsync(host, () => !steps.Reopenings.IsEmpty, "the deadline");
		await ElapseUntilAsync(host, () => !steps.Pages.IsEmpty, "a page of the second escalation");

		Assert.Equal(0, before);
		Assert.Single(steps.Reminders);
		Assert.Equal(steps.Reminders.Single().Deadline, steps.Reopenings.Single().Deadline);
		NotifyRecipientRequestV1 page = steps.Pages.First();
		Assert.Equal((2, 1), (page.PlanNumber, page.Level));
		Assert.Equal(
			[AlertEventKind.DeadlineReminder, AlertEventKind.DeadlinePassed, AlertEventKind.Notified],
			steps.Events.Select(entry => entry.Kind).Where(kind => kind is AlertEventKind.DeadlineReminder or AlertEventKind.DeadlinePassed or AlertEventKind.Notified));
	}

	// The same deadline passed already, so the second acknowledgement keeps the alert quiet until somebody resolves it.
	[Fact]
	public async Task AcknowledgedAgainAfterTheRestart_IsWatchedWithoutAnotherRestart()
	{
		FakeEscalationSteps steps = Steps(deadlineMinutes: 100);
		EscalationHost host = await StartAcknowledgedAsync(steps);
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		await ElapseUntilAsync(host, () => !steps.Reopenings.IsEmpty, "the deadline");
		await ElapseUntilAsync(host, () => !steps.Pages.IsEmpty, "a page of the second escalation");

		steps.Status = AlertStatus.Acknowledged;
		await host.RaiseAsync(AlertActionKindV1.Acknowledged);
		int seen = steps.Evaluations.Count;
		await ElapseUntilAsync(host, () => steps.Evaluations.Count >= seen + 3, "three more evaluations");
		steps.Status = AlertStatus.Resolved;
		await host.RaiseAsync(AlertActionKindV1.Resolved);
		EscalationResultV1 result = await host.CompleteAsync();

		Assert.Equal(EscalationOutcomeV1.Resolved, result.Outcome);
		Assert.Single(steps.Reopenings);
		Assert.Single(steps.Reminders);
		Assert.Single(steps.Pages);
	}

	[Fact]
	public async Task ResolvedWhileWatching_EndsAtOnce()
	{
		FakeEscalationSteps steps = Steps(deadlineMinutes: 100);
		EscalationHost host = await StartAcknowledgedAsync(steps);
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		await host.WaitForAsync(() => !steps.Evaluations.IsEmpty, "the first evaluation");

		steps.Status = AlertStatus.Resolved;
		await host.RaiseAsync(AlertActionKindV1.Resolved);
		EscalationResultV1 result = await host.CompleteAsync();

		Assert.Equal(EscalationOutcomeV1.Resolved, result.Outcome);
		Assert.Empty(steps.Reminders);
		Assert.Empty(steps.Reopenings);
	}

	[Fact]
	public async Task NoDeadline_EndsAcknowledged()
	{
		FakeEscalationSteps steps = Steps(deadlineMinutes: null);
		EscalationHost host = await StartAcknowledgedAsync(steps);
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);

		EscalationResultV1 result = await host.CompleteAsync();

		Assert.Equal(EscalationOutcomeV1.Acknowledged, result.Outcome);
		Assert.Single(steps.Evaluations);
	}

	// The clock does not move: the event alone makes the run look again.
	[Fact]
	public async Task DeadlineChanged_IsEvaluatedAtOnce()
	{
		FakeEscalationSteps steps = Steps(deadlineMinutes: 1000);
		EscalationHost host = await StartAcknowledgedAsync(steps);
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		await host.WaitForAsync(() => !steps.Evaluations.IsEmpty, "the first evaluation");

		steps.DeadlineMinutes = 1;
		host.Elapse(TimeSpan.FromMinutes(2));
		await host.RaiseAsync(AlertActionKindV1.DeadlineChanged);
		await host.WaitForAsync(() => !steps.Reopenings.IsEmpty, "the restart");

		Assert.Empty(steps.Reminders);
	}

	[Fact]
	public async Task WatchMode_PagesNobodyAndReminds()
	{
		FakeEscalationSteps steps = Steps(deadlineMinutes: 100);
		steps.Status = AlertStatus.Acknowledged;
		EscalationHost host = await EscalationHost.StartAsync(steps, watch: true);
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);

		await ElapseUntilAsync(host, () => !steps.Reminders.IsEmpty, "the reminder");

		Assert.Empty(steps.Pages);
		Assert.Empty(steps.Attempts);
	}

	[Fact]
	public async Task SupersededWhileWatching_Ends()
	{
		FakeEscalationSteps steps = Steps(deadlineMinutes: 100);
		steps.SupersededAt = nameof(IOpsRotaPlusEscalationSteps.EvaluateDeadlineAsync);
		EscalationHost host = await StartAcknowledgedAsync(steps);
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);

		EscalationResultV1 result = await host.CompleteAsync();

		Assert.Equal(EscalationOutcomeV1.Superseded, result.Outcome);
	}

	[Fact]
	public async Task ReminderThatFailsOnEveryAttempt_IsRecordedAndTriedAtALaterWake()
	{
		FakeEscalationSteps steps = Steps(deadlineMinutes: 100);
		steps.Failures[nameof(IOpsRotaPlusEscalationSteps.RemindAcknowledgerAsync)] = 3;
		EscalationHost host = await StartAcknowledgedAsync(steps);
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);

		await ElapseUntilAsync(host, () => !steps.Reminders.IsEmpty, "a reminder that works");

		Assert.Equal(4, steps.ReminderAttempts);
		Assert.Contains(steps.Events, entry => entry.Kind == AlertEventKind.NotificationFailed && entry.Detail == "Deadline reminder");
	}

	[Fact]
	public async Task LongWatch_ContinuesAsNewAndKeepsWatching()
	{
		FakeEscalationSteps steps = Steps(deadlineMinutes: 100_000);
		EscalationHost host = await StartAcknowledgedAsync(steps);
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);

		await ElapseUntilAsync(host, () => steps.Evaluations.Count > 55, "more than 50 wakes");

		WorkflowSnapshot? latest = await host.LatestAsync();
		Assert.NotEqual(host.FirstExecutionId, latest!.Instance.ExecutionId);
		steps.Status = AlertStatus.Resolved;
		await host.RaiseAsync(AlertActionKindV1.Resolved);
		Assert.Equal(EscalationOutcomeV1.Resolved, (await host.CompleteLatestAsync()).Outcome);
	}

	private static FakeEscalationSteps Steps(int? deadlineMinutes)
	{
		FakeEscalationSteps steps = new() { DeadlineMinutes = deadlineMinutes };
		steps.AddLevel(1, Delay, First);
		return steps;
	}

	// An alert that is acknowledged before the first level is due.
	private static async Task<EscalationHost> StartAcknowledgedAsync(FakeEscalationSteps steps)
	{
		EscalationHost host = await EscalationHost.StartAsync(steps).ConfigureAwait(false);
		await host.ExpectLevelTimerAsync(1, Delay).ConfigureAwait(false);
		steps.Status = AlertStatus.Acknowledged;
		await host.RaiseAsync(AlertActionKindV1.Acknowledged).ConfigureAwait(false);
		return host;
	}

	// Moves the clock on one recheck interval at a time until the condition holds.
	private static async Task ElapseUntilAsync(EscalationHost host, Func<bool> condition, string what)
	{
		long started = TimeProvider.System.GetTimestamp();

		while (!condition())
		{
			Assert.True(TimeProvider.System.GetElapsedTime(started) < TimeSpan.FromSeconds(40), $"Timed out waiting for {what}.");
			host.Elapse(Recheck);
			await Task.Delay(TimeSpan.FromMilliseconds(100), TestContext.Current.CancellationToken).ConfigureAwait(false);
		}
	}
}
