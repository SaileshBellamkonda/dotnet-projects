// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Endpoints;

/// <summary>
/// Says who opens the connection of an endpoint.
/// </summary>
[Experimental("GBNP0003", Message = "The endpoint model is experimental: it has no protocol package yet and may change in a minor release.")]
public enum EndpointCarrier
{
	/// <summary>The package of the protocol opens its own connection (TLS, UDP, HTTP and so on); Core guards and counts it.</summary>
	Own = 0,

	/// <summary>The protocol runs on a channel of a connection that the session protocol of the credential domain has authenticated.</summary>
	Channel = 1,
}
