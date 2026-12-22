// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Authentication;

/// <summary>
/// A request to authenticate by the key of the client's host.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4252 section 9.
/// </para>
/// </remarks>
public sealed class SshHostBasedAttempt
{
	/// <summary>Gets the user to log in as.</summary>
	/// <value>Untrusted until the request passed.</value>
	public required string UserName { get; init; }

	/// <summary>Gets the name of the client host.</summary>
	/// <value>As the client sent it.</value>
	public required string ClientHostName { get; init; }

	/// <summary>Gets the user on the client host.</summary>
	/// <value>As the client sent it.</value>
	public required string ClientUserName { get; init; }

	/// <summary>Gets the host key of the client host.</summary>
	/// <value>The public key.</value>
	public required SshPublicKey HostKey { get; init; }

	/// <summary>Gets the signature algorithm of the request.</summary>
	/// <value>The algorithm name.</value>
	public required string Algorithm { get; init; }

	/// <summary>Gets the address of the client.</summary>
	/// <value><see langword="null"/> when the carrier has none.</value>
	public EndPoint? RemoteEndPoint { get; init; }
}
