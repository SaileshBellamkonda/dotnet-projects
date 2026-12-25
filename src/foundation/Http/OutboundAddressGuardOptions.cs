// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

namespace GoldBull.Http;

/// <summary>What an outbound address guard permits beyond the public addresses, and the proxy that it sends through.</summary>
/// <remarks>Link-local addresses and the addresses of cloud metadata services stay blocked whatever these options say.</remarks>
public sealed class OutboundAddressGuardOptions
{
	/// <summary>Gets or sets whether private addresses are permitted: those of RFC 1918, the shared address space and unique local addresses.</summary>
	public bool AllowPrivate { get; set; }

	/// <summary>Gets or sets whether loopback addresses are permitted.</summary>
	public bool AllowLoopback { get; set; }

	/// <summary>Gets or sets the proxy that requests go through, or <see langword="null"/> to connect to the target itself.</summary>
	public Uri? Proxy { get; set; }

	/// <summary>Gets or sets the credentials for <see cref="Proxy"/>, or <see langword="null"/> when it asks for none.</summary>
	public ICredentials? ProxyCredentials { get; set; }

	/// <summary>Gets or sets whether the operator states that <see cref="Proxy"/> blocks internal addresses, which the guard cannot check for a name that the proxy resolves.</summary>
	public bool ProxyEnforcesAddressPolicy { get; set; }
}
