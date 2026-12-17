// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.DTFx;

/// <summary>
/// Represents the result of the <see cref="NetTillerDTFxConstants.ORCH_FLEET_PUSH_NAME"/> orchestration.
/// </summary>
/// <param name="Summary">The per-device entries, counts, and abort information.</param>
/// <param name="CanaryHalted">
/// <see langword="true"/> when the rollout stopped because a canary device failed, before any regular wave started.
/// </param>
/// <remarks>
/// <para>
/// The output of the fleet push orchestration. <see cref="Summary"/> carries the per-device entries (<see cref="FleetDeviceEntryV2"/>), the counts, and the abort
/// information. As with <see cref="FleetResultV2"/>, failed devices do not fault the orchestration; inspect <see cref="FleetSummaryV2.Failed"/> and
/// <see cref="FleetSummaryV2.Aborted"/>.
/// </para>
/// <para>
/// <see cref="CanaryHalted"/> separates a rollout that stopped at the canary devices, before any regular wave started, from one that stopped later because the failed
/// share exceeded <see cref="FleetPushInputV2.MaxFailurePercent"/>.
/// </para>
/// </remarks>
public sealed record FleetPushResultV2(FleetSummaryV2 Summary, bool CanaryHalted) : BaseResult;
