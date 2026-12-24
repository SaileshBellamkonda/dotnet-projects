// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

namespace GoldBull.Ssh.Protocol.Keys;

/// <summary>Tells whether the private value of an imported key belongs to the public one.</summary>
/// <remarks>
/// <para>
/// Windows takes a private value of another key, so a signature is made with the private value and checked with the
/// public one.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
internal static class SshKeyPairCheck
{
	private static ReadOnlySpan<byte> Message => "key pair check"u8;

	/// <summary>Demands that <paramref name="key"/> signs for the public point of <paramref name="claimed"/>.</summary>
	/// <exception cref="CryptographicException">Thrown when it does not.</exception>
	public static void Demand(ECDsa key, ECParameters claimed, HashAlgorithmName hash)
	{
		byte[] signature = key.SignData(Message.ToArray(), hash);
		using ECDsa publicKey = ECDsa.Create(new ECParameters { Curve = claimed.Curve, Q = claimed.Q });

		if (!publicKey.VerifyData(Message, signature, hash))
		{
			throw Mismatch();
		}
	}

	/// <summary>Demands that <paramref name="key"/> signs for its own modulus and public exponent.</summary>
	/// <exception cref="CryptographicException">Thrown when it does not.</exception>
	public static void Demand(RSA key)
	{
		byte[] signature = key.SignData(Message.ToArray(), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
		using RSA publicKey = RSA.Create(key.ExportParameters(includePrivateParameters: false));

		if (!publicKey.VerifyData(Message, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1))
		{
			throw Mismatch();
		}
	}

	private static CryptographicException Mismatch() => new("The private value does not belong to the public key.");
}
