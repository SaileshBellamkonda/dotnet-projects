// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.Workflow.Planning;

/// <summary>
/// The tickets of one assignment group, in the order they are matched.
/// </summary>
/// <param name="Group">The assignment group, as named in the input.</param>
/// <param name="Tickets">The tickets, oldest first by the requested order. A ticket that an earlier group already holds, or that is left out by a derived field, is not in the list.</param>
internal sealed record TicketMatchGroup(string Group, IReadOnlyList<TicketMatchEntry> Tickets);
