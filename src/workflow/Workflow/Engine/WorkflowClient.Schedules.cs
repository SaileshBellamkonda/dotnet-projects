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
	public async Task<bool> DeleteScheduleAsync(string scheduleId, long? expectedRevision = null, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(scheduleId);

		return await RequireScheduleStore().DeleteScheduleAsync(scheduleId, expectedRevision, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async Task<WorkflowSchedule?> PauseScheduleAsync(string scheduleId, string? actor = null, long? expectedRevision = null, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(scheduleId);

		return await RequireScheduleStore().SetSchedulePausedAsync(scheduleId, paused: true, nextDueAt: null, expectedRevision, actor, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async Task<WorkflowSchedule?> ResumeScheduleAsync(string scheduleId, string? actor = null, long? expectedRevision = null, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(scheduleId);
		IWorkflowScheduleStore schedules = RequireScheduleStore();

		return await FromWhatWasReadAsync(expectedRevision, () => ResumeAsReadAsync(schedules, scheduleId, actor, expectedRevision, cancellationToken)).ConfigureAwait(false);
	}

	// The next due time comes from the definition that was read, so the resume names its revision.
	private async Task<WorkflowSchedule?> ResumeAsReadAsync(
		IWorkflowScheduleStore schedules, string scheduleId, string? actor, long? expectedRevision, CancellationToken cancellationToken)
	{
		WorkflowSchedule? stored = await ReadAtAsync(schedules, scheduleId, expectedRevision, cancellationToken).ConfigureAwait(false);
		if (stored is not { Paused: true })
		{
			return stored;
		}

		DateTime? nextDueAt = WorkflowScheduleCalculator.GetNextOccurrence(stored.Definition, WorkflowScheduleRoundPlanner.IntervalAnchor(stored, stored.Definition), UtcNow());
		return await schedules.SetSchedulePausedAsync(scheduleId, paused: false, nextDueAt, stored.Revision, actor, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async Task<WorkflowScheduleStartResult?> TriggerScheduleAsync(string scheduleId, string? requestId = null, long? expectedRevision = null, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(scheduleId);
		IWorkflowScheduleStore schedules = RequireScheduleStore();
		string request = requestId ?? Guid.NewGuid().ToString("N");

		return await FromWhatWasReadAsync(expectedRevision, async () =>
		{
			WorkflowSchedule? stored = await ReadAtAsync(schedules, scheduleId, expectedRevision, cancellationToken).ConfigureAwait(false);
			if (stored is null)
			{
				return null;
			}

			DateTime now = UtcNow();
			string instanceId = WorkflowScheduleInstanceId.ForRequest(stored.Definition.Id, request);
			IReadOnlyList<WorkflowScheduleStartResult>? results = await StartScheduleAsync(
				schedules, stored, [WorkflowScheduleRoundPlanner.CreateStart(stored.Definition, instanceId, now, now)], cancellationToken).ConfigureAwait(false);
			return results?[0];
		}).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async Task<IReadOnlyList<WorkflowScheduleStartResult>?> BackfillScheduleAsync(string scheduleId, DateTime fromUtc, DateTime toUtc, long? expectedRevision = null, CancellationToken cancellationToken = default)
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

		return await FromWhatWasReadAsync<IReadOnlyList<WorkflowScheduleStartResult>?>(expectedRevision, async () =>
		{
			WorkflowSchedule? stored = await ReadAtAsync(schedules, scheduleId, expectedRevision, cancellationToken).ConfigureAwait(false);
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
					stored,
					[.. due.Select(dueAt => WorkflowScheduleRoundPlanner.CreateStart(definition, WorkflowScheduleInstanceId.ForDueTime(definition.Id, dueAt), dueAt, now))],
					cancellationToken).ConfigureAwait(false);
		}).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async Task<IReadOnlyList<DateTime>?> PreviewScheduleAsync(string scheduleId, int count, long? expectedRevision = null, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(scheduleId);
		ValidatePreviewCount(count);

		WorkflowSchedule? stored = await ReadAtAsync(RequireScheduleStore(), scheduleId, expectedRevision, cancellationToken).ConfigureAwait(false);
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

	// A change built from a read names the revision it read. When that no longer holds, a caller without an expectation of
	// its own has it done once more from what the schedule is now; a second change is the caller's to see.
	private static async Task<TResult> FromWhatWasReadAsync<TResult>(long? expectedRevision, Func<Task<TResult>> action)
	{
		try
		{
			return await action().ConfigureAwait(false);
		}
		catch (WorkflowScheduleRevisionConflictException) when (expectedRevision is null)
		{
			return await action().ConfigureAwait(false);
		}
	}

	private static async Task<WorkflowSchedule?> ReadAtAsync(
		IWorkflowScheduleStore schedules, string scheduleId, long? expectedRevision, CancellationToken cancellationToken)
	{
		WorkflowSchedule? stored = await schedules.GetScheduleAsync(scheduleId, cancellationToken).ConfigureAwait(false);

		return stored is null || expectedRevision is null || stored.Revision == expectedRevision
			? stored
			: throw new WorkflowScheduleRevisionConflictException($"Schedule {scheduleId} is at revision {stored.Revision}, not {expectedRevision}.");
	}

	// The requests are built from the definition that was read, so the store takes them for that revision only. Null when
	// the schedule is gone and nothing was started.
	private static async Task<IReadOnlyList<WorkflowScheduleStartResult>?> StartScheduleAsync(
		IWorkflowScheduleStore schedules, WorkflowSchedule stored, IReadOnlyList<CreateWorkflowRequest> requests, CancellationToken cancellationToken)
	{
		IReadOnlyDictionary<string, WorkflowScheduleStartStatus>? statuses =
			await schedules.StartScheduledAsync(stored.Definition.Id, stored.Revision, requests, cancellationToken).ConfigureAwait(false);

		return statuses is null
			? null
			: [.. requests.Select(request => new WorkflowScheduleStartResult { InstanceId = request.InstanceId, Status = statuses[request.InstanceId] })];
	}

	private DateTime UtcNow() => TimeProvider.GetUtcNow().UtcDateTime;

	private IWorkflowScheduleStore RequireScheduleStore()
		=> _store as IWorkflowScheduleStore
			?? throw new WorkflowStoreConfigurationException($"The workflow store '{_store.GetType().Name}' keeps no schedules: it does not implement {nameof(IWorkflowScheduleStore)}.");
}
