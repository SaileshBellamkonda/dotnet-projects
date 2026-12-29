// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using GoldBull.Ssh.Protocol.Keys;
using GoldBull.Ssh.Protocol.Packets;

namespace GoldBull.Ssh.Protocol.Algorithms;

/// <summary>The RSA signature algorithms with SHA-2. They sign with keys of the type <c>ssh-rsa</c>.</summary>
/// <remarks>Specification: RFC 8332 section 3.</remarks>
public sealed class SshRsaAlgorithm : ISshPublicKeyAlgorithm
{
	private readonly HashAlgorithmName _hash;

	private SshRsaAlgorithm(string name, HashAlgorithmName hash)
	{
		Name = name;
		_hash = hash;
	}

	/// <summary>Gets <c>rsa-sha2-256</c>.</summary>
	/// <value>RSASSA-PKCS1-v1_5 with SHA-256.</value>
	public static SshRsaAlgorithm Sha256 { get; } = new("rsa-sha2-256", HashAlgorithmName.SHA256);

	/// <summary>Gets <c>rsa-sha2-512</c>.</summary>
	/// <value>RSASSA-PKCS1-v1_5 with SHA-512.</value>
	public static SshRsaAlgorithm Sha512 { get; } = new("rsa-sha2-512", HashAlgorithmName.SHA512);

	/// <inheritdoc />
	public string Name { get; }

	/// <inheritdoc />
	public string KeyType => SshKeyEncoding.RSA_KEY_TYPE;

	/// <inheritdoc />
	public SshHostKeyCapabilities Capabilities => SshHostKeyCapabilities.Signature;

	/// <inheritdoc />
	/// <remarks>Keys of 2048 to 16384 bits are accepted. A signature shorter than the modulus is padded with zeros.</remarks>
	public bool Verify(SshPublicKey publicKey, ReadOnlySpan<byte> data, ReadOnlySpan<byte> signature)
	{
		ArgumentNullException.ThrowIfNull(publicKey);

		if (!SshKeyEncoding.TryReadRsa(publicKey.Blob.Span, out RSAParameters parameters))
		{
			return false;
		}

		try
		{
			SshDataReader reader = new(signature);

			if (reader.ReadName() != Name)
			{
				return false;
			}

			ReadOnlySpan<byte> value = reader.ReadString();
			int length = parameters.Modulus!.Length;

			if (reader.Remaining != 0 || value.Length > length)
			{
				return false;
			}

			byte[] padded = new byte[length];
			value.CopyTo(padded.AsSpan(length - value.Length));
			using RSA rsa = RSA.Create(parameters);

			return rsa.VerifyData(data, padded, _hash, RSASignaturePadding.Pkcs1);
		}
		catch (Exception exception) when (exception is SshException or CryptographicException)
		{
			return false;
		}
	}
}
