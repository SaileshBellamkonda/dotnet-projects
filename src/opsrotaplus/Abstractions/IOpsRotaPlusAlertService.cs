// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus;

/// <summary>
/// Opens alerts and records what people do with them, and keeps their escalation running.
/// </summary>
/// <remarks>
/// A host uses this instead of the store, so that no unresolved alert that needs an escalation is left without one.
/// </remarks>
public interface IOpsRotaPlusAlertService
{
	/// <summary>
	/// Reports a problem.
	/// </summary>
	/// <param name="request">The report.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the alert and what the report did.</returns>
	/// <exception cref="ArgumentException">Thrown when the data is larger than the service accepts or the dedup key is not valid; nothing is stored.</exception>
	/// <remarks>
	/// A report of an unresolved alert opens no second one. It starts the escalation again when the alert is
	/// unacknowledged, or open without a running escalation.
	/// </remarks>
	Task<AlertOpenResult> OpenAsync(AlertOpenRequest request, CancellationToken cancellationToken = default);

	/// <summary>
	/// Acknowledges an alert.
	/// </summary>
	/// <param name="alertId">The <see cref="Alert.Id"/>.</param>
	/// <param name="actor">Who does it.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the status the alert had before the call, or <see langword="null"/> when there is no alert.</returns>
	Task<AlertStatus?> AcknowledgeAsync(Guid alertId, AlertActor actor, CancellationToken cancellationToken = default);

	/// <summary>
	/// Resolves an alert.
	/// </summary>
	/// <param name="alertId">The <see cref="Alert.Id"/>.</param>
	/// <param name="actor">Who does it.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the status the alert had before the call, or <see langword="null"/> when there is no alert.</returns>
	Task<AlertStatus?> ResolveAsync(Guid alertId, AlertActor actor, CancellationToken cancellationToken = default);

	/// <summary>
	/// Moves an unresolved alert to an assignment group and pages that group, whatever happened before.
	/// </summary>
	/// <param name="alertId">The <see cref="Alert.Id"/>.</param>
	/// <param name="assignmentGroupId">The <see cref="AssignmentGroup.Id"/>.</param>
	/// <param name="actor">Who does it.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns <see langword="true"/> when the alert moved, or <see langword="false"/> when it is unknown or resolved.</returns>
	Task<bool> ReassignAsync(Guid alertId, Guid assignmentGroupId, AlertActor actor, CancellationToken cancellationToken = default);

	/// <summary>
	/// Links a ticket to an unresolved alert.
	/// </summary>
	/// <param name="alertId">The <see cref="Alert.Id"/>.</param>
	/// <param name="ticketReference">The reference of the ticket.</param>
	/// <param name="actor">Who does it.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns <see langword="true"/> when the ticket is linked, or <see langword="false"/> when the alert is unknown or resolved.</returns>
	/// <remarks>
	/// A ticket can change the deadline of an alert, so give this to people who may manage alerts.
	/// </remarks>
	Task<bool> LinkTicketAsync(Guid alertId, string ticketReference, AlertActor actor, CancellationToken cancellationToken = default);

	/// <summary>
	/// Has the deadline of an alert looked at again, for example after its ticket changed.
	/// </summary>
	/// <param name="alertId">The <see cref="Alert.Id"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns <see langword="true"/> when the alert is looked at, or <see langword="false"/> when it is unknown or resolved.</returns>
	Task<bool> RefreshDeadlineAsync(Guid alertId, CancellationToken cancellationToken = default);
}
