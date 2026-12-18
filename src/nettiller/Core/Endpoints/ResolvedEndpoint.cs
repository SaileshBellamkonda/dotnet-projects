// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Endpoints;

/// <summary>
/// One endpoint of one device as it was resolved for a call. It holds no secret.
/// </summary>
/// <param name="Protocol">The key of the protocol of the endpoint.</param>
/// <param name="Host">The host that is connected to.</param>
/// <param name="Port">The port that is connected to.</param>
/// <param name="Identity">The identity of the device: <paramref name="DeviceKey"/> when it is set, otherwise the host and the port.</param>
/// <param name="PoolKey">The lease key that is claimed for the connection.</param>
/// <param name="DeviceType">The device type.</param>
/// <param name="DeviceKey">The key that the caller gave the device, or <see langword="null"/>.</param>
/// <param name="CredentialDomain">The credential domain of the call, or <see langword="null"/> for the default domain.</param>
[Experimental("GBNP0003", Message = "The endpoint model is experimental: it has no protocol package yet and may change in a minor release.")]
public sealed record ResolvedEndpoint(string Protocol, string Host, int Port, string Identity, string PoolKey, string DeviceType, string? DeviceKey, string? CredentialDomain);
