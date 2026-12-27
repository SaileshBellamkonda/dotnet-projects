// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Workflow.Escalation.Deadlines;

/// <summary>
/// Everything the decision about a deadline depends on.
/// </summary>
/// <param name="Alert">The stored alert, with the deadline state and marks of the last evaluations.</param>
/// <param name="Source">What the deadline source answered.</param>
/// <param name="Target">The active SLA target of the group and severity of the alert, or <see langword="null"/>.</param>
/// <param name="Options">The warning point, the recheck interval and the time after which a silent source is stale.</param>
/// <param name="Now">The time of the workflow, in UTC.</param>
internal sealed record DeadlineInputs(
	Alert Alert,
	DeadlineSourceAnswer Source,
	SlaTarget? Target,
	OpsRotaPlusStepsOptions Options,
	DateTime Now);
