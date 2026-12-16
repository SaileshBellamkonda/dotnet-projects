// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.DTFx;

/// <summary>
/// Represents a request for the port-state profile of a platform: how the platform reports the state of an interface and how it shuts one down and brings it back up.
/// </summary>
/// <param name="Connection">
/// Optional per-request override of the connection target, which is how every activity request names the device. The platform is the device type that the target resolves to: <see cref="DeviceConnectionOverrideV2.DeviceType"/>
/// when it is set, else the device type the worker's credential domain is configured with. <see langword="null"/> to use the configured target.
/// </param>
/// <remarks>
/// <para>
/// The input of the port profile activity (<see cref="INetTillerCommandActivities.GetPortProfileV2Async"/>). The activity opens no connection and sends nothing to the device: it reads the platform's profile from the driver registry of the worker and
/// returns it as plain data (<see cref="PortProfileResultV2"/>). The request names the device like the requests that do reach it, so the worker applies the same policy to it (<c>AllowRequestConnectionOverride</c>) and the profile is
/// the one of the driver that the following requests will run.
/// </para>
/// </remarks>
/// <seealso cref="PortProfileResultV2"/>
public sealed record PortProfileRequestV2(DeviceConnectionOverrideV2? Connection = null) : BaseInput;
