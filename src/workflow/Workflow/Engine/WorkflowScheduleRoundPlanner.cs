// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Schedules;

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Decides what one round of the scheduler does to a claimed schedule.
/// </summary>
/// <remarks>
/// <para>
/// The planner reads no clock and does no I/O: the time is <see cref="WorkflowScheduleClaim.Now"/>, and the running
/// instances are those the claim names.
/// </para>
/// <para>
/// The due times of a round run from the stored next due time, which counts as due, up to the time of the claim. Those
/// older than the catch-up window are missed, at most <see cref="WorkflowScheduleLimits.MAX_MISSED_PER_ROUND"/> of them;
/// past that number the rest of the gap is neither walked nor counted. <see cref="WorkflowScheduleOverlapPolicy.AllowAll"/>
/// starts every other one, the oldest first, and leaves those past the limit of the round for the next one. The other
/// policies act on the latest and count the earlier ones as skipped.
/// <see cref="WorkflowScheduleOverlapPolicy.TerminateRunning"/> ends the running instances in the round that starts a new
/// one.
/// </para>
/// <para>
/// <see cref="WorkflowScheduleOverlapPolicy.BufferOne"/> keeps one due time waiting while an instance runs and looks again
/// after <see cref="BufferedRecheckInterval"/>. The waiting one is started when nothing runs, however old it is by then,
/// unless a later due time takes its place.
/// </para>
/// </remarks>
internal static class WorkflowScheduleRoundPlanner
{
	private const string DUE_TAG_FORMAT = "yyyy-MM-dd'T'HH:mm:ss'Z'";

	/// <summary>Gets how soon a schedule with a waiting due time is looked at again.</summary>
	public static TimeSpan BufferedRecheckInterval => TimeSpan.FromSeconds(10);

	/// <summary>Plans the round of a claimed schedule.</summary>
	/// <param name="claim">The claimed schedule, the time of the claim and the instances still running.</param>
	/// <param name="maxStartsPerRound">The most instances one round starts, at least 1.</param>
	/// <param name="occurrences">
	/// Where the due times come from, given as the parameters of <see cref="WorkflowScheduleCalculator.GetOccurrences"/>,
	/// or <see langword="null"/> for that method.
	/// </param>
	/// <returns>The round to complete the claim with.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="claim"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="maxStartsPerRound"/> is less than 1.</exception>
	/// <exception cref="FormatException">The cron expression cannot be used.</exception>
	/// <exception cref="TimeZoneNotFoundException">The host does not know the time zone.</exception>
	public static WorkflowScheduleRound Plan(
		WorkflowScheduleClaim claim,
		int maxStartsPerRound,
		Func<WorkflowScheduleDefinition, DateTime, DateTime, bool, IEnumerable<DateTime>>? occurrences = null)
	{
		ArgumentNullException.ThrowIfNull(claim);
		ArgumentOutOfRangeException.ThrowIfLessThan(maxStartsPerRound, 1);

		WorkflowSchedule schedule = claim.Schedule;
		WorkflowScheduleDefinition definition = schedule.Definition;
		WorkflowScheduleOverlapPolicy overlap = definition.Overlap;
		DateTime now = claim.Now;
		bool running = claim.RunningInstanceIds.Count > 0;

		// Only AllowAll starts more than the latest, so only it is bound by the limit of the round.
		int limit = overlap == WorkflowScheduleOverlapPolicy.AllowAll ? maxStartsPerRound : int.MaxValue;
		List<DateTime> taken = TakeDueTimes(schedule, now, limit, occurrences ?? WorkflowScheduleCalculator.GetOccurrences, out long missed, out DateTime? next);

		List<DateTime> starting = [];
		DateTime? buffered = null;
		long skipped = 0;
		if (overlap == WorkflowScheduleOverlapPolicy.AllowAll)
		{
			starting = taken;
		}
		else
		{
			DateTime? waiting = overlap == WorkflowScheduleOverlapPolicy.BufferOne ? schedule.BufferedDueAt : null;
			DateTime? latest = waiting;
			if (taken.Count > 0)
			{
				latest = taken[^1];
				// A later due time takes the place of the waiting one as of the other earlier ones.
				skipped = taken.Count - 1 + (waiting is null ? 0 : 1);
			}

			if (latest is { } dueAt)
			{
				if (running && overlap == WorkflowScheduleOverlapPolicy.Skip)
				{
					skipped++;
				}
				else if (running && overlap == WorkflowScheduleOverlapPolicy.BufferOne)
				{
					buffered = dueAt;
				}
				else
				{
					starting.Add(dueAt);
				}
			}
		}

		List<CreateWorkflowRequest> starts = [.. starting.Select(dueAt => CreateStart(definition, WorkflowScheduleInstanceId.ForDueTime(definition.Id, dueAt), dueAt, now))];
		List<WorkflowOutboundMessage> terminations = [];
		if (overlap == WorkflowScheduleOverlapPolicy.TerminateRunning && starts.Count > 0)
		{
			// An instance that already holds the id of a start is that start, so it is not ended.
			terminations.AddRange(claim.RunningInstanceIds
				.Where(id => !starts.Exists(start => string.Equals(start.InstanceId, id, StringComparison.Ordinal)))
				.Select(id => Terminate(id, definition.Id, now)));
		}

		DateTime? nextAction = next;
		if (buffered is not null)
		{
			DateTime recheck = now + BufferedRecheckInterval;
			nextAction = next < recheck ? next : recheck;
		}

		return new WorkflowScheduleRound
		{
			ScheduleId = definition.Id,
			LockToken = claim.LockToken,
			Starts = starts,
			Terminations = terminations,
			NextDueAt = next,
			NextActionAt = nextAction,
			LastDueAt = taken.Count > 0 ? taken[^1] : schedule.LastDueAt,
			BufferedDueAt = buffered,
			MissedIncrement = missed,
			SkippedIncrement = skipped,
			LastError = null,
		};
	}

	/// <summary>Takes the due times that have come off the schedule.</summary>
	/// <param name="schedule">The claimed schedule.</param>
	/// <param name="now">The time of the claim.</param>
	/// <param name="limit">The most due times to take.</param>
	/// <param name="occurrences">Where the due times come from.</param>
	/// <param name="missed">How many due times older than the catch-up window were counted.</param>
	/// <param name="next">The first due time left on the schedule, or <see langword="null"/> when there is none.</param>
	/// <returns>The due times inside the catch-up window, oldest first.</returns>
	private static List<DateTime> TakeDueTimes(
		WorkflowSchedule schedule,
		DateTime now,
		int limit,
		Func<WorkflowScheduleDefinition, DateTime, DateTime, bool, IEnumerable<DateTime>> occurrences,
		out long missed,
		out DateTime? next)
	{
		missed = 0;
		next = schedule.NextDueAt;
		List<DateTime> taken = [];
		if (next is not { } first || first > now)
		{
			return taken;
		}

		WorkflowScheduleDefinition definition = schedule.Definition;
		DateTime anchor = IntervalAnchor(schedule, definition);
		DateTime oldest = now - definition.CatchUpWindow;
		DateTime from = first;
		if (first < oldest)
		{
			from = oldest;
			foreach (DateTime occurrence in occurrences(definition, anchor, first, true))
			{
				// Past the limit the rest of the gap is left uncounted: the walk goes on from the start of the window.
				if (occurrence >= oldest || ++missed == WorkflowScheduleLimits.MAX_MISSED_PER_ROUND)
				{
					break;
				}
			}
		}

		next = null;
		foreach (DateTime occurrence in occurrences(definition, anchor, from, true))
		{
			if (occurrence > now || taken.Count == limit)
			{
				next = occurrence;
				break;
			}

			taken.Add(occurrence);
		}

		return taken;
	}

	/// <summary>Gets the creation time to compute the due times of a schedule with.</summary>
	/// <param name="schedule">The stored schedule.</param>
	/// <param name="definition">The definition to compute for, which an update may be about to store.</param>
	/// <returns>
	/// The creation time of the schedule, or for an interval without a start whose schedule has a next or a last due time,
	/// the time that puts the first due time on the grid of that one.
	/// </returns>
	/// <remarks>
	/// The time of creation that the store wrote is not the one the first due time was computed from, so the stored due
	/// times say where such an interval stands. The first due time is the earliest of the grid at least half an interval
	/// after the creation.
	/// </remarks>
	internal static DateTime IntervalAnchor(WorkflowSchedule schedule, WorkflowScheduleDefinition definition)
	{
		if (definition is not { Interval: { } interval, StartAt: null } || (schedule.NextDueAt ?? schedule.LastDueAt) is not { } due)
		{
			return schedule.CreatedAt;
		}

		long steps = Math.Max(0, (due - (schedule.CreatedAt + (interval / 2))).Ticks / interval.Ticks);
		return due - TimeSpan.FromTicks((steps + 1) * interval.Ticks);
	}

	/// <summary>Builds the request of one start of a schedule.</summary>
	/// <param name="definition">The definition of the schedule, which has been validated.</param>
	/// <param name="instanceId">The instance id of the start.</param>
	/// <param name="dueAt">The time the start is for, in UTC.</param>
	/// <param name="createdAt">The creation time of the execution, in UTC.</param>
	/// <returns>The create request, which replaces no existing instance.</returns>
	internal static CreateWorkflowRequest CreateStart(WorkflowScheduleDefinition definition, string instanceId, DateTime dueAt, DateTime createdAt)
	{
		Dictionary<string, string> tags = new(definition.Tags ?? new Dictionary<string, string>(), StringComparer.Ordinal)
		{
			[WorkflowScheduleTags.SCHEDULE_ID] = definition.Id,
			[WorkflowScheduleTags.SCHEDULE_DUE] = dueAt.ToString(DUE_TAG_FORMAT, CultureInfo.InvariantCulture),
		};

		WorkflowInstanceId instance = new() { InstanceId = instanceId, ExecutionId = Guid.NewGuid().ToString("N") };

		return WorkflowStartRequestFactory.Create(
			instance,
			definition.WorkflowName,
			definition.WorkflowVersion,
			definition.Input,
			new StartWorkflowOptions { Tags = tags, IsHidden = definition.IsHidden },
			createdAt,
			traceParent: null,
			traceState: null);
	}

	// The message of a terminate through the client, stamped with the time of the claim instead of the clock.
	private static WorkflowOutboundMessage Terminate(string instanceId, string scheduleId, DateTime now)
	{
		ExecutionTerminatedRecord terminated = new() { EventId = -1, Input = $"Terminated because schedule '{scheduleId}' started a new run.", Timestamp = now };

		return new WorkflowOutboundMessage
		{
			TargetInstanceId = instanceId,
			Payload = WorkflowClient.Envelope(terminated, new WorkflowInstanceId { InstanceId = instanceId }),
			RevivesTerminalInstance = WorkflowStoreBinding.RevivesTerminalInstance(terminated),
			RevivesForRerun = WorkflowStoreBinding.RevivesForRerun(terminated),
		};
	}
}
