// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Client.Authentication;

namespace GoldBull.Ssh.Client.Connections;

/// <summary>
/// Makes connections to servers.
/// </summary>
/// <remarks>
/// <para>
/// A client has the algorithms, carrier and other features it was set up with. All members are safe to call from several
/// threads at once.
/// </para>
/// <para>
/// Specification: RFC 4253 section 4; RFC 4252 section 5.
/// </para>
/// </remarks>
public interface ISshClient
{
	/// <summary>Connects, checks the host key and authenticates.</summary>
	/// <param name="identity">The server, the user and the terms.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the connection, which the caller owns and disposes.</returns>
	/// <exception cref="SshCarrierException">Thrown when the server cannot be reached.</exception>
	/// <exception cref="SshHostKeyException">Thrown when the host key is refused.</exception>
	/// <exception cref="SshAuthenticationException">Thrown when authentication fails.</exception>
	/// <exception cref="SshDisconnectedException">
	/// Thrown when the connection ends before it is ready, the handshake timeout included.
	/// </exception>
	/// <exception cref="SshException">Thrown for any other failure.</exception>
	ValueTask<ISshConnection> ConnectAsync(SshConnectionIdentity identity, CancellationToken cancellationToken = default);
}
