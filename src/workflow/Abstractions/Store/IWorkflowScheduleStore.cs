// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Schedules;

namespace GoldBull.Workflow.Store;

/// <summary>
/// Keeps the schedules of a task hub and starts their instances.
/// </summary>
/// <remarks>
/// <para>
/// An optional facet, like <see cref="IWorkflowApprovalStore"/>: a caller asks a store for it with <c>is</c>, and a
/// provider without it runs workflows exactly as one with it.
/// </para>
/// <para>
/// <strong>Hub scope.</strong> Every member reads and writes the schedules and instances of the store's own task hub
/// only. The same schedule id may exist in two hubs. Deleting a hub removes its schedules.
/// </para>
/// <para>
/// <strong>Lease and fence.</strong> A claim leases one schedule to one scheduler for a time, and its token fences the
/// completion of the round. The token stops holding when the lease ends and another claim is made, and when the schedule
/// is updated, paused, resumed or deleted.
/// </para>
/// <para>
/// <strong>Expected revision.</strong> A change or a start that a caller decided on from a schedule it read can name the
/// revision it read. At another revision nothing is changed and nothing is started, so that what was decided about one
/// definition is never applied to another. This holds across a delete too: a new schedule's revision is above that of
/// every schedule deleted from the hub, by itself or with the hub, so a revision read from a deleted schedule is stale
/// for a later one of the same id. A provider keeps that bound for as long as it keeps schedules.
/// </para>
/// <para>
/// <strong>A round is atomic.</strong> <see cref="CompleteScheduleRoundAsync"/> creates the instances, queues the
/// terminations and advances the schedule together, or does none of it. The terminations of a round make room for its new
/// instances, so they are queued only when at least one start of the round is
/// <see cref="WorkflowScheduleStartStatus.Created"/>; a round whose starts all exist already, whose ids others hold, or
/// that has no start ends nothing.
/// </para>
/// <para>
/// <strong>A duplicate start counts as started.</strong> An instance id is derived from what is being started, so a
/// repeated start meets the instance that the first one created. The store counts it as
/// <see cref="WorkflowScheduleStartStatus.AlreadyStarted"/> only when that instance belongs to the schedule: the name of
/// its current execution equals the name of the request, and its <see cref="WorkflowScheduleTags.SCHEDULE_ID"/> tag
/// equals the schedule id. Any other instance under that id is left as it is, and the start is
/// <see cref="WorkflowScheduleStartStatus.TakenByAnother"/>. A start request replaces no existing instance, so its
/// <see cref="CreateWorkflowRequest.DedupeStatuses"/> is empty. All of this holds while the instance exists.
/// </para>
/// <para>
/// <strong>Who changed it, and what went wrong.</strong> <see cref="WorkflowSchedule.UpdatedAt"/> and
/// <see cref="WorkflowSchedule.UpdatedBy"/> move only with the revision: an update, a pause and a resume set them, while
/// a claim, a completed round and a scheduled start leave them. <see cref="WorkflowSchedule.LastError"/> is the other way
/// round: only a completed round replaces or clears it, and an update, a pause and a resume keep it.
/// </para>
/// <para>
/// The store checks no definition: <see cref="WorkflowScheduleDefinition"/> says who does. The times it is given are UTC,
/// and due times are compared with the store's own clock.
/// </para>
/// </remarks>
public interface IWorkflowScheduleStore
{
	/// <summary>
	/// Stores a new schedule. Its revision is 1 in a hub from which no schedule has been deleted, and otherwise above that
	/// of every deleted one.
	/// </summary>
	/// <param name="definition">What the schedule starts and when.</param>
	/// <param name="nextDueAt">The first due time, which is also when the schedule can first be claimed, or <see langword="null"/> when nothing is ever due.</param>
	/// <param name="actor">Who creates it, or <see langword="null"/> when nobody is named.</param>
	/// <param name="cancellationToken">A token to observe while storing.</param>
	/// <returns>A task completing with the stored schedule.</returns>
	/// <exception cref="Exceptions.WorkflowScheduleAlreadyExistsException">The hub already has a schedule with this id.</exception>
	/// <exception cref="Exceptions.WorkflowScheduleLimitExceededException">
	/// The hub already holds <see cref="WorkflowScheduleLimits.MAX_SCHEDULES_PER_HUB"/> schedules. A provider may let
	/// concurrent creates pass the limit by a few.
	/// </exception>
	/// <exception cref="Exceptions.WorkflowStoreException">The underlying store call failed.</exception>
	Task<WorkflowSchedule> CreateScheduleAsync(WorkflowScheduleDefinition definition, DateTime? nextDueAt, string? actor, CancellationToken cancellationToken = default);

	/// <summary>Reads one schedule.</summary>
	/// <param name="scheduleId">The id of the schedule.</param>
	/// <param name="cancellationToken">A token to observe while reading.</param>
	/// <returns>A task completing with the schedule, or with <see langword="null"/> when the hub has none with this id.</returns>
	/// <exception cref="Exceptions.WorkflowStoreException">The underlying store call failed.</exception>
	Task<WorkflowSchedule?> GetScheduleAsync(string scheduleId, CancellationToken cancellationToken = default);

	/// <summary>Lists the schedules of the hub that pass the filters, ordered by id.</summary>
	/// <param name="query">The filters and the page.</param>
	/// <param name="cancellationToken">A token to observe while reading.</param>
	/// <returns>A task completing with one page of schedules.</returns>
	/// <exception cref="Exceptions.WorkflowStoreException">The underlying store call failed.</exception>
	Task<WorkflowScheduleQueryResult> QuerySchedulesAsync(WorkflowScheduleQuery query, CancellationToken cancellationToken = default);

	/// <summary>Replaces the definition of a schedule and raises its revision, which ends a lease on it.</summary>
	/// <param name="definition">The new definition; its id names the schedule.</param>
	/// <param name="expectedRevision">The revision the caller read.</param>
	/// <param name="nextDueAt">The next due time under the new definition, or <see langword="null"/> when nothing is due.</param>
	/// <param name="actor">Who changes it, or <see langword="null"/> when nobody is named.</param>
	/// <param name="cancellationToken">A token to observe while storing.</param>
	/// <returns>A task completing with the changed schedule, or with <see langword="null"/> when the hub has none with this id.</returns>
	/// <remarks>
	/// The update clears a buffered due time. A paused schedule stays paused and gets no next due time, whatever
	/// <paramref name="nextDueAt"/> says. The recent instance ids and the counts are kept.
	/// </remarks>
	/// <exception cref="Exceptions.WorkflowScheduleRevisionConflictException">The schedule is at another revision; nothing is changed.</exception>
	/// <exception cref="Exceptions.WorkflowStoreException">The underlying store call failed.</exception>
	Task<WorkflowSchedule?> UpdateScheduleAsync(WorkflowScheduleDefinition definition, long expectedRevision, DateTime? nextDueAt, string? actor, CancellationToken cancellationToken = default);

	/// <summary>Pauses or resumes a schedule and raises its revision, which ends a lease on it.</summary>
	/// <param name="scheduleId">The id of the schedule.</param>
	/// <param name="paused"><see langword="true"/> to pause, <see langword="false"/> to resume.</param>
	/// <param name="nextDueAt">On a resume, the next due time counted from now. A pause ignores it.</param>
	/// <param name="expectedRevision">
	/// The revision the caller read, or <see langword="null"/> to take the schedule as it is. A resume names it, because
	/// its next due time was computed from the definition of that revision; a pause needs none.
	/// </param>
	/// <param name="actor">Who changes it, or <see langword="null"/> when nobody is named.</param>
	/// <param name="cancellationToken">A token to observe while storing.</param>
	/// <returns>A task completing with the changed schedule, or with <see langword="null"/> when the hub has none with this id.</returns>
	/// <remarks>A pause clears the next due time and a buffered one. Nothing that fell due during a pause is caught up.</remarks>
	/// <exception cref="Exceptions.WorkflowScheduleRevisionConflictException">The schedule is at another revision than <paramref name="expectedRevision"/>; nothing is changed.</exception>
	/// <exception cref="Exceptions.WorkflowStoreException">The underlying store call failed.</exception>
	Task<WorkflowSchedule?> SetSchedulePausedAsync(string scheduleId, bool paused, DateTime? nextDueAt, long? expectedRevision, string? actor, CancellationToken cancellationToken = default);

	/// <summary>Deletes a schedule. The instances it started are left alone.</summary>
	/// <param name="scheduleId">The id of the schedule.</param>
	/// <param name="expectedRevision">The revision the caller read, or <see langword="null"/> to take the schedule as it is.</param>
	/// <param name="cancellationToken">A token to observe while deleting.</param>
	/// <returns>A task completing with <see langword="true"/> when the schedule was deleted, or with <see langword="false"/> when the hub has none with this id.</returns>
	/// <exception cref="Exceptions.WorkflowScheduleRevisionConflictException">The schedule is at another revision than <paramref name="expectedRevision"/>; it is not deleted.</exception>
	/// <exception cref="Exceptions.WorkflowStoreException">The underlying store call failed.</exception>
	Task<bool> DeleteScheduleAsync(string scheduleId, long? expectedRevision, CancellationToken cancellationToken = default);

	/// <summary>Leases one schedule that can be acted on now, when there is one.</summary>
	/// <param name="leaseDuration">How long the schedule is not handed to another claim.</param>
	/// <param name="cancellationToken">A token to observe while claiming.</param>
	/// <returns>A task completing with the claim, or with <see langword="null"/> when no schedule is due.</returns>
	/// <remarks>
	/// A schedule is due when the time set for its next action is not after the store's clock. A paused schedule and one
	/// with a live lease are never claimed. A schedule whose round is not completed is claimed again after the lease.
	/// </remarks>
	/// <exception cref="Exceptions.WorkflowStoreException">The underlying store call failed.</exception>
	Task<WorkflowScheduleClaim?> TryClaimDueScheduleAsync(TimeSpan leaseDuration, CancellationToken cancellationToken = default);

	/// <summary>Applies a round to a claimed schedule and ends the lease, all in one transaction.</summary>
	/// <param name="round">What the round starts, terminates and changes.</param>
	/// <param name="cancellationToken">A token to observe while completing.</param>
	/// <returns>
	/// A task completing, when the round was applied, with what became of each of
	/// <see cref="WorkflowScheduleRound.Starts"/>, keyed by its instance id and empty for a round without one, or with
	/// <see langword="null"/> when the token no longer holds, in which case nothing is changed.
	/// </returns>
	/// <remarks>
	/// The ids of the starts that are <see cref="WorkflowScheduleStartStatus.Created"/> or
	/// <see cref="WorkflowScheduleStartStatus.AlreadyStarted"/> are added to the recent instance ids. When those are more
	/// than <see cref="WorkflowScheduleLimits.MAX_RECENT_INSTANCE_IDS"/>, the ids of finished or purged instances leave
	/// first, oldest first, and a running one leaves only when all of them run. A start that is
	/// <see cref="WorkflowScheduleStartStatus.TakenByAnother"/> is not added, and the store sets
	/// <see cref="WorkflowSchedule.LastError"/> to say so in place of <see cref="WorkflowScheduleRound.LastError"/>; the
	/// rest of the round is applied. The revision does not change.
	/// </remarks>
	/// <exception cref="Exceptions.WorkflowStoreException">The underlying store call failed.</exception>
	Task<IReadOnlyDictionary<string, WorkflowScheduleStartStatus>?> CompleteScheduleRoundAsync(WorkflowScheduleRound round, CancellationToken cancellationToken = default);

	/// <summary>Starts instances for a schedule outside a round, as a manual start and a backfill do.</summary>
	/// <param name="scheduleId">The id of the schedule the starts are for.</param>
	/// <param name="expectedRevision">The revision of the definition the requests were built from.</param>
	/// <param name="requests">The instances to create, each with another instance id.</param>
	/// <param name="cancellationToken">A token to observe while starting.</param>
	/// <returns>
	/// A task completing with what became of each request, keyed by its instance id, or with <see langword="null"/> when
	/// the hub has no schedule with this id, in which case nothing is started.
	/// </returns>
	/// <remarks>
	/// The call starts whether the schedule is paused or not, and changes nothing of it: nothing is added to its recent
	/// instance ids. No update, pause, resume or delete of the schedule takes effect between the check of the revision and
	/// the creation of the instances.
	/// </remarks>
	/// <exception cref="Exceptions.WorkflowScheduleRevisionConflictException">The schedule is at another revision; nothing is started.</exception>
	/// <exception cref="Exceptions.WorkflowStoreException">The underlying store call failed.</exception>
	Task<IReadOnlyDictionary<string, WorkflowScheduleStartStatus>?> StartScheduledAsync(string scheduleId, long expectedRevision, IReadOnlyList<CreateWorkflowRequest> requests, CancellationToken cancellationToken = default);
}
