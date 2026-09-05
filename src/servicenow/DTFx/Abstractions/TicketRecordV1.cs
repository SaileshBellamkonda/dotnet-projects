// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.DTFx;

/// <summary>
/// Represents a ticket as the dedup activities report it: its identifiers, its assignment group, and the fields that were asked for.
/// </summary>
/// <param name="Id">The ticket number that people use, for example <c>INC0012345</c>.</param>
/// <param name="RecordId">The ITSM product's internal identifier of the ticket (a <c>sys_id</c> in ServiceNow), which the resolve step needs to update it.</param>
/// <param name="Group">The assignment group the ticket was read from, as it was named in the input.</param>
/// <remarks>
/// <para>
/// <see cref="Id"/> and <see cref="RecordId"/> are always present, even when they were not asked for. <see cref="Fields"/> holds only the fields named in
/// <see cref="TicketDedupInputV1.Fields"/>; the fields that were fetched only to compare tickets are not returned.
/// </para>
/// </remarks>
public record TicketRecordV1(string Id, string RecordId, string Group)
{
	/// <summary>
	/// Gets or sets the requested fields of the ticket.
	/// </summary>
	/// <value>A dictionary of field name to value. A field the ticket has no value for is present with a <see langword="null"/> value.</value>
	public Dictionary<string, string?> Fields { get; init; } = [];
}
