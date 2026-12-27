// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow;

using Microsoft.Extensions.Logging;

namespace GoldBull.OpsRotaPlus.Workflow.Escalation;

/// <summary>
/// The course of one escalation run. It is part of the workflow body, so it follows the rules of one: time comes from the
/// context, and there is no random value and no input or output.
/// </summary>
internal sealed partial class EscalationRun
{
	// A state step has no practical attempt limit: a run that gave up would leave an open alert that nobody pages for.
	private static readonly StepRetryPolicy _stateRetry = new(TimeSpan.FromSeconds(5), int.MaxValue)
	{
		BackoffCoefficient = 2,
		MaxRetryInterval = TimeSpan.FromMinutes(5),
	};

	private static readonly StepRetryPolicy _sendRetry = new(TimeSpan.FromSeconds(2), 3) { BackoffCoefficient = 2 };

	// The last page of an alert: about eight minutes of waits, so that an outage does not lose it.
	private static readonly StepRetryPolicy _fallbackRetry = new(TimeSpan.FromSeconds(5), 12)
	{
		BackoffCoefficient = 2,
		MaxRetryInterval = TimeSpan.FromMinutes(1),
	};

	// Bounded, because the history of events is not worth holding up a page for.
	private static readonly StepRetryPolicy _recordRetry = new(TimeSpan.FromSeconds(1), 3) { BackoffCoefficient = 2 };

	private readonly WorkflowRunContext _context;
	private readonly EscalationInputV1 _input;
	private readonly ILogger _logger;
	private readonly IOpsRotaPlusEscalationSteps _steps;
	private readonly IOpsRotaPlusEscalationSteps _sends;
	private readonly IOpsRotaPlusEscalationSteps _fallbacks;
	private readonly IOpsRotaPlusEscalationSteps _records;

	// The groups whose levels the run has used, so that handing over cannot go in a circle.
	private readonly HashSet<Guid> _visited = [];

	// One receive is outstanding at a time, and it is renewed only after it completed.
	private Task<AlertActionV1>? _action;
	private Task _automations = Task.CompletedTask;
	private Guid _group;
	private int _plan;
	private int _level;
	private int _repeat;
	private int _notified;

	/// <summary>Initializes a new instance of the <see cref="EscalationRun"/> class.</summary>
	/// <param name="context">The context of the workflow.</param>
	/// <param name="input">The input of the run.</param>
	/// <param name="sendTimeout">The time limit of one attempt to send.</param>
	/// <param name="logger">A logger that is silent during replay.</param>
	public EscalationRun(WorkflowRunContext context, EscalationInputV1 input, TimeSpan sendTimeout, ILogger logger)
	{
		_context = context;
		_input = input;
		_group = input.AssignmentGroupId;
		_plan = input.PlanNumber;
		_logger = logger;
		_steps = context.CreateClient<IOpsRotaPlusEscalationSteps>(new StepCallOptions { Retry = _stateRetry });
		_sends = context.CreateClient<IOpsRotaPlusEscalationSteps>(new StepCallOptions { Retry = _sendRetry, AttemptTimeout = sendTimeout });
		_fallbacks = context.CreateClient<IOpsRotaPlusEscalationSteps>(new StepCallOptions { Retry = _fallbackRetry, AttemptTimeout = sendTimeout });
		_records = context.CreateClient<IOpsRotaPlusEscalationSteps>(new StepCallOptions { Retry = _recordRetry });
	}

	/// <summary>Runs the escalation to its end, and watches the deadline of the alert once it is acknowledged.</summary>
	/// <returns>A <see cref="Task{TResult}"/> that returns how the run ended.</returns>
	public async Task<EscalationResultV1> RunAsync()
	{
		EscalationOutcomeV1? outcome = await ReadEndAsync().ConfigureAwait(true);

		if (outcome is { } over && over != EscalationOutcomeV1.Acknowledged)
		{
			return Result(over);
		}

		_action = ReceiveAction();

		// Started first and awaited last, so that the run records how they ended.
		_automations = outcome is null ? RunAutomationsAsync() : Task.CompletedTask;
		EscalationResultV1 result;

		while (true)
		{
			if (outcome is null)
			{
				result = await EscalateAsync().ConfigureAwait(true);

				if (result.Outcome != EscalationOutcomeV1.Acknowledged)
				{
					break;
				}
			}

			// Answers nothing when the alert was reopened, so that it is escalated again.
			outcome = await WatchAsync().ConfigureAwait(true);

			if (outcome is { } ended)
			{
				result = Result(ended);
				break;
			}
		}

		await _automations.ConfigureAwait(true);
		return result;
	}

	// Goes through the levels of the group, and of each group it hands over to.
	private async Task<EscalationResultV1> EscalateAsync()
	{
		while (true)
		{
			_ = _visited.Add(_group);
			_ = await _steps.AssignOnCallAsync(new AssignOnCallRequestV1(_input.AlertId, _input.RunNumber, _group)).ConfigureAwait(true);
			IReadOnlyList<EscalationLevelV1> levels = await _steps
				.PlanLevelsAsync(new PlanLevelsRequestV1(_input.AlertId, _input.RunNumber, _group))
				.ConfigureAwait(true);

			if (levels.Count == 0)
			{
				await RecordAsync(AlertEventKind.NoPolicy, null).ConfigureAwait(true);
				return await FinishAsync(noPolicy: true).ConfigureAwait(true);
			}

			Pass pass = await PageLevelsAsync(levels).ConfigureAwait(true);

			if (pass.Ended is { } ended)
			{
				return Result(ended);
			}

			if (pass.MoveTo is not { } target)
			{
				return await FinishAsync(noPolicy: false).ConfigureAwait(true);
			}

			// A new plan number, so that somebody who is in both groups is paged by each.
			_group = target;
			_plan++;
		}
	}

	// The delivery checks that are still due are made after the fallback page, which they must not hold back.
	private async Task<EscalationResultV1> FinishAsync(bool noPolicy)
	{
		EscalationOutcomeV1 outcome = await CloseAsync(noPolicy).ConfigureAwait(true);

		if (outcome is EscalationOutcomeV1.Unacknowledged or EscalationOutcomeV1.NoPolicy)
		{
			await Task.WhenAll(_checks).ConfigureAwait(true);
		}

		return Result(outcome);
	}

	private static EscalationOutcomeV1? End(AlertStateV1 state) => state switch
	{
		{ Superseded: true } => EscalationOutcomeV1.Superseded,
		{ Status: AlertStatus.Acknowledged } => EscalationOutcomeV1.Acknowledged,
		{ Status: AlertStatus.Resolved } => EscalationOutcomeV1.Resolved,
		{ Status: AlertStatus.Unacknowledged } => EscalationOutcomeV1.Unacknowledged,
		_ => null,
	};

	private EscalationResultV1 Result(EscalationOutcomeV1 outcome) => new(outcome, _level, _repeat, _notified);

	private Task<AlertActionV1> ReceiveAction() => _context.ReceiveEvent<AlertActionV1>(EscalationNames.ALERT_ACTION_EVENT);

	// Answers null while the alert is open and this run holds it.
	private async Task<EscalationOutcomeV1?> ReadEndAsync()
		=> End(await _steps.OpenAlertAsync(new OpenAlertRequestV1(_input.AlertId, _input.RunNumber)).ConfigureAwait(true));

	private async Task<Pass> PageLevelsAsync(IReadOnlyList<EscalationLevelV1> levels)
	{
		for (int repeat = 0; repeat <= _input.Repeats; repeat++)
		{
			foreach (EscalationLevelV1 level in levels)
			{
				if (await WaitAsync(level.DelaySeconds).ConfigureAwait(true) is { } ended)
				{
					return new Pass(ended, null);
				}

				_level = level.Level;
				_repeat = repeat;

				if (level is { Action: EscalationAction.Reassign, TargetGroupId: { } target })
				{
					return await HandOverAsync(level.Level, target).ConfigureAwait(true);
				}

				if (await NotifyLevelAsync(level).ConfigureAwait(true) is { } closed)
				{
					return new Pass(closed, null);
				}
			}
		}

		// The last level is given its delay to be acknowledged in as well.
		return new Pass(await WaitAsync(levels[^1].DelaySeconds).ConfigureAwait(true), null);
	}

	// A refused handover ends the levels, and the run goes to the fallback group.
	private async Task<Pass> HandOverAsync(int level, Guid target)
	{
		string detail = string.Create(CultureInfo.InvariantCulture, $"Level {level}, group {target}");

		if (_visited.Contains(target) || _visited.Count > _input.MaxReassignments)
		{
			await RecordAsync(AlertEventKind.ReassignmentStopped, detail).ConfigureAwait(true);
			return new Pass(null, null);
		}

		await RecordAsync(AlertEventKind.Reassigned, detail).ConfigureAwait(true);
		return new Pass(null, target);
	}

	// Waits for a level delay. An event makes the run read the alert, which ends the wait when the alert is closed.
	private async Task<EscalationOutcomeV1?> WaitAsync(int seconds)
	{
		using CancellationTokenSource abandoned = new();
		Task timer = _context.CreateTimer(_context.CurrentUtcDateTime.AddSeconds(seconds), true, abandoned.Token);

		while (await Task.WhenAny(timer, _action!).ConfigureAwait(true) != timer)
		{
			_ = await _action!.ConfigureAwait(true);
			_action = ReceiveAction();

			if (await ReadEndAsync().ConfigureAwait(true) is { } ended)
			{
				// Not CancelAsync, which would leave the thread the engine replays the workflow on.
#pragma warning disable CA1849
				abandoned.Cancel();
#pragma warning restore CA1849
				return ended;
			}
		}

		await timer.ConfigureAwait(true);
		return null;
	}

	// A group that has a channel of its own gets one post there, and its members are paged only when it has none.
	private async Task<EscalationOutcomeV1?> NotifyLevelAsync(EscalationLevelV1 level)
	{
		if (level is { TargetGroupId: { } groupId, Channel: { } groupChannel } && EscalationSender.HasGroupChannels(groupChannel))
		{
			NotifyRecipientResultV1? post = await NotifyAsync(level.Level, null, groupId, groupChannel).ConfigureAwait(true);

			if (post?.Outcome != AlertNotificationOutcome.NoAddress)
			{
				return await TallyAsync(level.Level, groupChannel, "group", [groupId], [post]).ConfigureAwait(true);
			}
		}

		ResolveRecipientsResultV1 recipients = await _steps
			.ResolveRecipientsAsync(new ResolveRecipientsRequestV1(_input.AlertId, _input.RunNumber, level.MatrixId))
			.ConfigureAwait(true);

		if (recipients.Superseded)
		{
			return EscalationOutcomeV1.Superseded;
		}

		if (recipients.UserIds.Count == 0 || level.Channel is not { } channel)
		{
			await RecordAsync(AlertEventKind.NoRecipient, string.Create(CultureInfo.InvariantCulture, $"Level {level.Level}")).ConfigureAwait(true);
			return null;
		}

		NotifyRecipientResultV1?[] results = await Task
			.WhenAll(recipients.UserIds.Select(userId => NotifyAsync(level.Level, userId, null, channel)))
			.ConfigureAwait(true);
		StartDeliveryChecks(level.Level, channel, recipients.UserIds, results);

		return await TallyAsync(level.Level, channel, "user", recipients.UserIds, results).ConfigureAwait(true);
	}

	// Records what a level sent, and says whether the run is over.
	private async Task<EscalationOutcomeV1?> TallyAsync(
		int level,
		NotificationType channel,
		string kind,
		IReadOnlyList<Guid> ids,
		NotifyRecipientResultV1?[] results)
	{
		int sent = results.Count(result => result?.Outcome is AlertNotificationOutcome.Sent or AlertNotificationOutcome.Duplicate);
		_notified += sent;

		if (sent > 0)
		{
			await RecordAsync(AlertEventKind.Notified, string.Create(CultureInfo.InvariantCulture, $"Level {level}, pages: {sent}")).ConfigureAwait(true);
		}

		for (int index = 0; index < results.Length; index++)
		{
			string? reason = results[index] is { } result ? EscalationSender.WhyUnreachable(result.Outcome) : null;

			if (results[index] is null || reason is not null)
			{
				string page = string.Create(CultureInfo.InvariantCulture, $"Level {level}, {kind} {ids[index]}, {channel}");
				await RecordAsync(AlertEventKind.NotificationFailed, reason is null ? page : $"{page}: {reason}").ConfigureAwait(true);
			}
		}

		if (results.Any(result => result?.Outcome == AlertNotificationOutcome.Superseded))
		{
			return EscalationOutcomeV1.Superseded;
		}

		return results.Any(result => result?.Outcome == AlertNotificationOutcome.AlertClosed)
			? await ReadEndAsync().ConfigureAwait(true)
			: null;
	}

	// Answers null when every attempt failed, so that one recipient cannot stop the escalation.
	private async Task<NotifyRecipientResultV1?> NotifyAsync(int level, Guid? userId, Guid? groupId, NotificationType channel)
	{
		try
		{
			return await _sends
				.NotifyRecipientAsync(new NotifyRecipientRequestV1(_input.AlertId, _input.RunNumber, _plan, _repeat, level, userId, channel, groupId))
				.ConfigureAwait(true);
		}
		catch (StepFailedException failure)
		{
			LogPageFailed(failure, _input.AlertId, userId ?? groupId ?? Guid.Empty, channel);
			return null;
		}
	}

	private async Task<EscalationOutcomeV1> CloseAsync(bool noPolicy)
	{
		AlertStateV1 state = await _steps.CloseEscalationAsync(new CloseEscalationRequestV1(_input.AlertId, _input.RunNumber)).ConfigureAwait(true);

		if (state is not { Superseded: false, Status: AlertStatus.Unacknowledged })
		{
			return End(state) ?? EscalationOutcomeV1.Unacknowledged;
		}

		await RecordAsync(AlertEventKind.Unacknowledged, null).ConfigureAwait(true);

		try
		{
			_ = await _fallbacks.NotifyFallbackAsync(new NotifyFallbackRequestV1(_input.AlertId, _input.RunNumber, _plan)).ConfigureAwait(true);
		}
		catch (StepFailedException failure)
		{
			LogFallbackFailed(failure, _input.AlertId);
			await RecordAsync(AlertEventKind.NotificationFailed, "Fallback group").ConfigureAwait(true);
		}

		return noPolicy ? EscalationOutcomeV1.NoPolicy : EscalationOutcomeV1.Unacknowledged;
	}

	private async Task RecordAsync(AlertEventKind kind, string? detail)
	{
		try
		{
			_ = await _records.RecordAlertEventAsync(new RecordAlertEventRequestV1(_input.AlertId, _input.RunNumber, kind, detail)).ConfigureAwait(true);
		}
		catch (StepFailedException failure)
		{
			LogRecordFailed(failure, _input.AlertId, kind);
		}
	}

	// How the levels of one group ended: the run is over, or hands over to another group, or neither when they are used up.
	private readonly record struct Pass(EscalationOutcomeV1? Ended, Guid? MoveTo);

	[LoggerMessage(EventId = 1, Level = LogLevel.Error, Message = "The page of alert {AlertId} to user or group {RecipientId} on {Channel} failed on every attempt.")]
	private partial void LogPageFailed(Exception failure, Guid alertId, Guid recipientId, NotificationType channel);

	[LoggerMessage(EventId = 2, Level = LogLevel.Critical, Message = "The fallback page of alert {AlertId} failed on every attempt.")]
	private partial void LogFallbackFailed(Exception failure, Guid alertId);

	[LoggerMessage(EventId = 3, Level = LogLevel.Warning, Message = "The {Kind} event of alert {AlertId} could not be recorded.")]
	private partial void LogRecordFailed(Exception failure, Guid alertId, AlertEventKind kind);
}
