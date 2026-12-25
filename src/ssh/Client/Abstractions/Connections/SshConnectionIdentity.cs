// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Client.Authentication;

namespace GoldBull.Ssh.Client.Connections;

/// <summary>
/// Which server a connection goes to, as whom and on what terms. It is what a caller connects with and what pooled
/// connections are told apart by.
/// </summary>
/// <remarks>
/// <para>
/// Two identities are equal when the host names and user names are equal character by character, the ports are equal and
/// the <see cref="Credentials"/>, <see cref="HostTrust"/>, <see cref="ExpectedHostKey"/> and
/// <see cref="CarrierConnector"/> are the same instances. A connection is shared only between equal identities. Names that resolve to one address are not merged.
/// </para>
/// <para>
/// Each named client has a pool of its own: equal identities share a connection within one client only.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed record SshConnectionIdentity
{
	/// <summary>Gets the name or address of the server.</summary>
	/// <value>It is also the name the host key is checked for.</value>
	public required string HostName { get; init; }

	/// <summary>Gets the port of the server.</summary>
	/// <value>22 by default.</value>
	public int Port { get; init; } = 22;

	/// <summary>Gets the user that authenticates.</summary>
	/// <value>The user name.</value>
	public required string UserName { get; init; }

	/// <summary>Gets the credentials.</summary>
	/// <value>
	/// <see langword="null"/> to use the authentication methods registered with the client, which are tried in the order
	/// they were added; one that is removed and added again moves to the end.
	/// </value>
	public SshCredentialSet? Credentials { get; init; }

	/// <summary>Gets how the host key is judged.</summary>
	/// <value><see langword="null"/> to use what is registered with the client.</value>
	public SshHostTrust? HostTrust { get; init; }

	/// <summary>Gets the one host key the server has to prove.</summary>
	/// <value>
	/// <see langword="null"/> by default. When set, the first key exchange must be signed with this key, on top of what
	/// <see cref="HostTrust"/> or the registered verifier decide. Another key, and a key exchange that proves no host key,
	/// fail the connect with <see cref="SshHostKeyException"/> before a credential is sent.
	/// </value>
	public SshPublicKey? ExpectedHostKey { get; init; }

	/// <summary>Gets what opens the carrier to the server, such as the way through a jump host.</summary>
	/// <value>
	/// <see langword="null"/> to use the carrier connector registered with the client. The caller keeps owning it, and it
	/// is used again for every connection of this identity, a reconnect included.
	/// </value>
	public ISshCarrierConnector? CarrierConnector { get; init; }
}
