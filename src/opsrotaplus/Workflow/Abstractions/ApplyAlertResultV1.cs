// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Workflow;

/// <summary>
/// What a delivery changed.
/// </summary>
/// <param name="Opened">The number of alerts opened.</param>
/// <param name="Updated">The number of open alerts that were updated and stayed open.</param>
/// <param name="Resolved">The number of alerts resolved.</param>
/// <param name="Ignored">The number of alerts of the delivery that changed nothing.</param>
public sealed record ApplyAlertResultV1(int Opened, int Updated, int Resolved, int Ignored);
