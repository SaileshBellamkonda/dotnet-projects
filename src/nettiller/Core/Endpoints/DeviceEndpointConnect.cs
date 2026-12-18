// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Endpoints;

/// <summary>
/// The step of a protocol package that connects to an endpoint. Core guards, retries and counts each call of it.
/// </summary>
/// <param name="context">What the connection is made with.</param>
/// <param name="cancellationToken">A token to cancel the connect.</param>
/// <returns>The connection, which the lease then owns, and what was learned about the server.</returns>
[Experimental("GBNP0003", Message = "The endpoint model is experimental: it has no protocol package yet and may change in a minor release.")]
public delegate ValueTask<DeviceEndpointConnection> DeviceEndpointConnect(DeviceEndpointConnectContext context, CancellationToken cancellationToken);
