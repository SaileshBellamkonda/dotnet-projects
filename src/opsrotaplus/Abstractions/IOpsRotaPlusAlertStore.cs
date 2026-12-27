// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus;

/// <summary>
/// Keeps alerts, their history, their notifications and what each escalation run has done.
/// </summary>
/// <remarks>
/// <para>
/// The store is the only truth about an alert. Every member is safe to call from several processes at once, and each
/// change of status, run number or assignee is one atomic step that checks its condition and writes together.
/// </para>
/// <para>
/// Callers repeat a member after a failure, so each member says what a second call does. A failure of the store is an
/// exception, never a <see langword="null"/> or <see langword="false"/> answer.
/// </para>
/// </remarks>
public interface IOpsRotaPlusAlertStore
{
	/// <summary>
	/// Opens an alert, or answers the unresolved alert that already has the dedup key.
	/// </summary>
	/// <param name="request">The report.</param>
	/// <param name="defaultSeverity">The severity of a new alert when the report names none.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the alert and what the report did.</returns>
	/// <exception cref="ArgumentException">Thrown when the dedup key is empty or longer than the store accepts.</exception>
	/// <remarks>
	/// A dedup key is unique among unresolved alerts, whatever their group. Of concurrent calls with one new key, one
	/// opens the alert, with status <see cref="AlertStatus.Open"/> and run number 1, and the others get the same alert.
	/// An existing alert keeps its group, data, ticket reference, status and run number. Its severity rises when the
	/// report names a higher one; it never falls, and a report that names none leaves it.
	/// </remarks>
	Task<AlertOpenResult> CreateOrGetAsync(AlertOpenRequest request, AlertSeverity defaultSeverity, CancellationToken cancellationToken = default);

	/// <summary>
	/// Gets an alert.
	/// </summary>
	/// <param name="alertId">The <see cref="Alert.Id"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the alert, or <see langword="null"/> when there is none.</returns>
	Task<Alert?> GetAsync(Guid alertId, CancellationToken cancellationToken = default);

	/// <summary>
	/// Acknowledges an alert.
	/// </summary>
	/// <param name="alertId">The <see cref="Alert.Id"/>.</param>
	/// <param name="actor">Who does it.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the status the alert had before the call, or <see langword="null"/> when there is no alert.</returns>
	/// <remarks>
	/// An <see cref="AlertStatus.Open"/> or <see cref="AlertStatus.Unacknowledged"/> alert becomes
	/// <see cref="AlertStatus.Acknowledged"/> and keeps the actor and time. Any other alert stays as it is, so a second
	/// call keeps the first actor. The answered status is the one the same atomic step saw, so of concurrent calls only
	/// one sees <see cref="AlertStatus.Open"/> or <see cref="AlertStatus.Unacknowledged"/>. The run number stays.
	/// </remarks>
	Task<AlertStatus?> AcknowledgeAsync(Guid alertId, AlertActor actor, CancellationToken cancellationToken = default);

	/// <summary>
	/// Resolves an alert.
	/// </summary>
	/// <param name="alertId">The <see cref="Alert.Id"/>.</param>
	/// <param name="actor">Who does it.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the status the alert had before the call, or <see langword="null"/> when there is no alert.</returns>
	/// <remarks>
	/// Every unresolved alert becomes <see cref="AlertStatus.Resolved"/> and keeps the actor and time. A resolved alert
	/// stays as it is. From then on the dedup key opens a new alert.
	/// </remarks>
	Task<AlertStatus?> ResolveAsync(Guid alertId, AlertActor actor, CancellationToken cancellationToken = default);

	/// <summary>
	/// Marks an alert unacknowledged when its escalation run ends without an acknowledgement.
	/// </summary>
	/// <param name="alertId">The <see cref="Alert.Id"/>.</param>
	/// <param name="runNumber">The run that ends.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the alert as it is after the call, or <see langword="null"/> when there is none.</returns>
	/// <remarks>
	/// Only an <see cref="AlertStatus.Open"/> alert whose run number is <paramref name="runNumber"/> changes. An
	/// acknowledged or resolved alert is never marked, and a stale run number changes nothing.
	/// </remarks>
	Task<Alert?> MarkUnacknowledgedAsync(Guid alertId, int runNumber, CancellationToken cancellationToken = default);

	/// <summary>
	/// Starts a new escalation run of an unresolved alert by raising its run number.
	/// </summary>
	/// <param name="alertId">The <see cref="Alert.Id"/>.</param>
	/// <param name="expectedRunNumber">The run number the caller read.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the new run number, or <see langword="null"/> when the alert is unknown or resolved or holds another number.</returns>
	/// <remarks>
	/// This is a compare and set: of concurrent calls with one expected number only one gets a new number. An
	/// <see cref="AlertStatus.Unacknowledged"/> alert becomes <see cref="AlertStatus.Open"/>; an open or acknowledged one
	/// keeps its status.
	/// </remarks>
	Task<int?> StartNewRunAsync(Guid alertId, int expectedRunNumber, CancellationToken cancellationToken = default);

	/// <summary>
	/// Moves an unresolved alert to another assignment group and starts a new run.
	/// </summary>
	/// <param name="alertId">The <see cref="Alert.Id"/>.</param>
	/// <param name="assignmentGroupId">The <see cref="AssignmentGroup.Id"/>.</param>
	/// <param name="expectedRunNumber">The run number the caller read.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the new run number, or <see langword="null"/> when the alert is unknown or resolved or holds another number.</returns>
	/// <remarks>
	/// In one compare and set the alert gets the group, the next run number and the status <see cref="AlertStatus.Open"/>,
	/// and loses its acknowledgement and assignee. The group may be the one it already has.
	/// </remarks>
	Task<int?> ReassignAsync(Guid alertId, Guid assignmentGroupId, int expectedRunNumber, CancellationToken cancellationToken = default);

	/// <summary>
	/// Links a ticket to an unresolved alert.
	/// </summary>
	/// <param name="alertId">The <see cref="Alert.Id"/>.</param>
	/// <param name="ticketReference">The reference of the ticket, which replaces an earlier one.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns <see langword="true"/> when the alert holds the reference, or <see langword="false"/> when it is unknown or resolved.</returns>
	/// <remarks>
	/// Setting the same reference again changes nothing and answers <see langword="true"/>.
	/// </remarks>
	Task<bool> SetTicketReferenceAsync(Guid alertId, string ticketReference, CancellationToken cancellationToken = default);

	/// <summary>
	/// Assigns the person on call of a group to an alert.
	/// </summary>
	/// <param name="alertId">The <see cref="Alert.Id"/>.</param>
	/// <param name="assignmentGroupId">The <see cref="AssignmentGroup.Id"/>.</param>
	/// <param name="runNumber">The run of the caller.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the <see cref="User.Id"/> assigned, or <see langword="null"/> when the alert is unknown or resolved or holds another run number or nobody is on shift.</returns>
	/// <remarks>
	/// The candidates are the active users on shift now at the highest priority tier of the group. An assignee who is
	/// still a candidate is kept, so a repeated call answers the same person. Otherwise the next candidate in turn is
	/// taken and the turn of the group moves on. Concurrent calls for different alerts get different people while there
	/// are at least as many candidates as calls. When nobody is on shift the assignee does not change. The run number is
	/// checked in the same atomic step, so a superseded run cannot set the assignee of the run that replaced it.
	/// </remarks>
	Task<Guid?> AssignOnCallAsync(Guid alertId, Guid assignmentGroupId, int runNumber, CancellationToken cancellationToken = default);

	/// <summary>
	/// Takes the next person on call of a group in turn, without an alert.
	/// </summary>
	/// <param name="assignmentGroupId">The <see cref="AssignmentGroup.Id"/>.</param>
	/// <param name="at">The time in UTC at which the person has to be on shift.</param>
	/// <param name="excludedUserIds">Users to pass over, or <see langword="null"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the <see cref="User.Id"/>, or <see langword="null"/> when nobody qualifies.</returns>
	/// <remarks>
	/// The candidates and the turn are those of <see cref="AssignOnCallAsync"/>, and each answer moves the turn on, so a
	/// repeated call can answer another person.
	/// </remarks>
	Task<Guid?> GetNextOnCallAsync(Guid assignmentGroupId, DateTime at, IReadOnlyCollection<Guid>? excludedUserIds = null, CancellationToken cancellationToken = default);

	/// <summary>
	/// Stores the deadline state of an alert.
	/// </summary>
	/// <param name="alertId">The <see cref="Alert.Id"/>.</param>
	/// <param name="runNumber">The run of the caller.</param>
	/// <param name="deadline">The whole state, which replaces the stored one.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns <see langword="true"/> when it was stored, or <see langword="false"/> when the alert is unknown or resolved or holds another run number.</returns>
	/// <remarks>
	/// Storing the same state again changes nothing. The marks <see cref="Alert.DeadlineWarnedFor"/> and
	/// <see cref="Alert.DeadlineBreachedFor"/> and the status stay.
	/// </remarks>
	Task<bool> SaveDeadlineAsync(Guid alertId, int runNumber, AlertDeadline deadline, CancellationToken cancellationToken = default);

	/// <summary>
	/// Marks the deadline warning as sent.
	/// </summary>
	/// <param name="alertId">The <see cref="Alert.Id"/>.</param>
	/// <param name="runNumber">The run of the caller.</param>
	/// <param name="deadline">The deadline that the mark is for.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns <see langword="true"/> when the alert holds the mark, or <see langword="false"/> when it is unknown or resolved or holds another run number.</returns>
	/// <remarks>
	/// Call this after the warning was sent. A second call changes nothing. The mark is one value: a later deadline
	/// replaces it, so a changed deadline is warned about again. Times are kept and compared to the microsecond.
	/// </remarks>
	Task<bool> MarkDeadlineWarnedAsync(Guid alertId, int runNumber, DateTime deadline, CancellationToken cancellationToken = default);

	/// <summary>
	/// Returns an acknowledged alert whose deadline passed to open, so that it is escalated again.
	/// </summary>
	/// <param name="alertId">The <see cref="Alert.Id"/>.</param>
	/// <param name="runNumber">The run of the caller.</param>
	/// <param name="deadline">The deadline that the mark is for.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns <see langword="true"/> when the alert is open and marked for this deadline, or <see langword="false"/> otherwise.</returns>
	/// <remarks>
	/// In one compare and set, an <see cref="AlertStatus.Acknowledged"/> alert with this run number whose
	/// <see cref="Alert.DeadlineBreachedFor"/> differs from <paramref name="deadline"/> becomes
	/// <see cref="AlertStatus.Open"/>, loses its acknowledgement and gets the mark. The run number and assignee stay.
	/// A repeated call answers <see langword="true"/> while the alert is still open. Once it was acknowledged again the
	/// call answers <see langword="false"/> and changes nothing, so one deadline value reopens an alert once. No member
	/// removes the mark. Times are kept and compared to the microsecond.
	/// </remarks>
	Task<bool> ReopenForDeadlineAsync(Guid alertId, int runNumber, DateTime deadline, CancellationToken cancellationToken = default);

	/// <summary>
	/// Claims a notification before it is sent.
	/// </summary>
	/// <param name="key">The notification.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns <see langword="true"/> when the caller has to send it, or <see langword="false"/> when it is already marked sent.</returns>
	/// <exception cref="ArgumentException">Thrown when the key does not name exactly one of a user and a group, or names an empty identifier.</exception>
	/// <remarks>
	/// The first claim records the notification as pending. A later claim of a pending one answers <see langword="true"/>
	/// again, because the earlier send may not have happened; concurrent claims can therefore both send. The key is all
	/// of its values, the whole occurrence and the recipient included, so a post to a group and a notification of a person
	/// are claimed apart.
	/// </remarks>
	Task<bool> ClaimNotificationAsync(AlertNotificationKey key, CancellationToken cancellationToken = default);

	/// <summary>
	/// Marks a claimed notification as sent.
	/// </summary>
	/// <param name="key">The notification.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that represents the asynchronous operation.</returns>
	/// <exception cref="ArgumentException">Thrown when the key does not name exactly one of a user and a group, or names an empty identifier.</exception>
	/// <exception cref="InvalidOperationException">Thrown when the notification was never claimed.</exception>
	/// <remarks>
	/// Call this only after the provider accepted the send. A second call changes nothing.
	/// </remarks>
	Task CompleteNotificationAsync(AlertNotificationKey key, CancellationToken cancellationToken = default);

	/// <summary>
	/// Gets the channels on which notifications of an alert to a person were marked sent.
	/// </summary>
	/// <param name="alertId">The <see cref="Alert.Id"/>.</param>
	/// <param name="userId">The <see cref="User.Id"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the channels, each once, over all runs of the alert; empty when there is none.</returns>
	/// <remarks>
	/// Only notifications of the person count. A post to a group does not, also when the person is a member of it, because
	/// it does not show that the person was reached.
	/// </remarks>
	Task<IReadOnlyList<NotificationType>> GetNotifiedChannelsAsync(Guid alertId, Guid userId, CancellationToken cancellationToken = default);

	/// <summary>
	/// Claims automation rules for a run, so that a rule runs once for an alert.
	/// </summary>
	/// <param name="alertId">The <see cref="Alert.Id"/>.</param>
	/// <param name="runNumber">The run that wants to start the rules.</param>
	/// <param name="ruleIds">The <see cref="AutomationRule.Id"/> of each matching rule.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the rules this run has to run, in the order given and each once.</returns>
	/// <remarks>
	/// A rule that nobody claimed is recorded with <paramref name="runNumber"/> and answered, but only while the alert
	/// holds that run number; a superseded run, or a run of an unknown alert, records nothing. A rule already recorded
	/// with the same run number is answered again, so a retry gets the same rules, also when the run was superseded after
	/// it claimed them. A rule recorded with another run number is left out, also after a reassignment.
	/// </remarks>
	Task<IReadOnlyList<Guid>> ClaimAutomationRulesAsync(Guid alertId, int runNumber, IReadOnlyList<Guid> ruleIds, CancellationToken cancellationToken = default);

	/// <summary>
	/// Adds an entry to the history of an alert.
	/// </summary>
	/// <param name="alertEvent">The entry.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that represents the asynchronous operation.</returns>
	/// <remarks>
	/// History is only added to. Each call adds an entry, so a repeated call can add the same one twice.
	/// </remarks>
	Task AppendEventAsync(AlertEvent alertEvent, CancellationToken cancellationToken = default);
}
