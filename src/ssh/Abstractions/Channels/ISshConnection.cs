// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Models;

namespace GoldBull.Ssh.Channels;

/// <summary>
/// An established connection, as both sides see it: what was agreed, and the means to open channels and send global
/// requests.
/// </summary>
/// <remarks>
/// <para>
/// All members are safe to call from several threads at once. Once the connection has ended, pending and later calls
/// fail with <see cref="SshDisconnectedException"/>.
/// </para>
/// <para>
/// Disposing it disconnects with reason BY_APPLICATION when it is still open and releases what it holds. Whoever made
/// the connection disposes it; a handler that is given one does not.
/// </para>
/// <para>
/// Specification: RFC 4253 sections 7.2, 9 and 11.1; RFC 4254 sections 4 and 5; RFC 8308 section 2.
/// </para>
/// </remarks>
public interface ISshConnection : IAsyncDisposable
{
	/// <summary>Gets a value that indicates which side this is.</summary>
	/// <value><see langword="true"/> on the server.</value>
	bool IsServer { get; }

	/// <summary>Gets the name of the authenticated user.</summary>
	/// <value>
	/// The name the connection was created with, which happens after user authentication; <see langword="null"/> when
	/// none was given.
	/// </value>
	string? UserName { get; }

	/// <summary>Gets the session identifier.</summary>
	/// <value>
	/// The exchange hash of the first key exchange. It stays the same while the connection lasts, is not secret and is
	/// never written to.
	/// </value>
	ReadOnlyMemory<byte> SessionId { get; }

	/// <summary>Gets the algorithms in use.</summary>
	/// <value>Those of the latest key exchange.</value>
	SshNegotiatedAlgorithms Algorithms { get; }

	/// <summary>Gets the extensions the peer sent.</summary>
	/// <value>
	/// Name and value of the latest extension information message, unknown names included; empty when the peer sent
	/// none. The values are untrusted.
	/// </value>
	IReadOnlyDictionary<string, ReadOnlyMemory<byte>> PeerExtensions { get; }

	/// <summary>Gets a task that completes when the connection has ended.</summary>
	/// <value>It does not fail; the reason is carried by the failures of calls on the connection.</value>
	Task Closed { get; }

	/// <summary>Opens a channel.</summary>
	/// <param name="channelType">A registered channel type name or <c>name@domain</c>.</param>
	/// <param name="options">The settings of the channel, or <see langword="null"/> for the defaults.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="ValueTask{TResult}"/> that returns the open channel, which the caller owns and disposes.
	/// </returns>
	/// <exception cref="SshChannelOpenException">Thrown when the peer or a local limit refuses the channel.</exception>
	ValueTask<ISshChannel> OpenChannelAsync(string channelType, SshChannelOptions? options = null, CancellationToken cancellationToken = default);

	/// <summary>Sends a global request.</summary>
	/// <remarks>
	/// A connection of a client records a request that asks the server to listen as it records a forwarding of its own,
	/// and does not send one it cannot record.
	/// </remarks>
	/// <param name="request">The request.</param>
	/// <param name="cancellationToken">
	/// A <see cref="CancellationToken"/> to observe while waiting for the task to complete. Cancelling stops the wait;
	/// the request can still be carried out.
	/// </param>
	/// <returns>
	/// A <see cref="ValueTask{TResult}"/> that returns the peer's reply. Without <see cref="SshRequest.WantReply"/> it
	/// completes once the request is accepted for sending, with success and no data.
	/// </returns>
	ValueTask<SshRequestReply> SendGlobalRequestAsync(SshRequest request, CancellationToken cancellationToken = default);

	/// <summary>Exchanges new keys. An exchange that is already running serves the call.</summary>
	/// <param name="cancellationToken">
	/// A <see cref="CancellationToken"/> to observe while waiting for the task to complete. Cancelling stops the wait;
	/// the exchange goes on.
	/// </param>
	/// <returns>A <see cref="ValueTask"/> that completes when both directions use the new keys.</returns>
	/// <exception cref="SshDisconnectedException">Thrown when the connection has ended, a failed exchange included.</exception>
	ValueTask RequestKeyExchangeAsync(CancellationToken cancellationToken = default);

	/// <summary>Ends the connection. Ending one that has ended does nothing.</summary>
	/// <param name="reason">The reason code the peer is given.</param>
	/// <param name="description">
	/// Text for the peer, or <see langword="null"/> for none. It crosses to the peer as it is, so it holds no secret.
	/// </param>
	/// <param name="cancellationToken">
	/// A <see cref="CancellationToken"/> to observe while waiting for the task to complete. Cancelling stops the wait to
	/// send the message; the connection still ends.
	/// </param>
	/// <returns>A <see cref="ValueTask"/> that completes when the connection is closed.</returns>
	ValueTask DisconnectAsync(SshDisconnectReason reason = SshDisconnectReason.ByApplication, string? description = null, CancellationToken cancellationToken = default);
}
