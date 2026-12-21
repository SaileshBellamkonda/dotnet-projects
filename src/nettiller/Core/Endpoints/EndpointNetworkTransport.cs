// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Endpoints;

/// <summary>
/// The network transport under the protocol of an endpoint.
/// </summary>
public enum EndpointNetworkTransport
{
	/// <summary>TCP.</summary>
	Tcp = 0,

	/// <summary>UDP.</summary>
	Udp = 1,
}
