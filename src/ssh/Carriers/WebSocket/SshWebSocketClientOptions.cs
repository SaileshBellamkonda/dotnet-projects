// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.WebSockets;

namespace GoldBull.Ssh.Carriers.WebSocket;

/// <summary>
/// The WebSocket endpoint that a server is reached through.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed class SshWebSocketClientOptions
{
	/// <summary>Gets the URL of the endpoint.</summary>
	/// <value>A <c>wss</c> or <c>ws</c> URL.</value>
	public required Uri Address { get; init; }

	/// <summary>Gets or sets what changes the socket before it connects, such as headers, a proxy or client certificates.</summary>
	/// <value>
	/// <see langword="null"/> keeps the defaults. The certificate of the endpoint is always validated by .NET: a
	/// connect is refused when this sets <see cref="ClientWebSocketOptions.RemoteCertificateValidationCallback"/>.
	/// </value>
	public Action<ClientWebSocketOptions>? Configure { get; set; }
}
