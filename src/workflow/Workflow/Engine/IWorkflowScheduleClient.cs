// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Schedules;

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Manages the schedules of a task hub.
/// </summary>
/// <remarks>
/// <para>
/// Every member that reads or changes a stored schedule needs a store that implements <see cref="IWorkflowScheduleStore"/>.
/// The hosted scheduler, not this client, starts the instances of the due times; the client starts instances only for a
/// trigger and a backfill.
/// </para>
/// <para>
/// <strong>Clocks.</strong> Create, update and resume compute the next due time from the clock of the client's host, and
/// the store claims schedules by its own clock, so keep the two synchronized. When the client is ahead, a due time that
/// falls into the difference is left out: it is neither started nor counted. When it is behind, the computed time can
/// already be past for the store, which then acts on it at once, or counts it as missed when it is older than the
/// catch-up window. The range of a backfill and the due tag of a trigger follow the client's clock too.
/// </para>
/// <para>
/// An interval without a start is counted from the next due time of the schedule, or from the last one when there is no
/// next one, as for a paused or ended schedule. Only a schedule with neither is counted from its creation.
/// </para>
/// <para>
/// <strong>Expected revision.</strong> A caller that decided from a schedule it read, for example whether it may act on
/// the workflow the schedule starts, names the revision it read. When the schedule is at another revision the call throws
/// <see cref="Store.Exceptions.WorkflowScheduleRevisionConflictException"/> and changes and starts nothing. A revision
/// read from a schedule that has been deleted since is stale for a new one of the same id.
/// </para>
/// </remarks>
public interface IWorkflowScheduleClient
{
	/// <summary>Creates a schedule.</summary>
	/// <param name="definition">What the schedule starts and when.</param>
	/// <param name="actor">Who creates it, or <see langword="null"/> when nobody is named.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the stored schedule.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="definition"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// The definition breaks a rule, or names <c>Workflow/EntityCall</c> or <c>Workflow/EventRelay</c>, which no schedule may
	/// start. Nothing is stored.
	/// </exception>
	/// <exception cref="Store.Exceptions.WorkflowScheduleAlreadyExistsException">The hub already has a schedule with this id.</exception>
	/// <exception cref="Store.Exceptions.WorkflowScheduleLimitExceededException">The hub holds as many schedules as it may.</exception>
	/// <exception cref="Store.Exceptions.WorkflowStoreConfigurationException">The store keeps no schedules.</exception>
	Task<WorkflowSchedule> CreateScheduleAsync(WorkflowScheduleDefinition definition, string? actor = null, CancellationToken cancellationToken = default);

	/// <summary>Reads a schedule.</summary>
	/// <param name="scheduleId">The id of the schedule.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the schedule, or <see langword="null"/> when the hub has none with this id.</returns>
	/// <exception cref="ArgumentException"><paramref name="scheduleId"/> is <see langword="null"/>, empty, or white space.</exception>
	/// <exception cref="Store.Exceptions.WorkflowStoreConfigurationException">The store keeps no schedules.</exception>
	Task<WorkflowSchedule?> GetScheduleAsync(string scheduleId, CancellationToken cancellationToken = default);

	/// <summary>Lists the schedules of the hub.</summary>
	/// <param name="query">The filters and the page.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns one page of schedules, ordered by id.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="query"/> is <see langword="null"/>.</exception>
	/// <exception cref="Store.Exceptions.WorkflowStoreConfigurationException">The store keeps no schedules.</exception>
	Task<WorkflowScheduleQueryResult> QuerySchedulesAsync(WorkflowScheduleQuery query, CancellationToken cancellationToken = default);

	/// <summary>Replaces the definition of a schedule.</summary>
	/// <param name="definition">The new definition; its id names the schedule.</param>
	/// <param name="expectedRevision">The revision the caller read.</param>
	/// <param name="actor">Who changes it, or <see langword="null"/> when nobody is named.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the changed schedule, or <see langword="null"/> when the hub has none with this id.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="definition"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// The definition breaks a rule, or names <c>Workflow/EntityCall</c> or <c>Workflow/EventRelay</c>, which no schedule may
	/// start. Nothing is changed.
	/// </exception>
	/// <exception cref="Store.Exceptions.WorkflowScheduleRevisionConflictException">The schedule is at another revision; nothing is changed.</exception>
	/// <exception cref="Store.Exceptions.WorkflowStoreConfigurationException">The store keeps no schedules.</exception>
	/// <remarks>The next due time is computed from now, so nothing that was due before the change is started.</remarks>
	Task<WorkflowSchedule?> UpdateScheduleAsync(WorkflowScheduleDefinition definition, long expectedRevision, string? actor = null, CancellationToken cancellationToken = default);

	/// <summary>Deletes a schedule. The instances it started are left alone.</summary>
	/// <param name="scheduleId">The id of the schedule.</param>
	/// <param name="expectedRevision">The revision the caller read, or <see langword="null"/> to take the schedule as it is.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns whether there was a schedule to delete.</returns>
	/// <exception cref="ArgumentException"><paramref name="scheduleId"/> is <see langword="null"/>, empty, or white space.</exception>
	/// <exception cref="Store.Exceptions.WorkflowScheduleRevisionConflictException">The schedule is at another revision than <paramref name="expectedRevision"/>; it is not deleted.</exception>
	/// <exception cref="Store.Exceptions.WorkflowStoreConfigurationException">The store keeps no schedules.</exception>
	Task<bool> DeleteScheduleAsync(string scheduleId, long? expectedRevision = null, CancellationToken cancellationToken = default);

	/// <summary>Pauses a schedule, so that nothing is due until it is resumed.</summary>
	/// <param name="scheduleId">The id of the schedule.</param>
	/// <param name="actor">Who pauses it, or <see langword="null"/> when nobody is named.</param>
	/// <param name="expectedRevision">The revision the caller read, or <see langword="null"/> to take the schedule as it is.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the paused schedule, or <see langword="null"/> when the hub has none with this id.</returns>
	/// <exception cref="ArgumentException"><paramref name="scheduleId"/> is <see langword="null"/>, empty, or white space.</exception>
	/// <exception cref="Store.Exceptions.WorkflowScheduleRevisionConflictException">The schedule is at another revision than <paramref name="expectedRevision"/>; it is not paused.</exception>
	/// <exception cref="Store.Exceptions.WorkflowStoreConfigurationException">The store keeps no schedules.</exception>
	Task<WorkflowSchedule?> PauseScheduleAsync(string scheduleId, string? actor = null, long? expectedRevision = null, CancellationToken cancellationToken = default);

	/// <summary>Resumes a paused schedule from now.</summary>
	/// <param name="scheduleId">The id of the schedule.</param>
	/// <param name="actor">Who resumes it, or <see langword="null"/> when nobody is named.</param>
	/// <param name="expectedRevision">The revision the caller read, or <see langword="null"/> to take the schedule as it is.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the schedule, or <see langword="null"/> when the hub has none with this id.</returns>
	/// <exception cref="ArgumentException"><paramref name="scheduleId"/> is <see langword="null"/>, empty, or white space.</exception>
	/// <exception cref="Store.Exceptions.WorkflowScheduleRevisionConflictException">
	/// The schedule is at another revision than <paramref name="expectedRevision"/>, or, without one, it was changed twice
	/// while it was being resumed. It is left as the last change made it.
	/// </exception>
	/// <exception cref="Store.Exceptions.WorkflowStoreConfigurationException">The store keeps no schedules.</exception>
	/// <remarks>
	/// Nothing that fell due during the pause is started. A schedule that is not paused is returned as it is. The next due
	/// time is computed from the definition the resume applies to: without an expected revision, a change made meanwhile is
	/// read and the resume tried once more.
	/// </remarks>
	Task<WorkflowSchedule?> ResumeScheduleAsync(string scheduleId, string? actor = null, long? expectedRevision = null, CancellationToken cancellationToken = default);

	/// <summary>Starts an instance of a schedule now, whatever its overlap policy and whether or not it is paused.</summary>
	/// <param name="scheduleId">The id of the schedule.</param>
	/// <param name="requestId">
	/// An id of the request, so that a repeat of it starts nothing while the instance exists, or <see langword="null"/> for a
	/// new one.
	/// </param>
	/// <param name="expectedRevision">The revision the caller read, or <see langword="null"/> to take the schedule as it is.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns what became of the start, or <see langword="null"/> when the hub has no schedule with this id.</returns>
	/// <exception cref="ArgumentException">
	/// <paramref name="scheduleId"/> is <see langword="null"/>, empty, or white space, or <paramref name="requestId"/> is not a
	/// request id as <see cref="WorkflowScheduleInstanceId.ForRequest"/> describes it.
	/// </exception>
	/// <exception cref="Store.Exceptions.WorkflowScheduleRevisionConflictException">
	/// The schedule is at another revision than <paramref name="expectedRevision"/>, or, without one, it was changed twice
	/// while it was being triggered. Nothing is started.
	/// </exception>
	/// <exception cref="Store.Exceptions.WorkflowStoreConfigurationException">The store keeps no schedules.</exception>
	/// <remarks>
	/// The instance is started from the definition the schedule has at the time of the start: without an expected revision, a
	/// change made meanwhile is read and the start tried once more.
	/// </remarks>
	Task<WorkflowScheduleStartResult?> TriggerScheduleAsync(string scheduleId, string? requestId = null, long? expectedRevision = null, CancellationToken cancellationToken = default);

	/// <summary>Starts the due times of a past range, whatever the overlap policy and whether or not the schedule is paused.</summary>
	/// <param name="scheduleId">The id of the schedule.</param>
	/// <param name="fromUtc">The start of the range in UTC, included.</param>
	/// <param name="toUtc">The end of the range in UTC, included, and not after now.</param>
	/// <param name="expectedRevision">The revision the caller read, or <see langword="null"/> to take the schedule as it is.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the outcome for each due time, oldest first, or <see langword="null"/> when the hub has no schedule with this id.</returns>
	/// <exception cref="ArgumentException">
	/// <paramref name="scheduleId"/> is <see langword="null"/>, empty, or white space; a time is a local time; the end is
	/// before the start or after now; or the range holds more than
	/// <see cref="WorkflowScheduleLimits.MAX_BACKFILL_OCCURRENCES"/> due times. Nothing is started.
	/// </exception>
	/// <exception cref="Store.Exceptions.WorkflowScheduleRevisionConflictException">
	/// The schedule is at another revision than <paramref name="expectedRevision"/>, or, without one, it was changed twice
	/// while it was being backfilled. Nothing is started.
	/// </exception>
	/// <exception cref="Store.Exceptions.WorkflowStoreConfigurationException">The store keeps no schedules.</exception>
	/// <remarks>
	/// The instance ids are those of the scheduled starts, so a due time whose instance exists starts nothing. The started ids
	/// are not added to the recent instance ids, so the overlap policy does not see them. The due times and the instances come
	/// from the definition the schedule has at the time of the start: without an expected revision, a change made meanwhile
	/// is read and the backfill tried once more.
	/// </remarks>
	Task<IReadOnlyList<WorkflowScheduleStartResult>?> BackfillScheduleAsync(string scheduleId, DateTime fromUtc, DateTime toUtc, long? expectedRevision = null, CancellationToken cancellationToken = default);

	/// <summary>Gets the next due times of a stored schedule.</summary>
	/// <param name="scheduleId">The id of the schedule.</param>
	/// <param name="count">How many due times to return, from 1 to <see cref="WorkflowScheduleLimits.MAX_BACKFILL_OCCURRENCES"/>.</param>
	/// <param name="expectedRevision">The revision the caller read, or <see langword="null"/> to take the schedule as it is.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> that returns the due times after now in UTC, fewer than asked for when the schedule ends,
	/// or <see langword="null"/> when the hub has no schedule with this id.
	/// </returns>
	/// <exception cref="ArgumentException"><paramref name="scheduleId"/> is <see langword="null"/>, empty, or white space.</exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="count"/> is out of range.</exception>
	/// <exception cref="Store.Exceptions.WorkflowScheduleRevisionConflictException">The schedule is at another revision than <paramref name="expectedRevision"/>.</exception>
	/// <exception cref="Store.Exceptions.WorkflowStoreConfigurationException">The store keeps no schedules.</exception>
	/// <remarks>A paused schedule gets the times it would have from now.</remarks>
	Task<IReadOnlyList<DateTime>?> PreviewScheduleAsync(string scheduleId, int count, long? expectedRevision = null, CancellationToken cancellationToken = default);

	/// <summary>Gets the due times a definition would have if it were created now.</summary>
	/// <param name="definition">The definition, which does not have to be stored.</param>
	/// <param name="count">How many due times to return, from 1 to <see cref="WorkflowScheduleLimits.MAX_BACKFILL_OCCURRENCES"/>.</param>
	/// <returns>The due times after now in UTC, fewer than asked for when the schedule ends.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="definition"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The definition breaks a rule.</exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="count"/> is out of range.</exception>
	IReadOnlyList<DateTime> PreviewSchedule(WorkflowScheduleDefinition definition, int count);
}
