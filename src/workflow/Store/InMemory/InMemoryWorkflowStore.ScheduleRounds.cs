// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Schedules;
using GoldBull.Workflow.Store.Internal;

namespace GoldBull.Workflow.Store;

/// <content>What the scheduler does with schedules: claim one, complete its round and start instances.</content>
internal sealed partial class InMemoryWorkflowStore
{
	/// <inheritdoc />
	public async Task<WorkflowScheduleClaim?> TryClaimDueScheduleAsync(TimeSpan leaseDuration, CancellationToken cancellationToken = default)
	{
		ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(leaseDuration, TimeSpan.Zero);

		return await ExecuteAsync((hub, now) => SchedulesHeld ? null : ClaimSchedule(hub, leaseDuration, now), cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc />
	public async Task<IReadOnlyDictionary<string, WorkflowScheduleStartStatus>?> CompleteScheduleRoundAsync(WorkflowScheduleRound round, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(round);

		return await ExecuteAsync((hub, now) => CompleteRound(hub, round, now), cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc />
	public async Task<IReadOnlyDictionary<string, WorkflowScheduleStartStatus>?> StartScheduledAsync(string scheduleId, long expectedRevision, IReadOnlyList<CreateWorkflowRequest> requests, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(scheduleId);
		ArgumentNullException.ThrowIfNull(requests);

		return await ExecuteAsync((hub, now) =>
		{
			if (!hub.Schedules.TryGetValue(scheduleId, out InMemorySchedule? schedule))
			{
				return null;
			}

			CheckRevision(schedule.State, expectedRevision);
			Dictionary<string, WorkflowScheduleStartStatus> outcomes = StartInstances(hub, scheduleId, requests, now);
			SignalWork(outcomes.Keys);
			return outcomes;
		}, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Tells whether a claim would take a schedule.</summary>
	private static bool IsClaimable(InMemorySchedule schedule, DateTime now)
		=> !schedule.State.Paused && schedule.NextActionAt <= now && (schedule.LockedUntil is null || schedule.LockedUntil <= now);

	/// <summary>Leases the schedule that has been due longest, when there is one.</summary>
	private static WorkflowScheduleClaim? ClaimSchedule(InMemoryHub hub, TimeSpan leaseDuration, DateTime now)
	{
		InMemorySchedule? next = hub.Schedules.Values
			.Where(schedule => IsClaimable(schedule, now))
			.OrderBy(schedule => schedule.NextActionAt)
			.ThenBy(schedule => schedule.State.Definition.Id, StringComparer.Ordinal)
			.FirstOrDefault();

		if (next is null)
		{
			return null;
		}

		Guid token = Guid.NewGuid();
		next.LockedUntil = now + leaseDuration;
		next.LockToken = token;
		string scheduleId = next.State.Definition.Id;

		return new WorkflowScheduleClaim
		{
			Schedule = Copy(next.State),
			LockToken = token.ToString(),
			Now = now,
			RunningInstanceIds = [.. next.State.RecentInstanceIds.Where(instanceId => Runs(hub, scheduleId, instanceId))],
		};
	}

	/// <summary>Applies a round as one transaction, or returns <see langword="null"/> and changes nothing when its token does not hold.</summary>
	private Dictionary<string, WorkflowScheduleStartStatus>? CompleteRound(InMemoryHub hub, WorkflowScheduleRound round, DateTime now)
	{
		// The end of the lease is not looked at: the token holds until another claim or a change by a caller.
		if (!Guid.TryParse(round.LockToken, out Guid token)
			|| !hub.Schedules.TryGetValue(round.ScheduleId, out InMemorySchedule? schedule)
			|| schedule.LockToken != token)
		{
			return null;
		}

		// Read before the first write, so that a message that cannot be read leaves nothing applied.
		(string Target, WorkflowOutboundMessage Message)[] terminations = [.. round.Terminations.Select(message => (message.TargetInstanceId, message))];
		Dictionary<string, WorkflowScheduleStartStatus> outcomes = StartInstances(hub, round.ScheduleId, round.Starts, now);

		// Terminations make room for new instances, so without one there is nothing to make room for.
		if (outcomes.ContainsValue(WorkflowScheduleStartStatus.Created))
		{
			Wake(hub, [.. terminations
				.Where(termination => termination.Target is not null && hub.Instances.ContainsKey(termination.Target))
				.Select(termination => Queue(hub, termination.Message with { RevivesTerminalInstance = false, RevivesForRerun = false }, now))]);
		}

		List<string> recent = [.. schedule.State.RecentInstanceIds];
		foreach ((string instanceId, WorkflowScheduleStartStatus outcome) in outcomes)
		{
			if (outcome != WorkflowScheduleStartStatus.TakenByAnother && !recent.Contains(instanceId, StringComparer.Ordinal))
			{
				recent.Add(instanceId);
			}
		}

		string? taken = round.Starts.Select(start => start.InstanceId).FirstOrDefault(id => outcomes[id] == WorkflowScheduleStartStatus.TakenByAnother);
		schedule.State = schedule.State with
		{
			NextDueAt = AsUtc(round.NextDueAt),
			LastDueAt = AsUtc(round.LastDueAt),
			BufferedDueAt = AsUtc(round.BufferedDueAt),
			MissedCount = schedule.State.MissedCount + round.MissedIncrement,
			SkippedCount = schedule.State.SkippedCount + round.SkippedIncrement,
			LastError = taken is null ? round.LastError : $"Instance {taken} is held by an instance that is not of this schedule, so nothing was started under it.",
			RecentInstanceIds = Trim(hub, round.ScheduleId, recent),
		};
		schedule.NextActionAt = AsUtc(round.NextActionAt);
		schedule.LockToken = null;
		schedule.LockedUntil = null;

		SignalWork(outcomes.Keys.Concat(terminations.Select(termination => termination.Target).Where(target => target is not null)));
		return outcomes;
	}

	/// <summary>
	/// Creates the instance of each start whose id has none, and says for each id whether it was created, had been started
	/// by the schedule already, or is held by another instance. The first start of an id decides.
	/// </summary>
	/// <returns>The outcomes by instance id, in the order the ids were first given.</returns>
	private Dictionary<string, WorkflowScheduleStartStatus> StartInstances(InMemoryHub hub, string scheduleId, IReadOnlyList<CreateWorkflowRequest> requests, DateTime now)
	{
		// Grouped before the first write, so that a request that cannot be read leaves nothing applied.
		(string InstanceId, CreateWorkflowRequest Request)[] starts = [.. requests
			.DistinctBy(request => request.InstanceId, StringComparer.Ordinal)
			.Select(request => (request.InstanceId, request))];
		Dictionary<string, WorkflowScheduleStartStatus> outcomes = new(StringComparer.Ordinal);

		foreach ((string instanceId, CreateWorkflowRequest request) in starts)
		{
			if (hub.Instances.TryGetValue(instanceId, out InMemoryInstance? instance))
			{
				InMemoryExecution? current = hub.FindExecution(instanceId, instance.CurrentExecutionId);
				outcomes[instanceId] = current?.Name == request.Name && IsOfSchedule(current, scheduleId)
					? WorkflowScheduleStartStatus.AlreadyStarted
					: WorkflowScheduleStartStatus.TakenByAnother;
				continue;
			}

			// A scheduled start replaces nothing, so the statuses of the request are not read.
			CreateWorkflow(hub, request with { DedupeStatuses = [] }, now);
			Publish(WorkflowChangeKind.Created, instanceId, request.ExecutionId);
			outcomes[instanceId] = WorkflowScheduleStartStatus.Created;
		}

		return outcomes;
	}

	/// <summary>
	/// Cuts the recent instance ids to the limit. The ids of instances that do not run leave first, oldest first, and what
	/// stays keeps its order.
	/// </summary>
	private static string[] Trim(InMemoryHub hub, string scheduleId, List<string> recent)
		=> recent.Count <= WorkflowScheduleLimits.MAX_RECENT_INSTANCE_IDS
			? [.. recent]
			: [.. recent
				.Select((instanceId, position) => (InstanceId: instanceId, Position: position))
				.OrderByDescending(entry => Runs(hub, scheduleId, entry.InstanceId))
				.ThenByDescending(entry => entry.Position)
				.Take(WorkflowScheduleLimits.MAX_RECENT_INSTANCE_IDS)
				.OrderBy(entry => entry.Position)
				.Select(entry => entry.InstanceId)];

	/// <summary>Tells whether an instance is a running one of a schedule. A pending or suspended one counts.</summary>
	private static bool Runs(InMemoryHub hub, string scheduleId, string instanceId)
		=> hub.Instances.TryGetValue(instanceId, out InMemoryInstance? instance)
			&& !IsTerminal(instance.Status)
			&& IsOfSchedule(hub.FindExecution(instanceId, instance.CurrentExecutionId), scheduleId);

	private static bool IsOfSchedule(InMemoryExecution? execution, string scheduleId)
		=> execution is not null
			&& execution.Tags.TryGetValue(WorkflowScheduleTags.SCHEDULE_ID, out string? tagged)
			&& string.Equals(tagged, scheduleId, StringComparison.Ordinal);
}
