// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using Org.BouncyCastle.Crypto;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Security;

namespace GoldBull.Ssh.BouncyCastleAlgorithms;

/// <summary>
/// The <c>ssh-ed25519</c> key type: its public key blob and its private key forms.
/// </summary>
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
			if (PrivateKeyFactory.CreateKey(copy) is not Ed25519PrivateKeyParameters key)
			{
				return null;
			}

			byte[] seed = key.GetEncoded();
			Ed25519PrivateKey privateKey = new(seed);
			CryptographicOperations.ZeroMemory(seed);
			return privateKey;
		}
		catch (Exception exception) when (exception is ArgumentException or IOException or SecurityUtilityException)
		{
			// Not a structure BouncyCastle reads as a key, so it is not one of this type.
			return null;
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
