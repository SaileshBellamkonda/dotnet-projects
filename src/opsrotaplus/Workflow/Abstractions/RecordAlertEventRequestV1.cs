// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Workflow;

/// <summary>
/// The input of the step that records an event of an alert.
/// </summary>
/// <param name="AlertId">The id of the alert.</param>
/// <param name="RunNumber">The run number of the escalation that asks. The step answers that it is superseded when the alert holds another one.</param>
/// <param name="Kind">The kind of event.</param>
/// <param name="Detail">Fixed text and ids only, or <see langword="null"/>. It is recorded in workflow history.</param>
public sealed record RecordAlertEventRequestV1(Guid AlertId, int RunNumber, AlertEventKind Kind, string? Detail);
