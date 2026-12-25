// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Schedules;

namespace GoldBull.Workflow.Api;

/// <summary>
/// A <see cref="FakeWorkflowStore"/> that keeps schedules too, in a dictionary, and records what it was asked. It has no
/// scheduler rounds or starts.
/// </summary>
internal sealed class FakeScheduleWorkflowStore : FakeWorkflowStore, IWorkflowScheduleStore
{
	private readonly SortedDictionary<string, WorkflowSchedule> _schedules = new(StringComparer.Ordinal);

	/// <summary>Gets the schedules as they are stored now, by id.</summary>
	public IReadOnlyDictionary<string, WorkflowSchedule> Schedules => _schedules;

	/// <summary>Gets the last query this store was asked for.</summary>
	public WorkflowScheduleQuery? LastScheduleQuery { get; private set; }

	/// <summary>Gets or sets the token a query answers with.</summary>
	public string? NextContinuationToken { get; set; }

	/// <summary>Gets or sets the exception a create throws.</summary>
	public Exception? CreateException { get; set; }

	/// <summary>Gets or sets the exception a query throws.</summary>
	public Exception? ScheduleQueryException { get; set; }

	/// <summary>Gets or sets a value indicating whether every resume finds the schedule changed since it was read.</summary>
	public bool ResumeConflicts { get; set; }

	/// <summary>Stores a schedule, as a create that already happened.</summary>
	/// <param name="id">The id of the schedule.</param>
	/// <param name="paused">Whether it is paused.</param>
	/// <returns>The stored schedule.</returns>
	public WorkflowSchedule Seed(string id, bool paused = false)
	{
		DateTime now = DateTime.UtcNow;
		return _schedules[id] = new WorkflowSchedule
		{
			Definition = new WorkflowScheduleDefinition { Id = id, WorkflowName = "Order", Cron = "0 2 * * *" },
			Revision = 1,
			Paused = paused,
			NextDueAt = paused ? null : now.AddHours(1),
			CreatedAt = now,
			UpdatedAt = now,
		};
	}

	public Task<WorkflowSchedule> CreateScheduleAsync(WorkflowScheduleDefinition definition, DateTime? nextDueAt, string? actor, CancellationToken cancellationToken = default)
	{
		if (CreateException is not null)
		{
			throw CreateException;
		}

		if (_schedules.ContainsKey(definition.Id))
		{
			throw new WorkflowScheduleAlreadyExistsException("The schedule exists.");
		}

		DateTime now = DateTime.UtcNow;
		return Task.FromResult(_schedules[definition.Id] = new WorkflowSchedule
		{
			Definition = definition,
			Revision = 1,
			NextDueAt = nextDueAt,
			CreatedAt = now,
			CreatedBy = actor,
			UpdatedAt = now,
			UpdatedBy = actor,
		});
	}

	public Task<WorkflowSchedule?> GetScheduleAsync(string scheduleId, CancellationToken cancellationToken = default)
		=> Task.FromResult(_schedules.GetValueOrDefault(scheduleId));

	public Task<WorkflowScheduleQueryResult> QuerySchedulesAsync(WorkflowScheduleQuery query, CancellationToken cancellationToken = default)
	{
		LastScheduleQuery = query;
		return ScheduleQueryException is null
			? Task.FromResult(new WorkflowScheduleQueryResult { Schedules = [.. _schedules.Values], ContinuationToken = NextContinuationToken })
			: throw ScheduleQueryException;
	}

	public Task<WorkflowSchedule?> UpdateScheduleAsync(WorkflowScheduleDefinition definition, long expectedRevision, DateTime? nextDueAt, string? actor, CancellationToken cancellationToken = default)
		=> Task.FromResult(Change(definition.Id, expectedRevision, stored => stored with
		{
			Definition = definition,
			NextDueAt = stored.Paused ? null : nextDueAt,
			UpdatedBy = actor,
		}));

	public Task<WorkflowSchedule?> SetSchedulePausedAsync(string scheduleId, bool paused, DateTime? nextDueAt, long? expectedRevision, string? actor, CancellationToken cancellationToken = default)
	{
		if (ResumeConflicts && !paused)
		{
			throw new WorkflowScheduleRevisionConflictException("The schedule changed.");
		}

		return Task.FromResult(Change(scheduleId, expectedRevision, stored => stored with
		{
			Paused = paused,
			NextDueAt = paused ? null : nextDueAt,
			UpdatedBy = actor,
		}));
	}

	public Task<bool> DeleteScheduleAsync(string scheduleId, CancellationToken cancellationToken = default)
		=> Task.FromResult(_schedules.Remove(scheduleId));

	public Task<WorkflowScheduleClaim?> TryClaimDueScheduleAsync(TimeSpan leaseDuration, CancellationToken cancellationToken = default)
		=> throw new NotSupportedException();

	public Task<IReadOnlyDictionary<string, WorkflowScheduleStartStatus>?> CompleteScheduleRoundAsync(WorkflowScheduleRound round, CancellationToken cancellationToken = default)
		=> throw new NotSupportedException();

	public Task<IReadOnlyDictionary<string, WorkflowScheduleStartStatus>> StartScheduledAsync(string scheduleId, IReadOnlyList<CreateWorkflowRequest> requests, CancellationToken cancellationToken = default)
		=> throw new NotSupportedException();

	private WorkflowSchedule? Change(string scheduleId, long? expectedRevision, Func<WorkflowSchedule, WorkflowSchedule> change)
	{
		if (!_schedules.TryGetValue(scheduleId, out WorkflowSchedule? stored))
		{
			return null;
		}

		if (expectedRevision is not null && expectedRevision != stored.Revision)
		{
			throw new WorkflowScheduleRevisionConflictException("The schedule changed.");
		}

		return _schedules[scheduleId] = change(stored) with { Revision = stored.Revision + 1, UpdatedAt = DateTime.UtcNow };
	}
}
