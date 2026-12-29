// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Client.Connections;

namespace GoldBull.Ssh.Client.Pooling;

/// <summary>
/// Keeps connections for use again.
/// </summary>
/// <remarks>
/// <para>
/// A connection serves only callers with an equal <see cref="SshConnectionIdentity"/>; no policy can widen that. Callers
/// that wait for room are served in the order they came. A lost connection is discarded, and work that may have reached
/// the server is never repeated. All members are safe to call from several threads at once.
/// </para>
/// <para>
/// Before a connection is used again, the host key verifier of its identity is asked again about the keys the connection
/// trusted; the policy for unknown keys is not. When a key is revoked or rejected by now, the connection is disconnected,
/// with every lease and channel on it, and the caller gets another one. An unknown or changed key is no revocation. When
/// the verifier fails, or does not answer within the handshake timeout, the call fails and nothing is handed out. A
/// connection that no caller asks for is not looked up.
/// </para>
/// <para>
/// Disposing the pool closes its connections and channels within <see cref="SshPoolOptions.ShutdownTimeout"/>, after
/// which calls fail with <see cref="ObjectDisposedException"/>.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public interface ISshConnectionPool : IAsyncDisposable
{
	/// <summary>Lends a connection, making one when none can be used.</summary>
	/// <param name="identity">The server, the user and the terms.</param>
	/// <param name="cancellationToken">
	/// A <see cref="CancellationToken"/> to observe while waiting for the task to complete. A cancelled wait takes no
	/// place.
	/// </param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the lease, which the caller disposes to give it back.</returns>
	/// <exception cref="SshPoolExhaustedException">Thrown when no place came free within the rent timeout.</exception>
	/// <exception cref="SshException">
	/// Thrown when a connection had to be made and could not be, or the host key of one could not be looked up again.
	/// </exception>
	ValueTask<ISshConnectionLease> RentAsync(SshConnectionIdentity identity, CancellationToken cancellationToken = default);

	/// <summary>Opens a channel on a pooled connection, taking another connection when the server refuses one more.</summary>
	/// <param name="identity">The server, the user and the terms.</param>
	/// <param name="channelType">A registered channel type name or <c>name@domain</c>.</param>
	/// <param name="options">The settings of the channel, or <see langword="null"/> for the defaults.</param>
	/// <param name="cancellationToken">
	/// A <see cref="CancellationToken"/> to observe while waiting for the task to complete. A cancelled wait takes no
	/// place.
	/// </param>
	/// <returns>
	/// A <see cref="ValueTask{TResult}"/> that returns the channel, which the caller owns and disposes. Disposing it
	/// gives its place back.
	/// </returns>
	/// <exception cref="SshPoolExhaustedException">Thrown when no place came free within the rent timeout.</exception>
	/// <exception cref="SshChannelOpenException">Thrown when the server refuses the channel and no other connection can be taken.</exception>
	/// <exception cref="SshException">
	/// Thrown when a connection had to be made and could not be, or the host key of one could not be looked up again.
	/// </exception>
	ValueTask<ISshChannel> OpenChannelAsync(SshConnectionIdentity identity, string channelType, SshChannelOptions? options = null, CancellationToken cancellationToken = default);
}
