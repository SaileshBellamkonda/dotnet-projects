// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;

namespace GoldBull.Ssh.Carriers.WebSocket;

/// <summary>
/// Reaches servers through a WebSocket endpoint.
/// </summary>
/// <remarks>
/// <para>
/// The endpoint at the configured URL leads to one server, so the target of a connect does not change where the socket
/// goes. The host key still says which server answered.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public sealed class SshWebSocketCarrierConnector : ISshCarrierConnector
{
	/// <summary>The name of this layer in <see cref="SshCarrierException.Layer"/>.</summary>
	public const string LAYER_NAME = "websocket";

	/// <summary>
	/// Initializes a new instance of the <see cref="SshWebSocketCarrierConnector"/> class.
	/// </summary>
	/// <param name="options">The endpoint.</param>
	/// <exception cref="ArgumentException">
	/// Thrown when <paramref name="options"/> is <see langword="null"/>, or its URL is not a <c>ws</c> or <c>wss</c> one.
	/// </exception>
	public SshWebSocketCarrierConnector(SshWebSocketClientOptions options) => throw new NotImplementedException();

	/// <inheritdoc/>
	/// <exception cref="InvalidOperationException">
	/// Thrown, before anything is sent, when <see cref="SshWebSocketClientOptions.Configure"/> set a certificate
	/// validation callback.
	/// </exception>
	public ValueTask<ISshCarrier> ConnectAsync(EndPoint target, CancellationToken cancellationToken = default) => throw new NotImplementedException();
}
