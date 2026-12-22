// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Authentication;

/// <summary>
/// A key a client offers for a user.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4252 section 7.
/// </para>
/// </remarks>
public sealed class SshPublicKeyAttempt
{
	/// <summary>Gets the user.</summary>
	/// <value>Untrusted until the request passed.</value>
	public required string UserName { get; init; }

	/// <summary>Gets the offered key.</summary>
	/// <value>The public key.</value>
	public required SshPublicKey PublicKey { get; init; }

	/// <summary>Gets the signature algorithm of the request.</summary>
	/// <value>The algorithm name.</value>
	public required string Algorithm { get; init; }

	/// <summary>Gets the address of the client.</summary>
	/// <value><see langword="null"/> when the carrier has none.</value>
	public EndPoint? RemoteEndPoint { get; init; }

	/// <summary>Gets a value that indicates whether the client only asks and has not signed.</summary>
	/// <value><see langword="true"/> for a query, which proves nothing about the client.</value>
	public bool IsQuery { get; init; }
}
