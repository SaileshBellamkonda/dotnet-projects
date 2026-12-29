// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

namespace GoldBull.OpsRotaPlus.Api.Client;

/// <summary>
/// An alert.
/// </summary>
public sealed record AlertResponse
{
	/// <summary>Gets the identifier.</summary>
	/// <value>The identifier.</value>
	public required Guid Id { get; init; }

	/// <summary>Gets the assignment group.</summary>
	/// <value>The assignment group.</value>
	public required Guid AssignmentGroupId { get; init; }

	/// <summary>Gets the key that makes a repeated report the same alert.</summary>
	/// <value>The key that makes a repeated report the same alert.</value>
	public required string DedupKey { get; init; }

	/// <summary>Gets the status, <c>Open</c>, <c>Acknowledged</c>, <c>Unacknowledged</c> or <c>Resolved</c>.</summary>
	/// <value>The status, <c>Open</c>, <c>Acknowledged</c>, <c>Unacknowledged</c> or <c>Resolved</c>.</value>
	public required string Status { get; init; }

	/// <summary>Gets the number of the escalation run.</summary>
	/// <value>The number of the escalation run.</value>
	public required int RunNumber { get; init; }

	/// <summary>Gets the severity, <c>Low</c>, <c>Medium</c>, <c>High</c> or <c>Critical</c>.</summary>
	/// <value>The severity, <c>Low</c>, <c>Medium</c>, <c>High</c> or <c>Critical</c>.</value>
	public required string Severity { get; init; }

	/// <summary>Gets the data of the alert, which is untrusted text of its source.</summary>
	/// <value>The data of the alert, which is untrusted text of its source.</value>
	public required JsonNode Data { get; init; }

	/// <summary>Gets the reference of the linked ticket.</summary>
	/// <value>The reference of the linked ticket.</value>
	public string? TicketReference { get; init; }

	/// <summary>Gets the user the alert is assigned to.</summary>
	/// <value>The user the alert is assigned to.</value>
	public Guid? AssigneeUserId { get; init; }

	/// <summary>Gets when it was opened, in UTC.</summary>
	/// <value>When it was opened, in UTC.</value>
	public required DateTime OpenedAt { get; init; }

	/// <summary>Gets when it was acknowledged, in UTC.</summary>
	/// <value>When it was acknowledged, in UTC.</value>
	public DateTime? AcknowledgedAt { get; init; }

	/// <summary>Gets the user who acknowledged it.</summary>
	/// <value>The user who acknowledged it.</value>
	public Guid? AcknowledgedByUserId { get; init; }

	/// <summary>Gets the name of who acknowledged it.</summary>
	/// <value>The name of who acknowledged it.</value>
	public string? AcknowledgedByName { get; init; }

	/// <summary>Gets when it was resolved, in UTC.</summary>
	/// <value>When it was resolved, in UTC.</value>
	public DateTime? ResolvedAt { get; init; }

	/// <summary>Gets the user who resolved it.</summary>
	/// <value>The user who resolved it.</value>
	public Guid? ResolvedByUserId { get; init; }

	/// <summary>Gets the name of who resolved it.</summary>
	/// <value>The name of who resolved it.</value>
	public string? ResolvedByName { get; init; }

	/// <summary>Gets the deadline.</summary>
	/// <value>The deadline.</value>
	public required AlertDeadlineResponse Deadline { get; init; }
}
