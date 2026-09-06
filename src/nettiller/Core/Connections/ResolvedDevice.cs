// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// Where a call goes: the device a target and the options of the credential domain resolve to, without any credential.
/// </summary>
/// <remarks>
/// <para>
/// Everything here is known without a network call or a secret store, so the checks that need nothing more (a request that can never succeed) run on it before credentials are looked up and before the
/// filters run.
/// </para>
/// </remarks>
/// <param name="Host">The host, trimmed.</param>
/// <param name="Port">The TCP port.</param>
/// <param name="DeviceType">The device type, trimmed, as registered in the driver registry.</param>
/// <param name="Transport">The descriptor of the session protocol of the credential domain, which every resolved device has: a domain without one is refused before a device is resolved.</param>
/// <param name="DeviceKey">The device key of the target, trimmed, or <see langword="null"/>.</param>
/// <param name="Identity">The identity under which the sessions of the device are counted.</param>
internal sealed record ResolvedDevice(string Host, int Port, string DeviceType, TransportDescriptor Transport, string? DeviceKey, string Identity)
{
	/// <summary>Gets the name of the factory that serves the session protocol.</summary>
	/// <value>The <see cref="TransportDescriptor.Key"/> of <see cref="Transport"/>.</value>
	internal string TransportName => Transport.Key;
}
