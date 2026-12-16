// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.DTFx;

/// <summary>
/// Represents a request to detect a network device's device type by probing it, without assuming one.
/// </summary>
/// <param name="Connection">Optional per-request override of the connection target. <see langword="null"/> to use the configured target.</param>
/// <remarks>
/// <para>
/// The input of the detection activity (<see cref="INetTillerCommandActivities.DetectDeviceTypeV2Async"/>). Detection always
/// connects with the <c>generic</c> driver (no session preparation, no assumed prompt or paging command), ignoring whatever
/// device type <see cref="DeviceConnectionOverrideV2.DeviceType"/> or the worker's configured target names: that is exactly
/// what this activity is asked to find. Failures of the connection come back in the <see cref="DeviceDetectResultV2"/>
/// (<see cref="DeviceDetectResultV2.Connected"/> is <see langword="false"/>, with an error code and a message) instead of as an
/// activity failure, so an orchestration can branch on reachability without a retry policy.
/// </para>
/// </remarks>
/// <seealso cref="DeviceDetectResultV2"/>
public sealed record DeviceDetectRequestV2(DeviceConnectionOverrideV2? Connection = null) : BaseInput;
