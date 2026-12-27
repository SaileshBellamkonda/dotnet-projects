// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Workflow;

/// <summary>
/// The decision about the deadline of an alert.
/// </summary>
/// <param name="Action">What the run does next.</param>
/// <param name="Deadline">The deadline the decision is about, in UTC, or <see langword="null"/>.</param>
/// <param name="WakeAt">When to evaluate again, in UTC, or <see langword="null"/> when the run ends.</param>
public sealed record DeadlineDecisionV1(DeadlineActionV1 Action, DateTime? Deadline, DateTime? WakeAt);
