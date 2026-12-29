// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.PublicKeys;

/// <summary>
/// A certificate kept for a user in a namespace.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 7076 sections 3.3 and 4.
/// </para>
/// </remarks>
public sealed class SshPublicKeyCertificate
{
	/// <summary>Gets the certificate format.</summary>
	/// <value>The format's name.</value>
	public required string Format { get; init; }

	/// <summary>Gets the certificate.</summary>
	/// <value>The bytes, as the format defines them.</value>
	public required ReadOnlyMemory<byte> Blob { get; init; }

	/// <summary>Gets the namespace.</summary>
	/// <value>At most 300 characters; the default is <c>ssh</c>.</value>
	public string Namespace { get; init; } = SshPublicKeySubsystemNames.DEFAULT_NAMESPACE;

	/// <summary>Gets the other attributes.</summary>
	/// <value>The attributes, without the namespace.</value>
	public IReadOnlyList<SshAuthorizedKeyOption> Attributes { get; init; } = [];
}
