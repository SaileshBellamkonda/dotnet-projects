// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Carriers.Proxy;

/// <summary>
/// The SOCKS5 proxy that a server is reached through.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 1928 sections 3 to 6; RFC 1929 section 2.
/// </para>
/// </remarks>
public sealed class SshSocks5ProxyOptions
{
	/// <summary>Gets the address of the proxy.</summary>
	/// <value>A <see cref="DnsEndPoint"/> or an <see cref="IPEndPoint"/>.</value>
	public required EndPoint Proxy { get; init; }

	/// <summary>Gets the user name and password for the proxy.</summary>
	/// <value>
	/// <see langword="null"/> offers no authentication only. They are sent to this proxy and nowhere else. SOCKS5 does not
	/// encrypt them: over plain TCP whoever is on the way can read them, which is logged once as a warning. Reach the proxy
	/// through a connector that encrypts where that matters.
	/// </value>
	public NetworkCredential? Credential { get; init; }

	/// <summary>Gets or sets the time the proxy has to answer the request.</summary>
	/// <value>30 seconds by default, from the start of the connection to the proxy to the tunnel.</value>
	public TimeSpan HandshakeTimeout { get; set; } = TimeSpan.FromSeconds(30);

	/// <summary>Gets or sets the clock of the time limit.</summary>
	/// <value>The system clock by default.</value>
	public TimeProvider TimeProvider { get; set; } = TimeProvider.System;

	/// <summary>Gets or sets where the connector logs what it does.</summary>
	/// <value><see langword="null"/> logs nothing. No credential is logged.</value>
	public ILogger? Logger { get; set; }
}
