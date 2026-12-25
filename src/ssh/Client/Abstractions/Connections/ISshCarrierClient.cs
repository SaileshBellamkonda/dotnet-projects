// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Client.Authentication;

namespace GoldBull.Ssh.Client.Connections;

/// <summary>
/// Runs a client over a carrier that is already connected, where only the host key tells which server is at the other
/// end, as when the server opened the connection.
/// </summary>
/// <remarks>
/// <para>
/// A client registered in a container has it beside <see cref="ISshClient"/>, under the same name, with the same
/// algorithms, limits and settings. All members are safe to call from several threads at once.
/// </para>
/// <para>
/// Specification: RFC 4251 section 4.1; RFC 4253 section 7; RFC 8071 section 3.1.
/// </para>
/// </remarks>
public interface ISshCarrierClient
{
	/// <summary>Runs the first key exchange and finds the server among the given ones by its host key.</summary>
	/// <remarks>
	/// <para>
	/// Nothing about a user is sent. The entries are asked in their order, each through its
	/// <see cref="SshHostTrust.Verifier"/> with its own host name and port, and the first that trusts the key is the
	/// server. An unknown key is never accepted: neither <see cref="SshHostTrust.UnknownKeys"/> nor a policy registered
	/// with the client is asked. When no entry trusts the key, the failure carries the gravest answer that was given:
	/// revoked, then rejected, then changed, then unknown.
	/// </para>
	/// <para>
	/// The server has to prove the key by signing the key exchange; a key exchange that proves the server in another
	/// way is refused. A later key exchange of the connection is judged by the verifier of the entry that was found.
	/// </para>
	/// </remarks>
	/// <param name="carrier">The connected carrier; it is taken over, also when the call fails.</param>
	/// <param name="servers">
	/// The servers it can be. Each needs a <see cref="SshConnectionIdentity.HostTrust"/> and its own
	/// <see cref="SshConnectionIdentity.Credentials"/>; its <see cref="SshConnectionIdentity.CarrierConnector"/> is not
	/// used. With none, every key is unknown.
	/// </param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="ValueTask{TResult}"/> that returns the key exchange with the server that was found, which the caller
	/// owns and disposes.
	/// </returns>
	/// <exception cref="ArgumentException">Thrown when an entry is incomplete.</exception>
	/// <exception cref="SshHostKeyException">
	/// Thrown when no entry trusts the key. Its host name is empty unless an entry said that the key changed, was
	/// revoked or was rejected.
	/// </exception>
	/// <exception cref="SshDisconnectedException">
	/// Thrown when the connection ends before the key exchange is done, the handshake timeout included.
	/// </exception>
	/// <exception cref="SshException">Thrown for any other failure.</exception>
	ValueTask<ISshServerHandshake> HandshakeAsync(
		ISshCarrier carrier,
		IReadOnlyList<SshConnectionIdentity> servers,
		CancellationToken cancellationToken = default);
}
