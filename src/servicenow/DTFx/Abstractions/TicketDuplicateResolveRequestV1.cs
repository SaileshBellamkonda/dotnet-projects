// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.DTFx;

/// <summary>
/// Represents the request of the <see cref="ServiceNowDTFxConstants.ACT_TICKET_RESOLVE_DUPLICATES_NAME"/> activity: a batch of duplicates to resolve.
/// </summary>
/// <param name="TicketType">The kind of ticket (<see cref="TicketDedupInputV1.TicketType"/>).</param>
/// <param name="Items">The duplicates to resolve, each with its primary. At most <see cref="ServiceNowDTFxConstants.MAX_RESOLVE_BATCH_SIZE"/>.</param>
/// <param name="Resolution">What to set on each duplicate.</param>
/// <remarks>
/// The activity changes tickets, so an orchestration never retries it. Resolving a ticket that is already resolved is harmless: the update sets the same values again.
/// </remarks>
public record TicketDuplicateResolveRequestV1(string TicketType, IReadOnlyList<TicketDuplicateResolveItemV1> Items, TicketResolutionV1 Resolution) : BaseInput;
