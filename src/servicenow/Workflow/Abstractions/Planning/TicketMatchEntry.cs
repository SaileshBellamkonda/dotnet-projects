// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.Workflow.Planning;

/// <summary>
/// One ticket as the matcher sees it: what is reported for it, what the rule reads, and the bucket it is compared in.
/// </summary>
/// <param name="record">What is reported for the ticket: the identifiers, the group, and the requested fields.</param>
/// <param name="node">What the rule reads: the fetched fields and the derived values. The matcher sets it into a pair and removes it again, so it has no parent between evaluations.</param>
/// <param name="bucket">The key of the bucket the ticket is compared in. Tickets in different buckets are never compared; use one constant (for example the empty text) when there is no exact-match field.</param>
/// <remarks>
/// A class, not a record, on purpose: tickets are compared by identity (a ticket is claimed once, and is never compared with itself).
/// </remarks>
internal sealed class TicketMatchEntry(TicketRecordV1 record, JsonObject node, string bucket)
{
	/// <summary>
	/// Gets what is reported for the ticket.
	/// </summary>
	/// <value>The record.</value>
	public TicketRecordV1 Record { get; } = record;

	/// <summary>
	/// Gets what the rule reads.
	/// </summary>
	/// <value>The ticket's JSON.</value>
	public JsonObject Node { get; } = node;

	/// <summary>
	/// Gets the bucket the ticket is compared in.
	/// </summary>
	/// <value>The bucket key.</value>
	public string Bucket { get; } = bucket;
}
