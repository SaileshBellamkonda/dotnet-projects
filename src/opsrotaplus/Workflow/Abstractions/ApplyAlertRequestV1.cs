// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Workflow;

/// <summary>
/// The input of the step that applies a delivery to the alerts.
/// </summary>
/// <param name="Hook">The hook the delivery arrived on.</param>
/// <param name="Routes">The alerts of the delivery.</param>
public sealed record ApplyAlertRequestV1(string Hook, IReadOnlyList<IntakeAlertRouteV1> Routes);
