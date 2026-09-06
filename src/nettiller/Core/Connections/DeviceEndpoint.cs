// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// The network endpoint a call for a device connects to: the host and the TCP port.
/// </summary>
/// <remarks>
/// <para>
/// An endpoint is what <see cref="IDeviceEndpointResolver"/> answers. It carries nothing that needs a secret or a connection, so a layer above the client can show it, log it or compare a request with it before anything is opened.
/// </para>
/// </remarks>
/// <param name="Host">The host, trimmed: the host of the target, else the host of <see cref="NetTillerOptions"/>.</param>
/// <param name="Port">The TCP port, from 1 to 65535.</param>
public sealed record DeviceEndpoint(string Host, int Port);
