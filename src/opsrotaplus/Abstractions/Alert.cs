// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus;

/// <summary>
/// An alert: one problem that is escalated until somebody takes it.
/// </summary>
/// <remarks>
/// The times are UTC.
/// </remarks>
public sealed record Alert
{
	/// <summary>Gets the identifier of the alert.</summary>
	/// <value>The identifier.</value>
	public required Guid Id { get; init; }

	/// <summary>Gets the assignment group that handles the alert.</summary>
	/// <value>The <see cref="AssignmentGroup.Id"/> of the group.</value>
	public required Guid AssignmentGroupId { get; init; }

	/// <summary>Gets the key that keeps repeated reports of one problem in one alert.</summary>
	/// <value>The key the caller gave.</value>
	public required string DedupKey { get; init; }

	/// <summary>Gets the state of the alert.</summary>
	/// <value>The state.</value>
	public required AlertStatus Status { get; init; }

	/// <summary>Gets the number of the current escalation run.</summary>
	/// <value>1 for a new alert, and higher after each new run.</value>
	public required int RunNumber { get; init; }

	/// <summary>Gets the severity.</summary>
	/// <value>The severity.</value>
	public required AlertSeverity Severity { get; init; }

	/// <summary>Gets the data of the alert, which escalation and automation conditions read.</summary>
	/// <value>The data the caller gave when the alert opened.</value>
	public required JsonNode Data { get; init; }

	/// <summary>Gets the reference of the ticket linked to the alert.</summary>
	/// <value>The reference, or <see langword="null"/> without a ticket.</value>
	public string? TicketReference { get; init; }

	/// <summary>Gets the person assigned to the alert.</summary>
	/// <value>The <see cref="User.Id"/> of the person, or <see langword="null"/>.</value>
	public Guid? AssigneeUserId { get; init; }

	/// <summary>Gets when the alert opened.</summary>
	/// <value>The time in UTC.</value>
	public required DateTime OpenedAt { get; init; }

	/// <summary>Gets when the alert was acknowledged.</summary>
	/// <value>The time in UTC, or <see langword="null"/> when it is not acknowledged.</value>
	public DateTime? AcknowledgedAt { get; init; }

	/// <summary>Gets who acknowledged the alert.</summary>
	/// <value>The actor, or <see langword="null"/> when it is not acknowledged.</value>
	public AlertActor? AcknowledgedBy { get; init; }

	/// <summary>Gets when the alert was resolved.</summary>
	/// <value>The time in UTC, or <see langword="null"/> while it is unresolved.</value>
	public DateTime? ResolvedAt { get; init; }

	/// <summary>Gets who resolved the alert.</summary>
	/// <value>The actor, or <see langword="null"/> while it is unresolved.</value>
	public AlertActor? ResolvedBy { get; init; }

	/// <summary>Gets the deadline of the alert.</summary>
	/// <value>The deadline state; all empty until it was first worked out.</value>
	public AlertDeadline Deadline { get; init; } = new();

	/// <summary>Gets the deadline that the warning was last sent for.</summary>
	/// <value>The deadline in UTC, or <see langword="null"/>.</value>
	public DateTime? DeadlineWarnedFor { get; init; }

	/// <summary>Gets the deadline that last started the escalation again.</summary>
	/// <value>The deadline in UTC, or <see langword="null"/>.</value>
	public DateTime? DeadlineBreachedFor { get; init; }
}
