// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Schedules;
using GoldBull.Workflow.Store.Internal;

namespace GoldBull.Workflow.Store;

/// <content>The schedules of the hub.</content>
internal sealed partial class InMemoryWorkflowStore : IWorkflowScheduleStore
{
	/// <inheritdoc />
	public async Task<WorkflowSchedule> CreateScheduleAsync(WorkflowScheduleDefinition definition, DateTime? nextDueAt, string? actor, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(definition);

		return await ExecuteAsync((hub, now) =>
		{
			// The limit comes first, as in the routine, so a full hub says so for a taken id too.
			if (hub.Schedules.Count >= WorkflowScheduleLimits.MAX_SCHEDULES_PER_HUB)
			{
				throw new WorkflowScheduleLimitExceededException($"Hub {HubName} already holds {WorkflowScheduleLimits.MAX_SCHEDULES_PER_HUB} schedules.");
			}

			if (hub.Schedules.ContainsKey(definition.Id))
			{
				throw new WorkflowScheduleAlreadyExistsException($"Schedule {definition.Id} already exists.");
			}

			string? named = Named(actor);
			DateTime? due = AsUtc(nextDueAt);
			InMemorySchedule schedule = new()
			{
				State = new WorkflowSchedule
				{
					Definition = Keep(definition),
					Revision = 1,
					NextDueAt = due,
					CreatedAt = now,
					CreatedBy = named,
					UpdatedAt = now,
					UpdatedBy = named,
				},
				NextActionAt = due,
			};
			hub.Schedules.Add(definition.Id, schedule);
			return Copy(schedule.State);
		}, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc />
	public async Task<WorkflowSchedule?> GetScheduleAsync(string scheduleId, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(scheduleId);

		return await ExecuteAsync((hub, _) => hub.Schedules.TryGetValue(scheduleId, out InMemorySchedule? schedule) ? Copy(schedule.State) : null, cancellationToken)
			.ConfigureAwait(false);
	}

	/// <inheritdoc />
	public async Task<WorkflowScheduleQueryResult> QuerySchedulesAsync(WorkflowScheduleQuery query, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(query);
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(query.PageSize, nameof(query));

		return await ExecuteAsync((hub, _) =>
		{
			ContinuationTokenPayload? cursor = DecodeContinuationToken(query.ContinuationToken);
			int pageSize = Math.Min(query.PageSize, MAX_PAGE_SIZE);

			// One more than the page, which says whether another page follows.
			List<WorkflowSchedule> page = [.. hub.Schedules
				.Where(entry => (cursor is not { } after || string.CompareOrdinal(entry.Key, after.InstanceId) > 0) && Matches(entry.Value.State.Definition, query))
				.OrderBy(entry => entry.Key, StringComparer.Ordinal)
				.Take(pageSize + 1)
				.Select(entry => Copy(entry.Value.State))];

			string? nextToken = null;
			if (page.Count > pageSize)
			{
				page.RemoveAt(pageSize);

				// The token of the workflow query. Only the id is read back.
				nextToken = EncodeContinuationToken(new(DateTime.UnixEpoch, page[^1].Definition.Id, page[^1].Definition.Id, Descending: false));
			}

			return new WorkflowScheduleQueryResult { Schedules = page, ContinuationToken = nextToken };
		}, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc />
	public async Task<WorkflowSchedule?> UpdateScheduleAsync(WorkflowScheduleDefinition definition, long expectedRevision, DateTime? nextDueAt, string? actor, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(definition);

		return await ExecuteAsync((hub, now) =>
		{
			if (!hub.Schedules.TryGetValue(definition.Id, out InMemorySchedule? schedule))
			{
				return null;
			}

			CheckRevision(schedule.State, expectedRevision);
			return Change(schedule, schedule.State with { Definition = Keep(definition) }, nextDueAt, actor, now);
		}, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc />
	public async Task<WorkflowSchedule?> SetSchedulePausedAsync(string scheduleId, bool paused, DateTime? nextDueAt, long? expectedRevision, string? actor, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(scheduleId);

		return await ExecuteAsync((hub, now) =>
		{
			if (!hub.Schedules.TryGetValue(scheduleId, out InMemorySchedule? schedule))
			{
				return null;
			}

			if (expectedRevision is { } expected)
			{
				CheckRevision(schedule.State, expected);
			}

			return Change(schedule, schedule.State with { Paused = paused }, nextDueAt, actor, now);
		}, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc />
	public async Task<bool> DeleteScheduleAsync(string scheduleId, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(scheduleId);

		return await ExecuteAsync((hub, _) => hub.Schedules.Remove(scheduleId), cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc />
	public Task<WorkflowScheduleClaim?> TryClaimDueScheduleAsync(TimeSpan leaseDuration, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task<IReadOnlyDictionary<string, WorkflowScheduleStartStatus>?> CompleteScheduleRoundAsync(WorkflowScheduleRound round, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task<IReadOnlyDictionary<string, WorkflowScheduleStartStatus>> StartScheduledAsync(string scheduleId, IReadOnlyList<CreateWorkflowRequest> requests, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <summary>Refuses a change planned from another revision.</summary>
	/// <exception cref="WorkflowScheduleRevisionConflictException">The schedule is at another revision.</exception>
	private static void CheckRevision(WorkflowSchedule schedule, long expectedRevision)
	{
		if (schedule.Revision != expectedRevision)
		{
			throw new WorkflowScheduleRevisionConflictException($"Schedule {schedule.Definition.Id} is at revision {schedule.Revision}, not {expectedRevision}.");
		}
	}

	/// <summary>
	/// Applies a change a caller made: it raises the revision, ends a lease, drops a buffered due time and leaves a paused
	/// schedule without anything due.
	/// </summary>
	private static WorkflowSchedule Change(InMemorySchedule schedule, WorkflowSchedule changed, DateTime? nextDueAt, string? actor, DateTime now)
	{
		DateTime? due = changed.Paused ? null : AsUtc(nextDueAt);
		schedule.State = changed with
		{
			Revision = changed.Revision + 1,
			NextDueAt = due,
			BufferedDueAt = null,
			UpdatedAt = now,
			UpdatedBy = Named(actor),
		};
		schedule.NextActionAt = due;
		schedule.LockToken = null;
		schedule.LockedUntil = null;

		return Copy(schedule.State);
	}

	/// <summary>Gets the actor to record, or <see langword="null"/> when nobody is named.</summary>
	private static string? Named(string? actor) => string.IsNullOrEmpty(actor) ? null : actor;

	/// <summary>Builds the definition the store keeps: its own tags, and times in UTC.</summary>
	private static WorkflowScheduleDefinition Keep(WorkflowScheduleDefinition definition)
		=> definition with
		{
			Tags = definition.Tags is null ? null : new Dictionary<string, string>(definition.Tags),
			StartAt = AsUtc(definition.StartAt),
			EndAt = AsUtc(definition.EndAt),
		};

	/// <summary>Copies a schedule for a caller, who may not reach what the store keeps.</summary>
	private static WorkflowSchedule Copy(WorkflowSchedule schedule)
		=> schedule with { Definition = Keep(schedule.Definition), RecentInstanceIds = [.. schedule.RecentInstanceIds] };

	/// <summary>Tells whether a schedule passes the filters of a query.</summary>
	private static bool Matches(WorkflowScheduleDefinition definition, WorkflowScheduleQuery query)
		=> (query.IdPattern is null || MatchesGlob(query.IdPattern, definition.Id))
			&& (query.WorkflowNamePattern is null || MatchesGlob(query.WorkflowNamePattern, definition.WorkflowName))
			&& (query.AllowedNamePatterns is not { } patterns || WorkflowNamePatterns.IsAllowed(patterns, definition.WorkflowName));

	/// <summary>Tells whether a filter pattern matches all of a value, as <c>LIKE</c> does in the PostgreSQL store.</summary>
	// A filter matches the reserved entity call name too, which the rules for allowed names leave out. The literal
	// character put before both changes no match and keeps those rules from seeing that name.
	private static bool MatchesGlob(string pattern, string value)
		=> WorkflowNamePatterns.IsAllowed([string.Concat("x", pattern)], string.Concat("x", value));
}
