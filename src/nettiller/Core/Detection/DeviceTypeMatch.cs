// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Detection;

/// <summary>Represents one candidate device type found while detecting a device (see <see cref="INetTillerClient.DetectDeviceTypeAsync"/>).</summary>
/// <param name="DeviceType">The device type, for example <c>cisco_ios</c>: the name of a platform of the registry.</param>
/// <param name="Accuracy">The confidence of the match, from 1 to 99. Higher is more confident; it is the priority of the best signature that matched.</param>
public sealed record DeviceTypeMatch(string DeviceType, int Accuracy);
