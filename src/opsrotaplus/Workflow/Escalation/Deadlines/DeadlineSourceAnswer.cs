// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Workflow.Escalation.Deadlines;

/// <summary>
/// The answer of the deadline source, a failure to answer included.
/// </summary>
/// <param name="State">How asking went.</param>
/// <param name="Ticket">The ticket, set when <paramref name="State"/> is <see cref="DeadlineSourceState.Found"/>.</param>
internal sealed record DeadlineSourceAnswer(DeadlineSourceState State, AlertTicketDeadline? Ticket = null);
