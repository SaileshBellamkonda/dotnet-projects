// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Signatures;

/// <summary>
/// What a verifier expects and trusts.
/// </summary>
/// <remarks>
/// <para>
/// The key inside a signature file only says which key made it. It is accepted when it is one of the trusted keys.
/// </para>
/// <para>
/// The trusted keys say whose signature is wanted: list the keys of the expected signer only, not of everybody the
/// application knows, or a signature of one is taken for a signature of another.
/// </para>
/// <para>
/// Specification: draft-ietf-sshm-sshsig-format-00 sections 4 and 7.
/// </para>
/// </remarks>
public sealed class SshSignatureFileVerificationOptions
{
	/// <summary>Gets the namespace the signature must be for.</summary>
	/// <value>Never empty.</value>
	public required string Namespace { get; init; }

	/// <summary>Gets the keys that are trusted.</summary>
	/// <value>With none, no signature is accepted.</value>
	public required IReadOnlyList<SshPublicKey> TrustedKeys { get; init; }

	/// <summary>Gets the signature algorithms that are accepted.</summary>
	/// <value>Algorithm names; <c>ssh-rsa</c> and <c>x509v3-ssh-rsa</c>, which hash with SHA-1, are never accepted.</value>
	public required IReadOnlyList<string> Algorithms { get; init; }

	/// <summary>Gets the algorithms that verify.</summary>
	/// <value><see langword="null"/> takes the ones the libraries bring.</value>
	public ISshRegistry? Registry { get; init; }
}
