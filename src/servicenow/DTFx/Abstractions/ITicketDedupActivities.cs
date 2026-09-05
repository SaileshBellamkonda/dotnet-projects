// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.DTFx;

/// <summary>
/// Provides the contract of the ticket-dedup activities, which work with any ITSM product.
/// </summary>
/// <remarks>
/// <para>
/// The ticket-dedup orchestration reaches the ITSM product only through this interface. A product implements it by deriving from the abstract base class of the
/// contract (which does the product-independent work: validating, comparing tickets, grouping duplicates, and projecting the requested fields) and supplying the
/// product-specific parts, then registering the implementation on the worker with the extension method that ships with that implementation.
/// </para>
/// <para>
/// Each method takes one request and returns one result and has no cancellation token: the DTFx worker passes <see cref="CancellationToken.None"/>, and a request is
/// serialized into the orchestration history. The find activity only reads, so an orchestration may retry it. The resolve activity changes tickets and must not be retried.
/// </para>
/// </remarks>
public interface ITicketDedupActivities
{
	/// <summary>
	/// Reads the tickets of the assignment groups and finds the duplicates among them.
	/// </summary>
	/// <param name="request">The groups, the filter, the comparison rule, and the options.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> that returns the duplicates by primary, a summary for each group, and whether the find was partial.
	/// </returns>
	[Activity(Name = ServiceNowDTFxConstants.ACT_TICKET_FIND_DUPLICATES_NAME, Version = ServiceNowDTFxConstants.ACT_TICKET_FIND_DUPLICATES_VERSION)]
	Task<TicketDuplicateFindResultV1> FindDuplicatesV1Async(TicketDuplicateFindRequestV1 request);

	/// <summary>
	/// Resolves a batch of duplicate tickets.
	/// </summary>
	/// <param name="request">The duplicates, each with its primary, and what to set on them.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> that returns one outcome for each duplicate. A ticket that cannot be updated is reported in its outcome and does not stop the batch.
	/// </returns>
	[Activity(Name = ServiceNowDTFxConstants.ACT_TICKET_RESOLVE_DUPLICATES_NAME, Version = ServiceNowDTFxConstants.ACT_TICKET_RESOLVE_DUPLICATES_VERSION)]
	Task<TicketDuplicateResolveResultV1> ResolveDuplicatesV1Async(TicketDuplicateResolveRequestV1 request);
}
