// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.Workflow;

/// <summary>
/// Pairs a duplicate ticket with the primary ticket it duplicates, as one unit of work for a resolve step.
/// </summary>
/// <param name="Duplicate">The ticket to resolve.</param>
/// <param name="Primary">The ticket that <paramref name="Duplicate"/> duplicates.</param>
public record TicketDuplicateResolveItemV1(TicketRecordV1 Duplicate, TicketRecordV1 Primary);
