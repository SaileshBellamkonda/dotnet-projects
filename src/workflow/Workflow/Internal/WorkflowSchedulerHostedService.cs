// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Internal;

/// <summary>
/// Runs the rounds of the due schedules of one store for the lifetime of the host.
/// </summary>
/// <remarks>
/// <para>
/// A look claims one due schedule after the other, plans its round and completes it, until nothing is due, and then waits
/// <see cref="WorkflowSchedulerOptions.PollInterval"/>. A schedule that cannot be evaluated records why and is looked at
/// again after five minutes. A store call that fails ends the look; the next one tries again, and the store hands the
/// schedule out again once its lease has ended.
/// </para>
/// <para>
/// The store is neither provisioned nor started here: a worker's own hosted service does that.
/// </para>
/// </remarks>
/// <param name="store">The store; it must implement <see cref="IWorkflowScheduleStore"/>.</param>
/// <param name="options">The tuning to run with.</param>
/// <param name="timeProvider">The time provider that drives the wait between two looks.</param>
/// <param name="logger">The logger a failed round is reported to.</param>
[SuppressMessage("Performance", "CA1812", Justification = "Instantiated by the DI container via AddWorkflowScheduler.")]
internal sealed class WorkflowSchedulerHostedService(
	IWorkflowStore store,
	WorkflowSchedulerOptions options,
	TimeProvider timeProvider,
	ILogger logger) : BackgroundService
{
	// A schedule that cannot be evaluated here would fail again at once, and would be claimed again at once.
	private static readonly TimeSpan _evaluationRetryDelay = TimeSpan.FromMinutes(5);

	/// <summary>Gets the meter the rounds are counted on. Defaults to the engine's shared meter.</summary>
	public Meter Meter { get; init; } = WorkflowEngineMeter.Instance;

	private EngineMetrics Metrics => EngineMetrics.For(Meter);

	/// <summary>Gets the options of the scheduler, which a test environment tunes before it starts the service.</summary>
	/// <value>The options the registration made.</value>
	internal WorkflowSchedulerOptions Options => options;

	/// <inheritdoc/>
	/// <exception cref="WorkflowStoreConfigurationException">The store does not implement <see cref="IWorkflowScheduleStore"/>, so there would never be anything to run.</exception>
	public override async Task StartAsync(CancellationToken cancellationToken)
	{
		if (store is not IWorkflowScheduleStore)
		{
			throw new WorkflowStoreConfigurationException(
				$"A scheduler is registered, but the workflow store '{store.GetType().Name}' keeps no schedules: it does not implement {nameof(IWorkflowScheduleStore)}.");
		}

		await base.StartAsync(cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	protected override async Task ExecuteAsync(CancellationToken stoppingToken)
	{
		IWorkflowScheduleStore schedules = (IWorkflowScheduleStore)store;
		try
		{
			while (!stoppingToken.IsCancellationRequested)
			{
				await RunDueRoundsAsync(schedules, stoppingToken).ConfigureAwait(false);
				await Task.Delay(options.PollInterval, timeProvider, stoppingToken).ConfigureAwait(false);
			}
		}
		catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
		{
			// The host is stopping. A claimed schedule whose round was not completed is claimed again after its lease.
		}
	}

	private async Task RunDueRoundsAsync(IWorkflowScheduleStore schedules, CancellationToken cancellationToken)
	{
		while (!cancellationToken.IsCancellationRequested
			&& await ClaimAsync(schedules, cancellationToken).ConfigureAwait(false) is { } claim
			&& await TryCompleteAsync(schedules, claim, cancellationToken).ConfigureAwait(false))
		{
		}
	}

	// Nothing to claim and a failed claim both end the look.
	private async Task<WorkflowScheduleClaim?> ClaimAsync(IWorkflowScheduleStore schedules, CancellationToken cancellationToken)
	{
		try
		{
			return await schedules.TryClaimDueScheduleAsync(options.LeaseDuration, cancellationToken).ConfigureAwait(false);
		}
		catch (Exception exception) when (!cancellationToken.IsCancellationRequested && !exception.IsFatal())
		{
			Metrics.RecordScheduleRound(EngineMetrics.SCHEDULE_ROUND_STORE_FAILED);
			WorkflowSchedulerLog.ClaimFailed(logger, exception);
			return null;
		}
	}

	// Returns whether the look goes on: a failed store call ends it, a lost lease does not.
	private async Task<bool> TryCompleteAsync(IWorkflowScheduleStore schedules, WorkflowScheduleClaim claim, CancellationToken cancellationToken)
	{
		WorkflowScheduleRound round = PlanRound(claim);
		try
		{
			if (await schedules.CompleteScheduleRoundAsync(round, cancellationToken).ConfigureAwait(false) is { } outcomes)
			{
				Report(claim.Schedule.Definition, round, outcomes);
			}
			else
			{
				// Nothing of the round happened. The schedule was changed or claimed again, and is planned from what it is then.
				Metrics.RecordScheduleRound(EngineMetrics.SCHEDULE_ROUND_LEASE_LOST);
				WorkflowSchedulerLog.LeaseLost(logger, round.ScheduleId);
			}

			return true;
		}
		catch (Exception exception) when (!cancellationToken.IsCancellationRequested && !exception.IsFatal())
		{
			Metrics.RecordScheduleRound(EngineMetrics.SCHEDULE_ROUND_STORE_FAILED);
			WorkflowSchedulerLog.CompletionFailed(logger, round.ScheduleId, exception);
			return false;
		}
	}

	// What an applied round did. Only the planner leaves the error empty.
	private void Report(WorkflowScheduleDefinition definition, WorkflowScheduleRound round, IReadOnlyDictionary<string, WorkflowScheduleStartStatus> outcomes)
	{
		Metrics.RecordScheduleRound(round.LastError is null ? EngineMetrics.SCHEDULE_ROUND_COMPLETED : EngineMetrics.SCHEDULE_ROUND_EVALUATION_FAILED);
		Metrics.RecordScheduleDueTimes(round.SkippedIncrement, round.MissedIncrement);
		ReportStarts(definition, round, outcomes);

		if (round.SkippedIncrement > 0)
		{
			WorkflowSchedulerLog.Skipped(logger, definition.Id, round.SkippedIncrement, definition.WorkflowName);
		}

		if (round.MissedIncrement > 0)
		{
			WorkflowSchedulerLog.Missed(logger, definition.Id, round.MissedIncrement, definition.WorkflowName);
		}
	}

	// What the store says became of each start: asking for one does not mean that it happened.
	private void ReportStarts(WorkflowScheduleDefinition definition, WorkflowScheduleRound round, IReadOnlyDictionary<string, WorkflowScheduleStartStatus> outcomes)
	{
		int created = 0;
		int existing = 0;
		int taken = 0;
		foreach (CreateWorkflowRequest start in round.Starts)
		{
			switch (outcomes[start.InstanceId])
			{
				case WorkflowScheduleStartStatus.Created:
					created++;
					break;
				case WorkflowScheduleStartStatus.AlreadyStarted:
					existing++;
					break;
				default:
					taken++;
					WorkflowSchedulerLog.StartRefused(logger, definition.Id, start.InstanceId, definition.WorkflowName);
					break;
			}
		}

		Metrics.RecordScheduleStarts(EngineMetrics.SCHEDULE_START_CREATED, created);
		Metrics.RecordScheduleStarts(EngineMetrics.SCHEDULE_START_ALREADY_STARTED, existing);
		Metrics.RecordScheduleStarts(EngineMetrics.SCHEDULE_START_TAKEN_BY_ANOTHER, taken);

		if (created + existing > 0)
		{
			WorkflowSchedulerLog.Started(logger, definition.Id, created + existing, definition.WorkflowName);
		}
	}

	private WorkflowScheduleRound PlanRound(WorkflowScheduleClaim claim)
	{
		try
		{
			return WorkflowScheduleRoundPlanner.Plan(claim, options.MaxStartsPerRound);
		}
		catch (Exception exception) when (!exception.IsFatal())
		{
			// The planner does no I/O, so what it throws is about this schedule on this host.
			WorkflowSchedule schedule = claim.Schedule;
			WorkflowSchedulerLog.EvaluationFailed(logger, schedule.Definition.Id, exception);

			return new WorkflowScheduleRound
			{
				ScheduleId = schedule.Definition.Id,
				LockToken = claim.LockToken,
				NextDueAt = schedule.NextDueAt,
				NextActionAt = claim.Now + _evaluationRetryDelay,
				LastDueAt = schedule.LastDueAt,
				BufferedDueAt = schedule.BufferedDueAt,
				LastError = $"The schedule could not be evaluated: {exception.Message}",
			};
		}
	}
}
