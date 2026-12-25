// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Schedules;

namespace GoldBull.Workflow.Engine;

public sealed partial class WorkflowClient : IWorkflowScheduleClient
{
	// Neither may be scheduled: a workflow of either name acts on another instance, past the restrictions on workflow names.
	private const string EVENT_RELAY_NAME = "Workflow/EventRelay";

	/// <inheritdoc/>
	public async Task<WorkflowSchedule> CreateScheduleAsync(WorkflowScheduleDefinition definition, string? actor = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(definition);
		ValidateSchedule(definition);
		IWorkflowScheduleStore schedules = RequireScheduleStore();

		DateTime now = UtcNow();
		DateTime? nextDueAt = WorkflowScheduleCalculator.GetNextOccurrence(definition, now, now);
		return await schedules.CreateScheduleAsync(definition, nextDueAt, actor, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async Task<WorkflowSchedule?> GetScheduleAsync(string scheduleId, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(scheduleId);

		return await RequireScheduleStore().GetScheduleAsync(scheduleId, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async Task<WorkflowScheduleQueryResult> QuerySchedulesAsync(WorkflowScheduleQuery query, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(query);

		return await RequireScheduleStore().QuerySchedulesAsync(query, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async Task<WorkflowSchedule?> UpdateScheduleAsync(WorkflowScheduleDefinition definition, long expectedRevision, string? actor = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(definition);
		ValidateSchedule(definition);
		IWorkflowScheduleStore schedules = RequireScheduleStore();

		WorkflowSchedule? stored = await schedules.GetScheduleAsync(definition.Id, cancellationToken).ConfigureAwait(false);
		if (stored is null)
		{
			return null;
		}

		DateTime? nextDueAt = WorkflowScheduleCalculator.GetNextOccurrence(definition, WorkflowScheduleRoundPlanner.IntervalAnchor(stored, definition), UtcNow());
		return await schedules.UpdateScheduleAsync(definition, expectedRevision, nextDueAt, actor, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async Task<bool> DeleteScheduleAsync(string scheduleId, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(scheduleId);

		return await RequireScheduleStore().DeleteScheduleAsync(scheduleId, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async Task<WorkflowSchedule?> PauseScheduleAsync(string scheduleId, string? actor = null, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(scheduleId);

		return await RequireScheduleStore().SetSchedulePausedAsync(scheduleId, paused: true, nextDueAt: null, expectedRevision: null, actor, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async Task<WorkflowSchedule?> ResumeScheduleAsync(string scheduleId, string? actor = null, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(scheduleId);
		IWorkflowScheduleStore schedules = RequireScheduleStore();

		try
		{
			return await ResumeAsReadAsync(schedules, scheduleId, actor, cancellationToken).ConfigureAwait(false);
		}
		catch (WorkflowScheduleRevisionConflictException)
		{
			// Changed between the read and the write. Once more from what it is now; a second change is the caller's to see.
			return await ResumeAsReadAsync(schedules, scheduleId, actor, cancellationToken).ConfigureAwait(false);
		}
	}

	// The next due time comes from the definition that was read, so the resume names its revision.
	private async Task<WorkflowSchedule?> ResumeAsReadAsync(IWorkflowScheduleStore schedules, string scheduleId, string? actor, CancellationToken cancellationToken)
	{
		WorkflowSchedule? stored = await schedules.GetScheduleAsync(scheduleId, cancellationToken).ConfigureAwait(false);
		if (stored is not { Paused: true })
		{
			return stored;
		}

		DateTime? nextDueAt = WorkflowScheduleCalculator.GetNextOccurrence(stored.Definition, WorkflowScheduleRoundPlanner.IntervalAnchor(stored, stored.Definition), UtcNow());
		return await schedules.SetSchedulePausedAsync(scheduleId, paused: false, nextDueAt, stored.Revision, actor, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async Task<WorkflowScheduleStartResult?> TriggerScheduleAsync(string scheduleId, string? requestId = null, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(scheduleId);
		IWorkflowScheduleStore schedules = RequireScheduleStore();

		WorkflowSchedule? stored = await schedules.GetScheduleAsync(scheduleId, cancellationToken).ConfigureAwait(false);
		if (stored is null)
		{
			return null;
		}

		DateTime now = UtcNow();
		string instanceId = WorkflowScheduleInstanceId.ForRequest(stored.Definition.Id, requestId ?? Guid.NewGuid().ToString("N"));
		IReadOnlyList<WorkflowScheduleStartResult> results = await StartScheduleAsync(
			schedules, stored.Definition.Id, [WorkflowScheduleRoundPlanner.CreateStart(stored.Definition, instanceId, now, now)], cancellationToken).ConfigureAwait(false);
		return results[0];
	}

	/// <inheritdoc/>
	public async Task<IReadOnlyList<WorkflowScheduleStartResult>?> BackfillScheduleAsync(string scheduleId, DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(scheduleId);
		DateTime from = AsUtc(fromUtc, nameof(fromUtc));
		DateTime to = AsUtc(toUtc, nameof(toUtc));
		DateTime now = UtcNow();
		if (to < from || to > now)
		{
			throw new ArgumentException("The end of a backfill must not be before its start or after now.", nameof(toUtc));
		}

		IWorkflowScheduleStore schedules = RequireScheduleStore();
		WorkflowSchedule? stored = await schedules.GetScheduleAsync(scheduleId, cancellationToken).ConfigureAwait(false);
		if (stored is null)
		{
			return null;
		}

		WorkflowScheduleDefinition definition = stored.Definition;
		List<DateTime> due = [.. WorkflowScheduleCalculator
			.GetOccurrences(definition, WorkflowScheduleRoundPlanner.IntervalAnchor(stored, definition), from, inclusive: true)
			.TakeWhile(occurrence => occurrence <= to)
			.Take(WorkflowScheduleLimits.MAX_BACKFILL_OCCURRENCES + 1)];
		if (due.Count > WorkflowScheduleLimits.MAX_BACKFILL_OCCURRENCES)
		{
			throw new ArgumentException($"A backfill takes at most {WorkflowScheduleLimits.MAX_BACKFILL_OCCURRENCES} due times; narrow the range.", nameof(toUtc));
		}

		return due.Count == 0
			? []
			: await StartScheduleAsync(
				schedules,
				definition.Id,
				[.. due.Select(dueAt => WorkflowScheduleRoundPlanner.CreateStart(definition, WorkflowScheduleInstanceId.ForDueTime(definition.Id, dueAt), dueAt, now))],
				cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async Task<IReadOnlyList<DateTime>?> PreviewScheduleAsync(string scheduleId, int count, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(scheduleId);
		ValidatePreviewCount(count);

		WorkflowSchedule? stored = await RequireScheduleStore().GetScheduleAsync(scheduleId, cancellationToken).ConfigureAwait(false);
		return stored is null
			? null
			: [.. WorkflowScheduleCalculator
				.GetOccurrences(stored.Definition, WorkflowScheduleRoundPlanner.IntervalAnchor(stored, stored.Definition), UtcNow())
				.Take(count)];
	}

	/// <inheritdoc/>
	public IReadOnlyList<DateTime> PreviewSchedule(WorkflowScheduleDefinition definition, int count)
	{
		WorkflowScheduleValidator.Validate(definition);
		ValidatePreviewCount(count);

		DateTime now = UtcNow();
		return [.. WorkflowScheduleCalculator.GetOccurrences(definition, now, now).Take(count)];
	}

	// The factory of start requests checks nothing, so what a definition breaks here would break every start.
	private static void ValidateSchedule(WorkflowScheduleDefinition definition)
	{
		WorkflowScheduleValidator.Validate(definition);
		if (definition.WorkflowName is WORKFLOW_ENTITY_CALL_NAME or EVENT_RELAY_NAME)
		{
			throw new ArgumentException($"The workflow '{definition.WorkflowName}' cannot be scheduled.", nameof(definition));
		}
	}

	private static void ValidatePreviewCount(int count)
	{
		ArgumentOutOfRangeException.ThrowIfLessThan(count, 1);
		ArgumentOutOfRangeException.ThrowIfGreaterThan(count, WorkflowScheduleLimits.MAX_BACKFILL_OCCURRENCES);
	}

	private static DateTime AsUtc(DateTime value, string paramName)
		=> value.Kind == DateTimeKind.Local ? throw new ArgumentException("The time must be in UTC.", paramName) : DateTime.SpecifyKind(value, DateTimeKind.Utc);

	private static async Task<IReadOnlyList<WorkflowScheduleStartResult>> StartScheduleAsync(
		IWorkflowScheduleStore schedules, string scheduleId, IReadOnlyList<CreateWorkflowRequest> requests, CancellationToken cancellationToken)
	{
		IReadOnlyDictionary<string, WorkflowScheduleStartStatus> statuses = await schedules.StartScheduledAsync(scheduleId, requests, cancellationToken).ConfigureAwait(false);

		return [.. requests.Select(request => new WorkflowScheduleStartResult { InstanceId = request.InstanceId, Status = statuses[request.InstanceId] })];
	}

	private DateTime UtcNow() => TimeProvider.GetUtcNow().UtcDateTime;

	private IWorkflowScheduleStore RequireScheduleStore()
		=> _store as IWorkflowScheduleStore
			?? throw new WorkflowStoreConfigurationException($"The workflow store '{_store.GetType().Name}' keeps no schedules: it does not implement {nameof(IWorkflowScheduleStore)}.");
}
