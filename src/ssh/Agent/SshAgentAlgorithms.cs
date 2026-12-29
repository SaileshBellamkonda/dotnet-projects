// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Agent;

/// <summary>What the agent protocol needs to know of algorithm names: those of certificates and those of RSA.</summary>
/// <remarks>
/// <para>
/// The certificate names are those of the certificate draft and of the vendor form it equals. They are only names here:
/// a certificate is read by the key types a consumer adds. A signature made for a certificate algorithm names the plain
/// algorithm, and for RSA a flag of the request chooses it. RFC 9987 states the flags for <c>ssh-rsa</c> keys; they are
/// taken for RSA certificates too, which sign by the rules of the plain key and would otherwise have SHA-1 only.
/// </para>
/// <para>
/// Specification: RFC 9987 section 5.6.1; draft-ietf-sshm-cert-03 sections 2.1.5 and 3.2
/// (https://datatracker.ietf.org/doc/draft-ietf-sshm-cert/).
/// </para>
/// </remarks>
internal static class SshAgentAlgorithms
{
	private const string CERTIFICATE = "-cert";
	private const string VENDOR_RSA_CERTIFICATE = "ssh-rsa-cert-v01@openssh.com";

	private static readonly string _vendorCertificate = VENDOR_RSA_CERTIFICATE[SshPublicKeyAlgorithmNames.SSH_RSA_KEY_TYPE.Length..];

	/// <summary>Says whether a key type is <c>ssh-rsa</c> or a certificate of one.</summary>
	public static bool IsRsa(string keyType) => keyType == SshPublicKeyAlgorithmNames.SSH_RSA_KEY_TYPE
		|| keyType == SshPublicKeyAlgorithmNames.SSH_RSA_KEY_TYPE + CERTIFICATE
		|| keyType == VENDOR_RSA_CERTIFICATE;

	/// <summary>Gets the SHA-2 algorithm of an RSA key type: the SHA-256 or SHA-512 name in the form of the type.</summary>
	/// <param name="algorithm">The plain name.</param>
	/// <param name="keyType">A type <see cref="IsRsa"/> accepts.</param>
	public static string Named(string algorithm, string keyType) => algorithm + keyType[SshPublicKeyAlgorithmNames.SSH_RSA_KEY_TYPE.Length..];

	/// <summary>Gets the name a signature of <paramref name="algorithm"/> carries: that of the plain algorithm.</summary>
	public static string SignatureName(string algorithm) =>
		algorithm.EndsWith(_vendorCertificate, StringComparison.Ordinal) ? algorithm[..^_vendorCertificate.Length]
			: algorithm.EndsWith(CERTIFICATE, StringComparison.Ordinal) ? algorithm[..^CERTIFICATE.Length]
			: algorithm;

	/// <summary>Gets the flag of a sign request for an algorithm, zero where none is set.</summary>
	public static uint Flag(string algorithm)
	{
		return SignatureName(algorithm) switch
		{
			SshPublicKeyAlgorithmNames.RSA_SHA2_256 => SshAgentMessages.RSA_SHA2_256_FLAG,
			SshPublicKeyAlgorithmNames.RSA_SHA2_512 => SshAgentMessages.RSA_SHA2_512_FLAG,
			_ => 0,
		};
	}
}
