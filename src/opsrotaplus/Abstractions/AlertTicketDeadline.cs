// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus;

/// <summary>
/// What a deadline source knows about a ticket.
/// </summary>
public sealed record AlertTicketDeadline
{
	/// <summary>Gets the time by which the ticket has to be resolved.</summary>
	/// <value>The time in UTC, including the time the ticket was on hold, or <see langword="null"/> when the ticket names none.</value>
	/// <remarks>The deadline rules use this time as it is and add no hold time of their own.</remarks>
	public DateTime? ResolveBy { get; init; }

	/// <summary>Gets a value indicating whether the ticket is on hold.</summary>
	/// <value><see langword="true"/> while the clock of the ticket is stopped.</value>
	public bool OnHold { get; init; }

	/// <summary>Gets the severity of the ticket.</summary>
	/// <value>The severity, or <see langword="null"/> when the ticket names none.</value>
	public AlertSeverity? Severity { get; init; }
}
