// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Schedules;

namespace GoldBull.Workflow.Api;

/// <summary>
/// A <see cref="FakeWorkflowStore"/> that keeps schedules too, in a dictionary, and records what it was asked and what it
/// was asked to start. It has no scheduler rounds.
/// </summary>
internal class FakeScheduleWorkflowStore : FakeWorkflowStore, IWorkflowScheduleStore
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

	/// <summary>Gets or sets what runs once, after the next read of one schedule has taken its answer: a change made in between.</summary>
	public Action? AfterRead { get; set; }

	/// <summary>Gets the start requests this store was given outside a round, in order.</summary>
	public List<CreateWorkflowRequest> Started { get; } = [];

	/// <summary>Gets or sets what becomes of each start.</summary>
	public Func<CreateWorkflowRequest, WorkflowScheduleStartStatus> StartStatus { get; set; } = static _ => WorkflowScheduleStartStatus.Created;

	/// <summary>Gives a stored schedule a fairness key, as code on the server would have.</summary>
	/// <param name="id">The schedule.</param>
	/// <param name="key">The key.</param>
	public void SetFairnessKey(string id, string key)
		=> _schedules[id] = _schedules[id] with { Definition = _schedules[id].Definition with { FairnessKey = key } };

	/// <summary>Stores a schedule, as a create that already happened.</summary>
	/// <param name="id">The id of the schedule.</param>
	/// <param name="paused">Whether it is paused.</param>
	/// <param name="workflowName">The workflow it starts.</param>
	/// <returns>The stored schedule.</returns>
	public WorkflowSchedule Seed(string id, bool paused = false, string workflowName = "Order")
	{
		DateTime now = DateTime.UtcNow;
		return _schedules[id] = new WorkflowSchedule
		{
			Definition = new WorkflowScheduleDefinition { Id = id, WorkflowName = workflowName, Cron = "0 2 * * *" },
			Revision = 1,
			Paused = paused,
			NextDueAt = paused ? null : now.AddHours(1),
			CreatedAt = now,
			UpdatedAt = now,
		};
	}

	/// <summary>Gives a stored schedule another workflow name, as an update by another caller would.</summary>
	/// <param name="id">The id of the schedule.</param>
	/// <param name="workflowName">The new workflow name.</param>
	public void Rename(string id, string workflowName)
		=> _ = Change(id, expectedRevision: null, stored => stored with { Definition = stored.Definition with { WorkflowName = workflowName } });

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
	{
		WorkflowSchedule? stored = _schedules.GetValueOrDefault(scheduleId);
		Action? after = AfterRead;
		AfterRead = null;
		after?.Invoke();
		return Task.FromResult(stored);
	}

	public Task<WorkflowScheduleQueryResult> QuerySchedulesAsync(WorkflowScheduleQuery query, CancellationToken cancellationToken = default)
	{
		LastScheduleQuery = query;
		return ScheduleQueryException is null
			? Task.FromResult(new WorkflowScheduleQueryResult
			{
				Schedules = [.. _schedules.Values.Where(schedule => query.AllowedNamePatterns is not { } patterns
					|| WorkflowNamePatterns.IsAllowed(patterns, schedule.Definition.WorkflowName))],
				ContinuationToken = NextContinuationToken,
			})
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

	public Task<bool> DeleteScheduleAsync(string scheduleId, long? expectedRevision, CancellationToken cancellationToken = default)
	{
		if (!_schedules.TryGetValue(scheduleId, out WorkflowSchedule? stored))
		{
			return Task.FromResult(false);
		}

		CheckRevision(stored, expectedRevision);
		return Task.FromResult(_schedules.Remove(scheduleId));
	}

	public Task<WorkflowScheduleClaim?> TryClaimDueScheduleAsync(TimeSpan leaseDuration, CancellationToken cancellationToken = default)
		=> throw new NotSupportedException();

	public Task<IReadOnlyDictionary<string, WorkflowScheduleStartStatus>?> CompleteScheduleRoundAsync(WorkflowScheduleRound round, CancellationToken cancellationToken = default)
		=> throw new NotSupportedException();

	public Task<IReadOnlyDictionary<string, WorkflowScheduleStartStatus>?> StartScheduledAsync(string scheduleId, long expectedRevision, IReadOnlyList<CreateWorkflowRequest> requests, CancellationToken cancellationToken = default)
	{
		if (!_schedules.TryGetValue(scheduleId, out WorkflowSchedule? stored))
		{
			return Task.FromResult<IReadOnlyDictionary<string, WorkflowScheduleStartStatus>?>(null);
		}

		CheckRevision(stored, expectedRevision);
		Started.AddRange(requests);
		return Task.FromResult<IReadOnlyDictionary<string, WorkflowScheduleStartStatus>?>(requests.ToDictionary(static request => request.InstanceId, StartStatus));
	}

	private static void CheckRevision(WorkflowSchedule stored, long? expectedRevision)
	{
		if (expectedRevision is not null && expectedRevision != stored.Revision)
		{
			throw new WorkflowScheduleRevisionConflictException("The schedule changed.");
		}
	}

	private WorkflowSchedule? Change(string scheduleId, long? expectedRevision, Func<WorkflowSchedule, WorkflowSchedule> change)
	{
		if (!_schedules.TryGetValue(scheduleId, out WorkflowSchedule? stored))
		{
			return null;
		}

		CheckRevision(stored, expectedRevision);
		return _schedules[scheduleId] = change(stored) with { Revision = stored.Revision + 1, UpdatedAt = DateTime.UtcNow };
	}
}

/// <summary>A <see cref="FakeScheduleWorkflowStore"/> that declares it applies the name patterns of its queries.</summary>
internal sealed class NameFilteringScheduleWorkflowStore : FakeScheduleWorkflowStore, IWorkflowNameFilteringStore;
