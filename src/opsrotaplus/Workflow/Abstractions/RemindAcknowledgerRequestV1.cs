// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Workflow;

/// <summary>
/// The input of the step that reminds the person who acknowledged of a deadline.
/// </summary>
/// <param name="AlertId">The id of the alert.</param>
/// <param name="RunNumber">The run number of the escalation that asks. The step answers that it is superseded when the alert holds another one.</param>
/// <param name="PlanNumber">The plan number of the run. It is raised each time the levels are planned again, so the same person can be paged again.</param>
/// <param name="Deadline">The deadline the reminder is about, in UTC.</param>
public sealed record RemindAcknowledgerRequestV1(Guid AlertId, int RunNumber, int PlanNumber, DateTime Deadline);
