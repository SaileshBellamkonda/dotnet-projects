// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing.Contracts;

/// <summary>
/// A device that a credential provider has credentials for, and the credentials it answers for it.
/// </summary>
/// <param name="Target">The device, as a client call gives it to the provider.</param>
/// <param name="Credentials">The credentials the provider answers for the device.</param>
public sealed record KnownDeviceCredentials(DeviceTarget Target, DeviceCredentials Credentials);
