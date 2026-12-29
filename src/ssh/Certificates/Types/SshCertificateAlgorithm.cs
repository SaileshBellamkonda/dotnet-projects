// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Certificates.Types;

/// <summary>A signature algorithm name of certificates: it verifies with the certified key.</summary>
/// <remarks>
/// <para>
/// The signature follows the rules of the plain key type and names the plain algorithm. This checks possession of the
/// certified key only: whether the certificate is trusted is for the verifiers. A composite signature is verified by the
/// algorithm of the composite key, which another package adds.
/// </para>
/// <para>
/// Specification: draft-ietf-sshm-cert-03 sections 2.1.5.1 and 3.2.
/// </para>
/// </remarks>
internal sealed class SshCertificateAlgorithm(
	string name,
	string keyType,
	string signatureAlgorithm,
	Func<ISshPublicKeyAlgorithm?>? certified = null) : ISshPublicKeyAlgorithm
{
	/// <inheritdoc />
	public string Name => name;

	/// <inheritdoc />
	public string KeyType => keyType;

	// The plain algorithm that signs with the certified key.
	private string Signature => signatureAlgorithm;

	/// <inheritdoc />
	public SshHostKeyCapabilities Capabilities => SshHostKeyCapabilities.Signature;

	/// <inheritdoc />
	public bool Verify(SshPublicKey publicKey, ReadOnlySpan<byte> data, ReadOnlySpan<byte> signature)
	{
		ArgumentNullException.ThrowIfNull(publicKey);

		if (SshCertificateKeyType.Read(publicKey.Blob) is not { } certificate || certificate.Format.Name != keyType)
		{
			return false;
		}

		return certified is null
			? SshCertificateKeys.Verify(certificate.SubjectKey, signatureAlgorithm, data, signature)
			: certified()?.Verify(certificate.SubjectKey, data, signature) == true;
	}

	/// <inheritdoc />
	public override bool Equals(object? obj) => obj is SshCertificateAlgorithm other && other.Name == Name && other.KeyType == KeyType && other.Signature == Signature;

	/// <inheritdoc />
	public override int GetHashCode() => Name.GetHashCode(StringComparison.Ordinal);
}
