// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.DTFx;

/// <summary>
/// Represents a request to probe connectivity to a network device without running a command.
/// </summary>
/// <param name="Connection">Optional per-request override of the connection target. <see langword="null"/> to use the configured target.</param>
/// <remarks>
/// <para>
/// The input of the connection test activity (<see cref="INetTillerCommandActivities.TestConnectionV2Async"/>). The probe connects, authenticates, and reads the prompt
/// without sending a command. Failures of the connection come back in the <see cref="DeviceProbeResultV2"/> (<see cref="DeviceProbeResultV2.Connected"/> is
/// <see langword="false"/>, with an error code and a message) instead of as an activity failure, so an orchestration can branch on reachability without a retry policy.
/// </para>
/// </remarks>
/// <seealso cref="DeviceProbeResultV2"/>
public sealed record DeviceProbeRequestV2(DeviceConnectionOverrideV2? Connection = null) : BaseInput;
