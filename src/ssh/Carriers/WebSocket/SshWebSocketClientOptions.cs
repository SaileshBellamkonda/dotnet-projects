// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.WebSockets;
using System.Security.Cryptography.X509Certificates;

using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Carriers.WebSocket;

/// <summary>
/// The WebSocket endpoint that a server is reached through.
/// </summary>
/// <remarks>
/// <para>
/// The certificate of a <c>wss</c> endpoint is always validated. It has to be in its validity period, name the host of
/// the URL and chain to a trusted root; no setting accepts any certificate. The host key of SSH is verified as well.
/// </para>
/// <para>
/// A connector takes a copy of these settings when it is made. The certificates stay the caller's, who keeps them as long
/// as the connector is used and disposes them.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed class SshWebSocketClientOptions
{
	/// <summary>Gets the URL of the endpoint.</summary>
	/// <value>
	/// A <c>wss</c> or <c>ws</c> URL. It is never logged, so it can carry a token. <c>ws</c> does not encrypt, so a
	/// credential sent with it can be read on the way; the connector logs one warning then.
	/// </value>
	public required Uri Address { get; init; }

	/// <summary>Gets or sets what changes the socket before it connects, such as headers, a proxy or client certificates.</summary>
	/// <value>
	/// <see langword="null"/> keeps the defaults. It runs for every connect. A connect is refused when this sets
	/// <see cref="ClientWebSocketOptions.RemoteCertificateValidationCallback"/>.
	/// </value>
	public Action<ClientWebSocketOptions>? Configure { get; set; }

	/// <summary>Gets the roots the certificate of the endpoint can chain to.</summary>
	/// <value>Empty by default, which trusts the roots of the system; otherwise only these.</value>
	public X509Certificate2Collection TrustedRoots { get; } = [];

	/// <summary>Gets or sets how revocation of the endpoint's certificate is checked.</summary>
	/// <value>
	/// <see cref="X509RevocationMode.Online"/> by default, which also refuses a certificate whose status cannot be found out.
	/// </value>
	public X509RevocationMode RevocationMode { get; set; } = X509RevocationMode.Online;

	/// <summary>Gets or sets the time the connect has, up to the upgrade.</summary>
	/// <value>30 seconds by default.</value>
	public TimeSpan HandshakeTimeout { get; set; } = TimeSpan.FromSeconds(30);

	/// <summary>Gets or sets the clock of the time limit.</summary>
	/// <value>The system clock by default.</value>
	public TimeProvider TimeProvider { get; set; } = TimeProvider.System;

	/// <summary>Gets or sets where the connector logs what it does.</summary>
	/// <value><see langword="null"/> logs nothing. No URL, header or host name is logged.</value>
	public ILogger? Logger { get; set; }
}
