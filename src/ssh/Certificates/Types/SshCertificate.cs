// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable CA1065 // The stub has no behaviour yet, so its properties throw.

namespace GoldBull.Ssh.Certificates.Types;

/// <summary>
/// A parsed certificate.
/// </summary>
/// <remarks>
/// <para>
/// Parsing checks the form only. Nothing here says that the certificate is valid or trusted: the verifiers decide that.
/// </para>
/// <para>
/// Specification: draft-ietf-sshm-cert-03 sections 2.1 and 2.2.
/// </para>
/// </remarks>
public sealed class SshCertificate
{
	private SshCertificate()
	{
	}

	/// <summary>Gets the certificate as a public key.</summary>
	/// <value>Its type is the certificate type and its blob the whole certificate.</value>
	public SshPublicKey PublicKey => throw new NotImplementedException();

	/// <summary>Gets the certified key.</summary>
	/// <value>The plain public key.</value>
	public SshPublicKey SubjectKey => throw new NotImplementedException();

	/// <summary>Gets the nonce.</summary>
	/// <value>At least 16 bytes.</value>
	public ReadOnlyMemory<byte> Nonce => throw new NotImplementedException();

	/// <summary>Gets the serial number.</summary>
	/// <value>The number the authority gave.</value>
	public ulong Serial => throw new NotImplementedException();

	/// <summary>Gets what the certificate identifies.</summary>
	/// <value>A user or a host.</value>
	public SshCertificateRole Role => throw new NotImplementedException();

	/// <summary>Gets the identifier for logs.</summary>
	/// <value>Free text of the authority.</value>
	public string Identifier => throw new NotImplementedException();

	/// <summary>Gets the principals: user names or host names.</summary>
	/// <value>In the order of the certificate.</value>
	public IReadOnlyList<string> Principals => throw new NotImplementedException();

	/// <summary>Gets when the certificate starts to be valid.</summary>
	/// <value>In seconds since 1970; valid from this second on.</value>
	public ulong ValidAfter => throw new NotImplementedException();

	/// <summary>Gets when the certificate ends.</summary>
	/// <value>In seconds since 1970; not valid from this second on, and all one bits never ends.</value>
	public ulong ValidBefore => throw new NotImplementedException();

	/// <summary>Gets the critical options.</summary>
	/// <value>Sorted by name.</value>
	public IReadOnlyList<SshCertificateOption> CriticalOptions => throw new NotImplementedException();

	/// <summary>Gets the extensions.</summary>
	/// <value>Sorted by name.</value>
	public IReadOnlyList<SshCertificateOption> Extensions => throw new NotImplementedException();

	/// <summary>Gets the key of the authority.</summary>
	/// <value>A plain public key.</value>
	public SshPublicKey SignatureKey => throw new NotImplementedException();

	/// <summary>Gets the signature of the authority.</summary>
	/// <value>The signature blob.</value>
	public ReadOnlyMemory<byte> Signature => throw new NotImplementedException();

	/// <summary>Reads a certificate.</summary>
	/// <param name="blob">The encoded certificate, which is not copied.</param>
	/// <param name="limits">The limits, or <see langword="null"/> for the defaults.</param>
	/// <returns>The certificate.</returns>
	/// <exception cref="SshKeyException">
	/// Thrown when the blob is not a well formed certificate or goes beyond a limit.
	/// </exception>
	public static SshCertificate Parse(ReadOnlyMemory<byte> blob, SshCertificateLimits? limits = null) => throw new NotImplementedException();
}
