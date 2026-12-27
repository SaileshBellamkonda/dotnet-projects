// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Workflow.Escalation.Deadlines;

/// <summary>
/// What an evaluation decided and what it has to store.
/// </summary>
/// <param name="Decision">What the run does next.</param>
/// <param name="Deadline">The deadline state to store on the alert.</param>
/// <param name="SourceStale">The source has not answered for too long, so the people concerned are told, once.</param>
internal sealed record DeadlineEvaluation(DeadlineDecisionV1 Decision, AlertDeadline Deadline, bool SourceStale);
