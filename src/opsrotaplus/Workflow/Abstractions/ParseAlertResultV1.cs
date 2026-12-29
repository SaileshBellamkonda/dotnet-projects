// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Workflow;

/// <summary>
/// The answer of the step that reads a delivery.
/// </summary>
/// <param name="Routes">The alerts of the delivery.</param>
/// <param name="InvalidRules">The positions of the routing rules that could not be evaluated, starting at zero.</param>
public sealed record ParseAlertResultV1(IReadOnlyList<IntakeAlertRouteV1> Routes, IReadOnlyList<int> InvalidRules);
