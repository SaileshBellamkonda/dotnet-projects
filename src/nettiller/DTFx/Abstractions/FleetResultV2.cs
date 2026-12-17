// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.DTFx;

/// <summary>
/// Represents the result of a fleet run or backup orchestration.
/// </summary>
/// <param name="Summary">The per-device entries, counts, and abort information.</param>
/// <remarks>
/// A fleet orchestration does not fault because devices failed: inspect <see cref="FleetSummaryV2.Failed"/> and
/// <see cref="FleetSummaryV2.Aborted"/>.
/// </remarks>
public sealed record FleetResultV2(FleetSummaryV2 Summary) : BaseResult;
