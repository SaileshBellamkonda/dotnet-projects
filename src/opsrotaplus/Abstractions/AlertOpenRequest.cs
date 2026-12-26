// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus;

/// <summary>
/// A report of a problem, which opens an alert or repeats an unresolved one.
/// </summary>
public sealed record AlertOpenRequest
{
	/// <summary>Gets the assignment group that handles the alert.</summary>
	/// <value>The <see cref="AssignmentGroup.Id"/> of the group.</value>
	public required Guid AssignmentGroupId { get; init; }

	/// <summary>Gets the key that identifies the problem.</summary>
	/// <value>A key that is not empty. Reports with the same key belong to one alert while it is unresolved.</value>
	public required string DedupKey { get; init; }

	/// <summary>Gets the data of the alert.</summary>
	/// <value>Data for conditions and messages. The default is an empty object.</value>
	/// <remarks>The data is stored as given and its size is limited. Put no secret in it.</remarks>
	public JsonNode Data { get; init; } = new JsonObject();

	/// <summary>Gets the severity.</summary>
	/// <value>The severity, or <see langword="null"/> to leave it to the default for a new alert and unchanged for an open one.</value>
	public AlertSeverity? Severity { get; init; }

	/// <summary>Gets the reference of the ticket to link to a new alert.</summary>
	/// <value>The reference, or <see langword="null"/>.</value>
	public string? TicketReference { get; init; }
}
