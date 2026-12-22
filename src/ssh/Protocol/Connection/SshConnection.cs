// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Protocol.Transport;

namespace GoldBull.Ssh.Protocol.Connection;

/// <summary>
/// The connection protocol of one side, client or server, over an authenticated transport: channels, flow control,
/// channel requests and global requests.
/// </summary>
/// <remarks>
/// <para>
/// The connection receives from the transport on its own, so no caller has to pump it. A violation by the peer
/// disconnects with the matching reason; the pending and later calls then throw <see cref="SshDisconnectedException"/>.
/// </para>
/// <para>
/// The connection does not authenticate. <c>Ssh.Client</c> and <c>Ssh.Server</c> do that on the transport, then start
/// the connection with the authenticated user in <see cref="SshConnectionOptions.UserName"/>.
/// </para>
/// <para>
/// A client refuses the <c>session</c> channels a server opens. On a session channel at most one of <c>shell</c>,
/// <c>exec</c> and <c>subsystem</c> succeeds.
/// </para>
/// <para>
/// Specification: RFC 4254 sections 4 to 6; RFC 8308 sections 3.3 and 3.4.
/// </para>
/// </remarks>
public sealed class SshConnection : ISshConnection
{
	private SshConnection() => throw new NotImplementedException();

	/// <inheritdoc/>
	public bool IsServer { get; }

	/// <inheritdoc/>
	public string? UserName { get; }

	/// <inheritdoc/>
	public ReadOnlyMemory<byte> SessionId { get; }

	/// <inheritdoc/>
	public SshNegotiatedAlgorithms Algorithms { get; }

	/// <inheritdoc/>
	public IReadOnlyDictionary<string, ReadOnlyMemory<byte>> PeerExtensions { get; }

	/// <inheritdoc/>
	public Task Closed { get; }

	/// <summary>Starts the connection protocol on a transport whose user authentication has ended.</summary>
	/// <param name="transport">The authenticated transport; the connection owns it from here on.</param>
	/// <param name="options">What to do with the channels and requests of the peer.</param>
	/// <returns>The running connection.</returns>
	/// <exception cref="ArgumentException">Thrown when the options cannot be used.</exception>
	public static SshConnection Start(SshTransport transport, SshConnectionOptions options) => throw new NotImplementedException();

	/// <inheritdoc/>
	public ValueTask<ISshChannel> OpenChannelAsync(string channelType, SshChannelOptions? options = null, CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <inheritdoc/>
	public ValueTask<SshRequestReply> SendGlobalRequestAsync(SshRequest request, CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <inheritdoc/>
	public ValueTask RequestKeyExchangeAsync(CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <inheritdoc/>
	public ValueTask DisconnectAsync(SshDisconnectReason reason = SshDisconnectReason.ByApplication, string? description = null, CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <inheritdoc/>
	public ValueTask DisposeAsync() => throw new NotImplementedException();
}
