// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Endpoints;

/// <summary>
/// What a connect step returns.
/// </summary>
/// <param name="Connection">The connection object of the package of the protocol. The lease disposes it.</param>
/// <param name="Info">What was learned about the server.</param>
[Experimental("GBNP0003", Message = "The endpoint model is experimental: it has no protocol package yet and may change in a minor release.")]
public sealed record DeviceEndpointConnection(IAsyncDisposable Connection, DeviceEndpointInfo Info);
