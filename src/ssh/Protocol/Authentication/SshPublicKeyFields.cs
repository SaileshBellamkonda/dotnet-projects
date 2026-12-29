// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Authentication;

/// <summary>The algorithm, key and signature of a <c>publickey</c> request or of SSH_MSG_USERAUTH_PK_OK.</summary>
/// <remarks>Specification: RFC 4252 section 7.</remarks>
public sealed record SshPublicKeyFields
{
	/// <summary>Gets the signature algorithm.</summary>
	/// <value>An algorithm name such as <c>rsa-sha2-256</c>.</value>
	public required string Algorithm { get; init; }

	/// <summary>Gets the public key blob.</summary>
	/// <value>The blob of RFC 4253 section 6.6.</value>
	public required ReadOnlyMemory<byte> PublicKey { get; init; }

	/// <summary>Gets the signature.</summary>
	/// <value><see langword="null"/> for a query and for SSH_MSG_USERAUTH_PK_OK.</value>
	public ReadOnlyMemory<byte>? Signature { get; init; }
}
