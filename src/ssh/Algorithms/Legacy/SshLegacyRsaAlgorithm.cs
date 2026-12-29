// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Numerics;
using System.Security.Cryptography;

namespace GoldBull.Ssh.Algorithms.Legacy;

/// <summary><c>ssh-rsa</c>, for keys of 1024 bits and more.</summary>
/// <remarks>Specification: RFC 4253 section 6.6; RFC 9142 section 1.2.3.</remarks>
internal sealed class SshLegacyRsaAlgorithm : ISshPublicKeyAlgorithm
{
	private readonly SshRsaKeyType _keys = new(SshLegacyRsaKeyType.MINIMUM_BITS);

	public string Name => SshLegacyAlgorithmNames.SSH_RSA;

	public string KeyType => SshPublicKeyAlgorithmNames.SSH_RSA_KEY_TYPE;

	public SshHostKeyCapabilities Capabilities => SshHostKeyCapabilities.Signature;

	public bool Verify(SshPublicKey publicKey, ReadOnlySpan<byte> data, ReadOnlySpan<byte> signature)
	{
		ArgumentNullException.ThrowIfNull(publicKey);

		// The key type judges the blob, so that its sizes are checked before anything is computed with them.
		if (!_keys.IsValidPublicKey(publicKey.Blob.Span))
		{
			return false;
		}

		try
		{
			SshDataReader key = new(publicKey.Blob.Span);
			_ = key.ReadName();
			BigInteger exponent = key.ReadMpint();
			RSAParameters parameters = new()
			{
				Exponent = exponent.ToByteArray(isUnsigned: true, isBigEndian: true),
				Modulus = key.ReadMpint().ToByteArray(isUnsigned: true, isBigEndian: true),
			};
			SshDataReader reader = new(signature);

			if (reader.ReadName() != Name)
			{
				return false;
			}

			ReadOnlySpan<byte> value = reader.ReadString();
			int length = parameters.Modulus.Length;

			if (reader.Remaining != 0 || value.Length > length)
			{
				return false;
			}

			byte[] padded = new byte[length];
			value.CopyTo(padded.AsSpan(length - value.Length));
			using RSA rsa = RSA.Create(parameters);

			return rsa.VerifyData(data, padded, HashAlgorithmName.SHA1, RSASignaturePadding.Pkcs1);
		}
		catch (Exception exception) when (exception is SshException or CryptographicException)
		{
			return false;
		}
	}

	/// <inheritdoc />
	public override bool Equals(object? obj) => obj is SshLegacyRsaAlgorithm;

	/// <inheritdoc />
	public override int GetHashCode() => nameof(SshLegacyRsaAlgorithm).GetHashCode(StringComparison.Ordinal);
}
