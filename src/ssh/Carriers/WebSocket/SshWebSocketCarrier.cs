// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable CA1065 // The stub has no behaviour yet, so its properties throw.

using System.Net;
using System.Net.WebSockets;

namespace GoldBull.Ssh.Carriers.WebSocket;

/// <summary>
/// SSH over an open WebSocket.
/// </summary>
/// <remarks>
/// <para>
/// The SSH bytes travel in binary messages whose boundaries and fragments carry no meaning. A close frame ends the
/// stream; a text message closes the carrier and fails the pending read with an <see cref="IOException"/>.
/// </para>
/// <para>
/// A server wraps the socket that its host accepted. A client uses <see cref="SshWebSocketCarrierConnector"/>.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed class SshWebSocketCarrier : ISshCarrier
{
	/// <summary>
	/// Initializes a new instance of the <see cref="SshWebSocketCarrier"/> class.
	/// </summary>
	/// <param name="webSocket">The open socket, which the carrier takes over.</param>
	/// <param name="remoteEndPoint">The address of the peer, when the host knows it.</param>
	/// <param name="localEndPoint">The address of this end, when the host knows it.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="webSocket"/> is <see langword="null"/>.</exception>
	public SshWebSocketCarrier(System.Net.WebSockets.WebSocket webSocket, EndPoint? remoteEndPoint = null, EndPoint? localEndPoint = null) => throw new NotImplementedException();

	/// <inheritdoc/>
	public Stream Stream => throw new NotImplementedException();

	/// <inheritdoc/>
	public EndPoint? RemoteEndPoint => throw new NotImplementedException();

	/// <inheritdoc/>
	public EndPoint? LocalEndPoint => throw new NotImplementedException();

	/// <inheritdoc/>
	public ValueTask CompleteWritesAsync(CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <inheritdoc/>
	public ValueTask DisposeAsync() => throw new NotImplementedException();
}
