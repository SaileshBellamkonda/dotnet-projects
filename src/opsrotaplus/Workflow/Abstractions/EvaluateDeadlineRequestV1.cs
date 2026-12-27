// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Workflow;

/// <summary>
/// The input of the step that decides what to do about the deadline of an acknowledged alert.
/// </summary>
/// <param name="AlertId">The id of the alert.</param>
/// <param name="RunNumber">The run number of the escalation that asks. The step answers that it is superseded when the alert holds another one.</param>
/// <param name="PlanNumber">The plan number of the run. It is raised each time the levels are planned again, so the same person can be paged again.</param>
/// <param name="Now">The time of the workflow, in UTC. The step reads no clock of its own, so a replay decides the same.</param>
public sealed record EvaluateDeadlineRequestV1(Guid AlertId, int RunNumber, int PlanNumber, DateTime Now);
