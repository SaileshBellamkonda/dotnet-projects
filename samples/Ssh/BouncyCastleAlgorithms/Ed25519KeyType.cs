// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using Org.BouncyCastle.Asn1;
using Org.BouncyCastle.Asn1.EdEC;
using Org.BouncyCastle.Asn1.Pkcs;
using Org.BouncyCastle.Crypto;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Security;

namespace GoldBull.Ssh.BouncyCastleAlgorithms;

/// <summary>
/// The <c>ssh-ed25519</c> key type: its public key blob and its private key forms.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 8709 section 4; RFC 8410 section 7; RFC 9987 section 5.2.
/// </para>
/// </remarks>
internal sealed class Ed25519KeyType : ISshKeyType
{
	/// <inheritdoc/>
	public string Name => Ed25519Blobs.NAME;

	/// <inheritdoc/>
	public bool IsValidPublicKey(ReadOnlySpan<byte> blob) => Ed25519Blobs.DecodePublicKey(blob) is not null;

	/// <inheritdoc/>
	public ReadOnlyMemory<byte> GetFingerprintInput(SshPublicKey publicKey)
	{
		ArgumentNullException.ThrowIfNull(publicKey);
		return publicKey.Blob;
	}

	/// <inheritdoc/>
	public ISshPrivateKey? ImportPkcs8PrivateKey(ReadOnlySpan<byte> privateKeyInfo)
	{
		byte[] copy = privateKeyInfo.ToArray();
		try
		{
			PrivateKeyInfo info = PrivateKeyInfo.GetInstance(Asn1Object.FromByteArray(copy));
			if (!EdECObjectIdentifiers.id_Ed25519.Equals(info.PrivateKeyAlgorithm.Algorithm))
			{
				return null;
			}

			byte[] seed = ((Ed25519PrivateKeyParameters)PrivateKeyFactory.CreateKey(info)).GetEncoded();
			Ed25519PrivateKey privateKey = new(seed);
			CryptographicOperations.ZeroMemory(seed);
			return privateKey;
		}
		catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or IOException or SecurityUtilityException)
		{
			throw new SshKeyException("The PKCS#8 structure is damaged.", exception) { Failure = SshKeyFailure.Malformed };
		}
		finally
		{
			CryptographicOperations.ZeroMemory(copy);
		}
	}

	/// <inheritdoc/>
	public ISshPrivateKey ImportAgentPrivateKey(ReadOnlySpan<byte> data, out int bytesRead)
	{
		// RFC 9987 section 5.2: string ENC(A), string k || ENC(A).
		ReadOnlySpan<byte> rest = data;
		if (!SshData.TryRead(ref rest, out ReadOnlySpan<byte> publicKey)
			|| !SshData.TryRead(ref rest, out ReadOnlySpan<byte> both)
			|| publicKey.Length != Ed25519Blobs.KEY_SIZE
			|| both.Length != 2 * Ed25519Blobs.KEY_SIZE
			|| !both[Ed25519Blobs.KEY_SIZE..].SequenceEqual(publicKey))
		{
			throw new SshKeyException("The Ed25519 key fields are malformed.") { Failure = SshKeyFailure.Malformed };
		}

		Ed25519PrivateKey privateKey = new(both[..Ed25519Blobs.KEY_SIZE]);
		if (!privateKey.PublicKey.Blob.Span.SequenceEqual(Ed25519Blobs.Encode(publicKey.ToArray())))
		{
			privateKey.Dispose();
			throw new SshKeyException("The Ed25519 public key does not belong to the private key.") { Failure = SshKeyFailure.Malformed };
		}

		bytesRead = data.Length - rest.Length;
		return privateKey;
	}
}
