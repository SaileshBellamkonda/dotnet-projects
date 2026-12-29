// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

namespace GoldBull.OpsRotaPlus.Workflow;

/// <summary>
/// One alert that a delivery opens, updates or resolves.
/// </summary>
/// <param name="DedupKey">The key that makes later deliveries of the same problem find this alert.</param>
/// <param name="AssignmentGroupId">The group to page, or <see langword="null"/> when no rule matched and the source has no default.</param>
/// <param name="Firing">Whether this part of the delivery still fires.</param>
/// <param name="Severity">The severity the delivery names, or <see langword="null"/> for the default of the alert service.</param>
/// <param name="TicketReference">The ticket reference the delivery names, or <see langword="null"/>.</param>
/// <param name="Truncated">Whether the delivery says, or the parser found, that members are missing from it.</param>
/// <param name="Data">The alert data, trimmed to the size the alert service accepts.</param>
/// <param name="Members">Every member of this alert that the delivery holds, including those the data lost.</param>
public sealed record IntakeAlertRouteV1(string DedupKey, Guid? AssignmentGroupId, bool Firing, AlertSeverity? Severity, string? TicketReference, bool Truncated, JsonObject Data, IReadOnlyList<IntakeMemberV1> Members);
