// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Api.Client;

/// <summary>
/// The time by which an alert is to be resolved. No route sets it.
/// </summary>
public sealed record AlertDeadlineResponse
{
	/// <summary>Gets the deadline, in UTC.</summary>
	/// <value>The deadline, in UTC.</value>
	public DateTime? ResolveBy { get; init; }

	/// <summary>Gets where the deadline comes from, <c>Ticket</c> or <c>SlaTarget</c>.</summary>
	/// <value>Where the deadline comes from, <c>Ticket</c> or <c>SlaTarget</c>.</value>
	public string? Origin { get; init; }

	/// <summary>Gets since when the deadline is on hold, in UTC.</summary>
	/// <value>Since when the deadline is on hold, in UTC.</value>
	public DateTime? OnHoldSince { get; init; }

	/// <summary>Gets the seconds the deadline was on hold before.</summary>
	/// <value>The seconds the deadline was on hold before.</value>
	public required long HeldSeconds { get; init; }
}
