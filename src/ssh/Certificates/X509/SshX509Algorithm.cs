// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

namespace GoldBull.Ssh.Certificates.X509;

/// <summary>
/// One certificate key type and its algorithm. It checks the mathematics only: whether the certificate is trusted is
/// for the verifiers of this package.
/// </summary>
/// <remarks>Specification: RFC 6187 sections 2.1 and 3.</remarks>
internal sealed class SshX509Algorithm(SshX509Format format, SshX509Limits limits) : ISshPublicKeyAlgorithm, ISshKeyType
{
	private SshX509Limits Limits => limits;

	public string Name => format.Name;

	public string KeyType => format.Name;

	public SshHostKeyCapabilities Capabilities => SshHostKeyCapabilities.Signature;

	public bool Verify(SshPublicKey publicKey, ReadOnlySpan<byte> data, ReadOnlySpan<byte> signature)
	{
		ArgumentNullException.ThrowIfNull(publicKey);

		try
		{
			using SshX509PublicKey key = SshX509PublicKey.Parse(publicKey, limits);

			return key.Format == Name && format.Verify(key.Certificates[0], data, signature);
		}
		catch (Exception exception) when (exception is SshException or CryptographicException)
		{
			return false;
		}
	}

	public bool IsValidPublicKey(ReadOnlySpan<byte> blob)
	{
		try
		{
			using SshX509PublicKey key = SshX509PublicKey.Parse(new SshPublicKey { KeyType = Name, Blob = blob.ToArray() }, limits);

			return format.IsLongEnough(key.Certificates[0]);
		}
		catch (Exception exception) when (exception is SshException or CryptographicException)
		{
			return false;
		}
	}

	public ReadOnlyMemory<byte> GetFingerprintInput(SshPublicKey publicKey)
	{
		ArgumentNullException.ThrowIfNull(publicKey);

		return publicKey.Blob;
	}

	// The private key of a certificate is a plain ECDSA, RSA or DSA key, which its own key type reads.
	public ISshPrivateKey? ImportPkcs8PrivateKey(ReadOnlySpan<byte> privateKeyInfo) => null;

	public ISshPrivateKey ImportAgentPrivateKey(ReadOnlySpan<byte> data, out int bytesRead) =>
		throw new SshKeyException($"An agent does not hold a '{Name}' key.") { Failure = SshKeyFailure.Unsupported };

	/// <inheritdoc />
	public override bool Equals(object? obj) => obj is SshX509Algorithm other && other.Name == Name
		&& other.Limits.MaximumCertificates == Limits.MaximumCertificates
		&& other.Limits.MaximumCertificateLength == Limits.MaximumCertificateLength;

	/// <inheritdoc />
	public override int GetHashCode() => Name.GetHashCode(StringComparison.Ordinal);
}
