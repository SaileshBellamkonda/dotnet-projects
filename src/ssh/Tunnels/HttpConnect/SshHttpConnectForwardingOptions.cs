// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Tunnels.HttpConnect;

/// <summary>
/// The settings of a local HTTP CONNECT endpoint.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 9110 sections 9.3.6 and 11.7.
/// </para>
/// </remarks>
public sealed class SshHttpConnectForwardingOptions
{
	/// <summary>Gets or sets where the endpoint listens.</summary>
	/// <value>
	/// <c>localhost</c> and a free port by default. An address other than a loopback one needs an authenticator.
	/// </value>
	public SshForwardingEndpoint Binding { get; set; } = new("localhost", 0);

	/// <summary>Gets or sets the proxy authentication.</summary>
	/// <value>
	/// <see langword="null"/> serves every client; otherwise a request has to pass it. There is one, not a collection as
	/// for SOCKS5: the client picks the scheme, so one authenticator can list several in its challenge and judge
	/// whichever is used, while a SOCKS5 endpoint picks the method itself and needs to know each.
	/// </value>
	public ISshHttpConnectAuthenticator? Authenticator { get; set; }

	/// <summary>Gets the targets a client can ask for.</summary>
	/// <value>
	/// Empty by default, which leaves the decision to the server's forwarding policies; otherwise any other target gets
	/// status 403. Host names are compared as written, without regard to case, and a name is not resolved, so an address
	/// does not match a name that stands for it.
	/// </value>
	public ICollection<SshForwardingEndpoint> AllowedTargets { get; } = [];

	/// <summary>Gets or sets the length of the header section of a request.</summary>
	/// <value>In bytes; 16 KiB by default. A longer one gets status 431.</value>
	public int MaximumRequestHeaderLength { get; set; } = 16 * 1024;

	/// <summary>Gets or sets the time a client has to send its request.</summary>
	/// <value>30 seconds by default.</value>
	public TimeSpan HandshakeTimeout { get; set; } = TimeSpan.FromSeconds(30);

	/// <summary>Gets or sets the number of clients that can be in their handshake or wait for their channel at once.</summary>
	/// <value>128 by default; a client beyond it is closed at once. Tunnels that are open do not count.</value>
	public int MaximumPendingClients { get; set; } = 128;

	/// <summary>Gets or sets the clock of the time limits.</summary>
	/// <value>The system clock by default.</value>
	public TimeProvider TimeProvider { get; set; } = TimeProvider.System;

	/// <summary>Gets or sets where the endpoint logs what it does.</summary>
	/// <value><see langword="null"/> logs nothing. No credential or forwarded byte is logged.</value>
	public ILogger? Logger { get; set; }
}
