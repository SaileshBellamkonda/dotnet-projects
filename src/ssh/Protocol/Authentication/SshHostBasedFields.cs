// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Authentication;

/// <summary>The fields of a <c>hostbased</c> request.</summary>
/// <remarks>Specification: RFC 4252 section 9.</remarks>
public sealed record SshHostBasedFields
{
	/// <summary>Gets the signature algorithm of the host key.</summary>
	/// <value>An algorithm name.</value>
	public required string Algorithm { get; init; }

	/// <summary>Gets the public host key blob of the client.</summary>
	/// <value>The blob of RFC 4253 section 6.6.</value>
	public required ReadOnlyMemory<byte> HostKey { get; init; }

	/// <summary>Gets the fully qualified name of the client host.</summary>
	/// <value>The name in US-ASCII.</value>
	public required string ClientHostName { get; init; }

	/// <summary>Gets the user name on the client host.</summary>
	/// <value>The name in UTF-8.</value>
	public required string ClientUserName { get; init; }

	/// <summary>Gets the signature of the client host.</summary>
	/// <value>Empty while the signed data is being built.</value>
	public ReadOnlyMemory<byte> Signature { get; init; }
}
