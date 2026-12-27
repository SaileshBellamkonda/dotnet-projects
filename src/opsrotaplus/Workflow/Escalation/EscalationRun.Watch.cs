// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow;

using Microsoft.Extensions.Logging;

namespace GoldBull.OpsRotaPlus.Workflow.Escalation;

// What follows an acknowledgement: waiting for the warning point and the deadline of the alert.
internal sealed partial class EscalationRun
{
	// A watch can last for weeks, so the history is started over before it grows large.
	private const int WAKES_PER_EXECUTION = 50;

	// Only for a decision without a time to wake, which the rules give with no wait.
	private static readonly TimeSpan _defaultWake = TimeSpan.FromMinutes(1);

	private int _wakes;

	// Answers how the run ends, or null when the alert is open and has to be escalated.
	private async Task<EscalationOutcomeV1?> WatchAsync()
	{
		while (true)
		{
			DeadlineDecisionV1 decision = await _steps
				.EvaluateDeadlineAsync(new EvaluateDeadlineRequestV1(_input.AlertId, _input.RunNumber, _plan, _context.CurrentUtcDateTime))
				.ConfigureAwait(true);

			switch (decision.Action)
			{
				case DeadlineActionV1.Superseded:
					return EscalationOutcomeV1.Superseded;

				case DeadlineActionV1.Stop:
					return await ReadEndAsync().ConfigureAwait(true);

				case DeadlineActionV1.Restart when decision.Deadline is { } passed:
					if (await _steps.ReopenForDeadlineAsync(new ReopenForDeadlineRequestV1(_input.AlertId, _input.RunNumber, passed)).ConfigureAwait(true))
					{
						await RestartAsync().ConfigureAwait(true);
						return null;
					}

					if (await ReadEndAsync().ConfigureAwait(true) is var now && now != EscalationOutcomeV1.Acknowledged)
					{
						return now;
					}

					break;

				case DeadlineActionV1.Remind when decision.Deadline is { } deadline:
					if (await RemindAsync(deadline).ConfigureAwait(true))
					{
						return EscalationOutcomeV1.Superseded;
					}

					break;
			}

			await SleepAsync(decision.WakeAt ?? _context.CurrentUtcDateTime + _defaultWake).ConfigureAwait(true);

			if (++_wakes >= WAKES_PER_EXECUTION)
			{
				await _automations.ConfigureAwait(true);
				_context.ContinueAsNew(_input with { PlanNumber = _plan, Mode = EscalationModeV1.Watch }, carryUnreceivedEvents: true);
				return EscalationOutcomeV1.Acknowledged;
			}
		}
	}

	// A new plan number, so that the people of the levels are paged again.
	private async Task RestartAsync()
	{
		await RecordAsync(AlertEventKind.DeadlinePassed, null).ConfigureAwait(true);
		AlertStateV1 state = await _steps.OpenAlertAsync(new OpenAlertRequestV1(_input.AlertId, _input.RunNumber)).ConfigureAwait(true);
		_group = state.AssignmentGroupId;
		_plan++;
		_visited.Clear();
	}

	// Answers true when a newer run holds the alert. A reminder that failed stays unmarked, so a later wake tries it again.
	private async Task<bool> RemindAsync(DateTime deadline)
	{
		try
		{
			RemindAcknowledgerResultV1 result = await _sends
				.RemindAcknowledgerAsync(new RemindAcknowledgerRequestV1(_input.AlertId, _input.RunNumber, _plan, deadline))
				.ConfigureAwait(true);

			if (result.Notified > 0)
			{
				await RecordAsync(AlertEventKind.DeadlineReminder, null).ConfigureAwait(true);
			}

			return result.Superseded;
		}
		catch (StepFailedException failure)
		{
			LogReminderFailed(failure, _input.AlertId);
			await RecordAsync(AlertEventKind.NotificationFailed, "Deadline reminder").ConfigureAwait(true);
			return false;
		}
	}

	// Waits until a time or an event of the alert, after which the deadline is looked at again.
	private async Task SleepAsync(DateTime until)
	{
		using CancellationTokenSource abandoned = new();
		Task timer = _context.CreateTimer(until, true, abandoned.Token);

		if (await Task.WhenAny(timer, _action!).ConfigureAwait(true) == timer)
		{
			await timer.ConfigureAwait(true);
			return;
		}

		_ = await _action!.ConfigureAwait(true);
		_action = ReceiveAction();

		// Not CancelAsync, which would leave the thread the engine replays the workflow on.
#pragma warning disable CA1849
		abandoned.Cancel();
#pragma warning restore CA1849
	}

	[LoggerMessage(EventId = 6, Level = LogLevel.Error, Message = "The deadline reminder of alert {AlertId} failed on every attempt.")]
	private partial void LogReminderFailed(Exception failure, Guid alertId);
}
