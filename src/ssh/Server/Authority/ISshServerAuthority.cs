// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

using GoldBull.Ssh.Server.Authorization;

#pragma warning disable GBSSH007 // The proof of host keys serves the experimental rotation hook.

namespace GoldBull.Ssh.Server.Authority;

/// <summary>
/// The part of one server connection that holds the host keys and takes the decisions: it runs the server side of every
/// key exchange, authenticates the user and holds the login record.
/// </summary>
/// <remarks>
/// <para>
/// The protocol side reads and writes the network and passes on what it read. It never gives the authority a session
/// identifier, a login record or bytes to sign, and it holds no flag that says that somebody has logged in. To the
/// authority a connection is a byte stream, seen as an <see cref="ISshAuthorityConversation"/> once the transport is up,
/// and an address that was reported when the authority was made.
/// </para>
/// <para>
/// Specification: RFC 4252 sections 5 and 7; RFC 4253 sections 7 and 8.
/// </para>
/// </remarks>
internal interface ISshServerAuthority :
	ISshServerKeyExchangeAuthority,
	ISshHostKeyProver,
	ISshServerProgramAuthority,
	ISshServerForwardingAuthority,
	ISshServerStreamAuthority,
	IDisposable
{
	/// <summary>Gets where the connection stands.</summary>
	/// <value>Read from the authority, which alone changes it.</value>
	SshAuthorityState State { get; }

	/// <summary>Gets the login record: the user, the methods, the key fingerprints and the key restrictions.</summary>
	/// <value><see langword="null"/> until somebody has logged in.</value>
	SshAuthenticatedUser? User { get; }

	/// <summary>Gets the public host keys of the connection.</summary>
	/// <value>Nothing that signs is given out.</value>
	IReadOnlyList<SshPublicKey> HostPublicKeys { get; }

	/// <summary>Gets the client's address as it was reported when the authority was made.</summary>
	/// <value>Reported by what accepted the connection, not proved; <see langword="null"/> when there is none.</value>
	EndPoint? ReportedRemoteEndPoint { get; }

	/// <summary>Runs user authentication over the connection, once, after the first key exchange.</summary>
	/// <param name="conversation">What the protocol side reads and writes for the authority.</param>
	/// <param name="loggedIn">What to tell of the login before the client learns of it; it has to return at once.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns a copy of the login record.</returns>
	/// <exception cref="InvalidOperationException">
	/// Thrown when the request is out of state: before the first key exchange, a second time, or while closing.
	/// </exception>
	/// <exception cref="SshException">Thrown when nobody logged in.</exception>
	Task<SshAuthenticatedUser> AuthenticateAsync(
		ISshAuthorityConversation conversation,
		Action<SshAuthenticatedUser>? loggedIn,
		CancellationToken cancellationToken = default);

	/// <summary>Moves the connection to <see cref="SshAuthorityState.Closing"/>.</summary>
	void Close();
}
