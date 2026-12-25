// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Tunnels.Socks5;

/// <summary>
/// The settings of a local SOCKS5 endpoint.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 1928 sections 3 and 4; RFC 1929 section 2.
/// </para>
/// </remarks>
public sealed class SshSocks5ForwardingOptions
{
	/// <summary>Gets or sets where the endpoint listens.</summary>
	/// <value>
	/// <c>localhost</c> and a free port by default. An address other than a loopback one needs an authenticator.
	/// </value>
	public SshForwardingEndpoint Binding { get; set; } = new("localhost", 0);

	/// <summary>Gets the methods a client can authenticate by.</summary>
	/// <value>Empty by default, which serves clients without authentication; otherwise a client has to use one of them.</value>
	public ICollection<ISshSocks5Authenticator> Authenticators { get; } = [];

	/// <summary>Gets or sets the time a client has to finish its greeting, authentication and request.</summary>
	/// <value>30 seconds by default.</value>
	// Gap FWD-G6.
	public TimeSpan HandshakeTimeout { get; set; } = TimeSpan.FromSeconds(30);

	/// <summary>Gets or sets the number of clients that can be in their handshake or wait for their channel at once.</summary>
	/// <value>128 by default; a client beyond it is closed at once. Connections that are forwarded do not count.</value>
	public int MaximumPendingClients { get; set; } = 128;

	/// <summary>Gets or sets the clock of the time limits and of the delay before a password is refused.</summary>
	/// <value>The system clock by default.</value>
	public TimeProvider TimeProvider { get; set; } = TimeProvider.System;

	/// <summary>Gets or sets where the endpoint logs what it does.</summary>
	/// <value><see langword="null"/> logs nothing. No credential or forwarded byte is logged.</value>
	public ILogger? Logger { get; set; }
}
