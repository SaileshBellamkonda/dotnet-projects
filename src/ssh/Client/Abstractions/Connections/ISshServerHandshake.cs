// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Client.Authentication;

namespace GoldBull.Ssh.Client.Connections;

/// <summary>
/// A connection whose server is known by its host key and that has not authenticated yet.
/// </summary>
/// <remarks>
/// <para>
/// Disposing it closes the connection, unless <see cref="AuthenticateAsync"/> returned it.
/// </para>
/// <para>
/// Specification: RFC 4252 section 5.
/// </para>
/// </remarks>
public interface ISshServerHandshake : IAsyncDisposable
{
	/// <summary>Gets the server that was found.</summary>
	/// <value>The entry, as it was given, whose host trust accepted the key.</value>
	SshConnectionIdentity Server { get; }

	/// <summary>Authenticates as the user of the entry, with its credentials and no others.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the connection, which the caller owns and disposes.</returns>
	/// <exception cref="InvalidOperationException">Thrown when it was called before.</exception>
	/// <exception cref="ObjectDisposedException">Thrown when the handshake is disposed.</exception>
	/// <exception cref="SshAuthenticationException">Thrown when authentication fails.</exception>
	/// <exception cref="SshDisconnectedException">
	/// Thrown when the connection ends before it is ready, the authentication timeout included.
	/// </exception>
	/// <exception cref="SshException">Thrown for any other failure. After a failure the connection is closed.</exception>
	ValueTask<ISshConnection> AuthenticateAsync(CancellationToken cancellationToken = default);
}
