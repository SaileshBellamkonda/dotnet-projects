// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

namespace GoldBull.Ssh.Signatures;

/// <summary>
/// What an accepted signature file says.
/// </summary>
/// <remarks>
/// <para>
/// Specification: draft-ietf-sshm-sshsig-format-00 section 4.
/// </para>
/// </remarks>
public sealed class SshSignatureFileInfo
{
	/// <summary>Gets the key that signed.</summary>
	/// <value>One of the trusted keys.</value>
	public required SshPublicKey PublicKey { get; init; }

	/// <summary>Gets what the signature is for.</summary>
	/// <value>The expected namespace.</value>
	public required string Namespace { get; init; }

	/// <summary>Gets the signature algorithm.</summary>
	/// <value>One of the accepted names.</value>
	public required string Algorithm { get; init; }

	/// <summary>Gets the hash of the data.</summary>
	/// <value>SHA-256 or SHA-512.</value>
	public required HashAlgorithmName HashAlgorithm { get; init; }
}
