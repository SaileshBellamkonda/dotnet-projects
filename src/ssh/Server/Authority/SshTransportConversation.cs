// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

using GoldBull.Ssh.Protocol.Transport;

namespace GoldBull.Ssh.Server.Authority;

/// <summary>The conversation of an authority in the server's own process: the server transport itself.</summary>
/// <remarks>
/// <para>
/// Specification: RFC 4252 sections 4 to 6.
/// </para>
/// </remarks>
internal sealed class SshTransportConversation(SshTransport transport, EndPoint? remoteEndPoint) : ISshAuthorityConversation
{
	/// <inheritdoc />
	public EndPoint? RemoteEndPoint => remoteEndPoint;

	/// <inheritdoc />
	public SshTransportProtections Protection => transport.Protection;

	/// <inheritdoc />
	public ISshRegistry Registry => transport.Registry;

	/// <inheritdoc />
	public Task Closed => transport.Closed;

	/// <inheritdoc />
	public ValueTask<string> AcceptServiceAsync(CancellationToken cancellationToken = default) => transport.AcceptServiceAsync(cancellationToken);

	/// <inheritdoc />
	public ValueTask SendAsync(SshMessage message, CancellationToken cancellationToken = default) => transport.SendAsync(message, cancellationToken);

	/// <inheritdoc />
	public ValueTask<SshMessage> ReceiveAsync(CancellationToken cancellationToken = default) => transport.ReceiveAsync(cancellationToken);

	/// <inheritdoc />
	public ValueTask DisconnectAsync(SshDisconnectReason reason, string? description = null, CancellationToken cancellationToken = default) =>
		transport.DisconnectAsync(reason, description, cancellationToken);
}
