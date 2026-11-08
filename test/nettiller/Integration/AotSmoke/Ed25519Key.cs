// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Security.Cryptography;

using Org.BouncyCastle.Crypto.Parameters;

namespace GoldBull.NetTiller.Integration.AotSmoke;

/// <summary>
/// Builds the text of an unprotected Ed25519 private key in the OpenSSH format, for a fresh key pair. The .NET class library has no Ed25519, so the public key comes from the
/// cryptography library that the SSH library itself uses.
/// </summary>
internal static class Ed25519Key
{
	private const int BLOCK_SIZE = 8;

	private const int LINE_LENGTH = 70;

	/// <summary>Creates a private key.</summary>
	/// <returns>The key as text (<c>-----BEGIN OPENSSH PRIVATE KEY-----</c>).</returns>
	internal static string CreatePrivateKeyText()
	{
		byte[] seed = RandomNumberGenerator.GetBytes(32);
		byte[] publicKey = new Ed25519PrivateKeyParameters(seed).GeneratePublicKey().GetEncoded();

		using MemoryStream publicBlob = new();
		WriteString(publicBlob, "ssh-ed25519"u8);
		WriteString(publicBlob, publicKey);

		using MemoryStream privateSection = new();
		byte[] check = RandomNumberGenerator.GetBytes(4);
		privateSection.Write(check);
		privateSection.Write(check);
		WriteString(privateSection, "ssh-ed25519"u8);
		WriteString(privateSection, publicKey);
		WriteString(privateSection, [.. seed, .. publicKey]);
		WriteString(privateSection, "aot-smoke"u8);
		for (byte padding = 1; privateSection.Length % BLOCK_SIZE != 0; padding++)
		{
			privateSection.WriteByte(padding);
		}

		using MemoryStream key = new();
		key.Write("openssh-key-v1\0"u8);
		WriteString(key, "none"u8);
		WriteString(key, "none"u8);
		WriteString(key, []);
		WriteUInt32(key, 1);
		WriteString(key, publicBlob.ToArray());
		WriteString(key, privateSection.ToArray());

		string base64 = Convert.ToBase64String(key.ToArray());
		StringBuilder text = new("-----BEGIN OPENSSH PRIVATE KEY-----\n");
		for (int offset = 0; offset < base64.Length; offset += LINE_LENGTH)
		{
			text.Append(base64, offset, Math.Min(LINE_LENGTH, base64.Length - offset)).Append('\n');
		}

		return text.Append("-----END OPENSSH PRIVATE KEY-----\n").ToString();
	}

	private static void WriteString(Stream stream, ReadOnlySpan<byte> value)
	{
		WriteUInt32(stream, (uint)value.Length);
		stream.Write(value);
	}

	private static void WriteUInt32(Stream stream, uint value)
	{
		Span<byte> bytes = stackalloc byte[4];
		BinaryPrimitives.WriteUInt32BigEndian(bytes, value);
		stream.Write(bytes);
	}
}
