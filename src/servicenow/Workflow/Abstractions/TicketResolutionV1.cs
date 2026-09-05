// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.Workflow;

/// <summary>
/// Describes what resolving a duplicate ticket sets on it.
/// </summary>
/// <param name="Fields">
/// The ticket fields to set, by field name. A value may contain the placeholders <c>{primary.id}</c>, <c>{primary.recordId}</c>,
/// <c>{primary.group}</c>, <c>{duplicate.id}</c> and <c>{duplicate.group}</c>, which are replaced for each duplicate (see
/// <see cref="TicketResolutionTemplate"/>); write <c>{{</c> and <c>}}</c> for literal braces. At most
/// <see cref="ServiceNowWorkflowConstants.MAX_RESOLUTION_FIELDS"/> fields.
/// </param>
/// <remarks>
/// <para>
/// The field names and values are product-specific: for ServiceNow, for example, <c>state</c>, <c>close_code</c>, <c>close_notes</c> and
/// <c>work_notes</c>. The default resolution of the workflow sends them to the ITSM product as given; an override of the resolve
/// step may interpret them differently.
/// </para>
/// </remarks>
public record TicketResolutionV1(Dictionary<string, string> Fields);
