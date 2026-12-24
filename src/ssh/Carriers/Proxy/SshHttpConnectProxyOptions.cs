// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Carriers.Proxy;

/// <summary>
/// The HTTP proxy that a server is reached through.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 9110 sections 9.3.6 and 11.7; RFC 7617 section 2.
/// </para>
/// </remarks>
public sealed class SshHttpConnectProxyOptions
{
	/// <summary>Gets the address of the proxy.</summary>
	/// <value>A <see cref="DnsEndPoint"/> or an <see cref="IPEndPoint"/>.</value>
	public required EndPoint Proxy { get; init; }

	/// <summary>Gets the user name and password for the <c>Basic</c> scheme.</summary>
	/// <value>
	/// <see langword="null"/> sends none. They are sent after the proxy asks for them, once, and to this proxy only.
	/// <c>Basic</c> does not encrypt them: over plain TCP whoever is on the way can read them, which is logged once as a
	/// warning. Reach the proxy through a connector that encrypts, such as the TLS one, where that matters.
	/// </value>
	public NetworkCredential? Credential { get; init; }

	/// <summary>Gets or sets the length of the header section of an answer.</summary>
	/// <value>In bytes; 16 KiB by default. Interim answers before the final one count toward it.</value>
	// Gap FWD-G7.
	public int MaximumResponseHeaderLength { get; set; } = 16 * 1024;

	/// <summary>Gets or sets the time the proxy has to answer.</summary>
	/// <value>
	/// 30 seconds by default, from the start of the connection to the proxy to the tunnel, a second attempt included.
	/// </value>
	public TimeSpan HandshakeTimeout { get; set; } = TimeSpan.FromSeconds(30);

	/// <summary>Gets or sets the clock of the time limit.</summary>
	/// <value>The system clock by default.</value>
	public TimeProvider TimeProvider { get; set; } = TimeProvider.System;

	/// <summary>Gets or sets where the connector logs what it does.</summary>
	/// <value><see langword="null"/> logs nothing. No credential is logged.</value>
	public ILogger? Logger { get; set; }
}
