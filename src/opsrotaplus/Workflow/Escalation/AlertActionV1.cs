// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Workflow.Escalation;

/// <summary>
/// The payload of the event that tells a run that the alert changed. The stored alert is the truth; the event only shortens a wait.
/// </summary>
/// <param name="Kind">What happened.</param>
internal sealed record AlertActionV1(AlertActionKindV1 Kind);
