// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.Workflow;

/// <summary>
/// Represents the result of the <see cref="ServiceNowWorkflowConstants.STEP_TICKET_RESOLVE_DUPLICATES_NAME"/> step.
/// </summary>
/// <param name="Outcomes">One outcome for each item of the request, in the order of the request.</param>
/// <remarks>
/// The result is a value, not an exception: a ticket that cannot be resolved is reported as <see cref="TicketResolveStatus.Failed"/> and the rest of the batch is still resolved.
/// </remarks>
public record TicketDuplicateResolveResultV1(IReadOnlyList<TicketResolveOutcomeV1> Outcomes) : BaseResult;
