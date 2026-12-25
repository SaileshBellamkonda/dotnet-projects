// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

namespace GoldBull.Http.Internal;

/// <summary>A proxy that every request goes through, whatever its target, so that no request connects past the proxy and its rules.</summary>
/// <param name="address">The address of the proxy.</param>
internal sealed class OutboundGuardProxy(Uri address) : IWebProxy
{
	/// <inheritdoc />
	public ICredentials? Credentials { get; set; }

	/// <inheritdoc />
	public Uri GetProxy(Uri destination) => address;

	/// <inheritdoc />
	public bool IsBypassed(Uri host) => false;
}
