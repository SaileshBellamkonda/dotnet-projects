// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow;

namespace GoldBull.OpsRotaPlus.Workflow.Intake;

/// <summary>
/// What an intake run changed.
/// </summary>
/// <param name="Opened">The number of alerts opened.</param>
/// <param name="Updated">The number of open alerts that were updated and stayed open.</param>
/// <param name="Resolved">The number of alerts resolved.</param>
/// <param name="Ignored">The number of alerts of the delivery that changed nothing.</param>
internal sealed record IntakeResultV1(int Opened, int Updated, int Resolved, int Ignored) : BaseResult;
