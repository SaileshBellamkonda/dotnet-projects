// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Store.Internal;

namespace GoldBull.Workflow.Store;

/// <content>Whether the store has work, and when work comes due next.</content>
internal sealed partial class InMemoryWorkflowStore
{
	private volatile bool _schedulesHeld;

	/// <summary>Gets or sets a value indicating whether no due schedule can be claimed, so that none fires.</summary>
	/// <value><see langword="true"/> while a caller keeps a scheduler from claiming; the default is <see langword="false"/>.</value>
	internal bool SchedulesHeld
	{
		get => _schedulesHeld;
		set => _schedulesHeld = value;
	}

	/// <summary>Reads in one step whether the hub has work now, and when work comes due next.</summary>
	/// <param name="includeSchedules">
	/// Whether schedules count: a scheduler is there and may start what is due. A due schedule that nobody claims would
	/// read as busy for ever.
	/// </param>
	/// <param name="includeApprovalNotices">
	/// Whether approval notices count: a gate is there to deliver them. A notice that nobody claims would read as busy for
	/// ever.
	/// </param>
	/// <param name="includeEntities">
	/// Whether entities count: a worker registers one, so entity work is claimed. A worker without entities starts no
	/// entity dispatcher, and their messages would read as busy for ever.
	/// </param>
	/// <returns>The work of the hub at the time of the store.</returns>
	internal InMemoryStoreActivity ReadActivity(bool includeSchedules, bool includeApprovalNotices, bool includeEntities)
	{
		lock (_database.Gate)
		{
			InMemoryHub hub = _database.GetHub(HubName);
			DateTime now = _timeProvider.GetUtcNow().UtcDateTime;
			InMemoryInstance[] instances = [.. hub.Instances.Values.Where(instance => includeEntities || !instance.IsEntity)];

			// A lease, or the hold an abandon leaves, ends in the future. An abandoned approval notice has no lease but
			// a later time, so any notice left is work: a claim takes it now, or once that time has passed.
			bool isBusy = (includeApprovalNotices && hub.ApprovalNotices.Count > 0)
				|| instances.Any(instance => instance.LockedUntil > now || IsClaimable(instance, now))
				|| hub.StepMessages.Values.Any(step => step.LockedUntil > now || IsClaimable(step, now))
				|| hub.Rates.Values.Any(rate => rate.WakeAt <= now)
				|| (includeSchedules && hub.Schedules.Values.Any(schedule => schedule.LockedUntil > now || IsClaimable(schedule, now)));

			DateTime? nextDueAt = instances
				.Where(instance => !(instance.LockedUntil > now))
				.Select(instance => instance.VisibleAt)
				.Concat(hub.StepMessages.Values.Where(step => !step.IsWaiting && !(step.LockedUntil > now)).Select(step => (DateTime?)step.VisibleAt))
				.Concat(hub.Rates.Values.Select(rate => rate.WakeAt))
				.Where(dueAt => dueAt > now)
				.Min();

			DateTime? nextScheduleAt = includeSchedules
				? hub.Schedules.Values
					.Where(schedule => !schedule.State.Paused && !(schedule.LockedUntil > now) && schedule.NextActionAt > now)
					.Min(schedule => schedule.NextActionAt)
				: null;

			return new InMemoryStoreActivity(isBusy, nextDueAt, nextScheduleAt);
		}
	}
}
