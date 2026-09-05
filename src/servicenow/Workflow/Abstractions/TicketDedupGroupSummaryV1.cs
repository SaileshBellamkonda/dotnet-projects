// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.Workflow;

/// <summary>
/// Summarizes what the find step did with the tickets of one assignment group.
/// </summary>
/// <param name="Group">The assignment group, as it was named in the input.</param>
/// <param name="Order">The zero-based position of the group in <see cref="TicketDedupInputV1.AssignmentGroups"/>; a lower order is more primary.</param>
/// <param name="Fetched">The number of tickets read from the group (at most <see cref="TicketDedupInputV1.MaxTicketsPerGroup"/>).</param>
/// <param name="Truncated"><see langword="true"/> when the group held more tickets than were read, so the find is partial.</param>
/// <param name="Primaries">
/// The number of primaries of the group the scope reports: with <see cref="TicketDedupScope.WithinGroup"/>, those with at least one duplicate; with <see cref="TicketDedupScope.CrossGroup"/> or
/// <see cref="TicketDedupScope.All"/>, every ticket of the group that was read and is not a duplicate, leaving out skipped tickets, repeat copies and tickets not fully compared before a
/// comparison budget stop.
/// </param>
/// <param name="Duplicates">The number of tickets of the group that were found to duplicate a primary.</param>
public record TicketDedupGroupSummaryV1(string Group, int Order, int Fetched, bool Truncated, int Primaries, int Duplicates)
{
	/// <summary>
	/// Gets or sets the number of tickets that were left out of the matching because a derived field with
	/// <see cref="TicketDerivedFieldV1.SkipIfEmpty"/> was empty.
	/// </summary>
	/// <value>A count of zero or more. Defaults to 0.</value>
	public int Skipped { get; init; }
}
