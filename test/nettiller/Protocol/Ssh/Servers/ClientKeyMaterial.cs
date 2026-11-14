// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// A client key pair for the key-authentication scenarios: the private key as text the transport can load (optionally protected by a passphrase) and the public key blob the in-process server
/// compares.
/// </summary>
/// <remarks>The key is a 2048-bit RSA key in the traditional PEM layout; a protected key uses the layout of OpenSSL (<c>Proc-Type</c> and <c>DEK-Info</c> headers, AES-128-CBC), which every SSH client reads.</remarks>
internal sealed class ClientKeyMaterial
{
	private ClientKeyMaterial(string privateKey, byte[] publicBlob, string? passphrase)
	{
		PrivateKey = privateKey;
		PublicBlob = publicBlob;
		Passphrase = passphrase;
	}

	/// <summary>Gets the private key text.</summary>
	/// <value>PEM text.</value>
	internal string PrivateKey { get; }

	/// <summary>Gets the public key in SSH wire format.</summary>
	/// <value>The blob a server receives in a public-key authentication request.</value>
	internal byte[] PublicBlob { get; }

	/// <summary>Gets the passphrase that protects <see cref="PrivateKey"/>.</summary>
	/// <value>The passphrase, or <see langword="null"/> for an unprotected key.</value>
	internal string? Passphrase { get; }

	/// <summary>Generates a key pair.</summary>
	/// <param name="passphrase">A passphrase to protect the private key with, or <see langword="null"/> for none.</param>
	/// <returns>The key pair.</returns>
	internal static ClientKeyMaterial Create(string? passphrase = null)
	{
		using RSA rsa = RSA.Create(2048);
		string plain = rsa.ExportRSAPrivateKeyPem();
		RSAParameters parameters = rsa.ExportParameters(includePrivateParameters: false);
		byte[] blob = WriteBlob(parameters);
		return new ClientKeyMaterial(passphrase is null ? plain : Protect(rsa, passphrase), blob, passphrase);
	}

	/// <summary>Wraps a key pair that another tool generated (the OpenSSH container of the Docker tier), so the authentication scenarios can run against a real server.</summary>
	/// <param name="privateKey">The private key text.</param>
	/// <param name="passphrase">The passphrase that protects the private key, or <see langword="null"/> for none.</param>
	/// <returns>The key; its <see cref="PublicBlob"/> is empty, because only the in-process server compares it.</returns>
	internal static ClientKeyMaterial FromExisting(string privateKey, string? passphrase = null)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(privateKey);

		return new ClientKeyMaterial(privateKey, [], passphrase);
	}

	private static byte[] WriteBlob(RSAParameters parameters)
	{
		using MemoryStream stream = new();
		WriteString(stream, "ssh-rsa"u8);
		WriteMpint(stream, parameters.Exponent!);
		WriteMpint(stream, parameters.Modulus!);
		return stream.ToArray();
	}

	private static void WriteString(Stream stream, ReadOnlySpan<byte> value)
	{
		Span<byte> length = stackalloc byte[4];
		System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(length, value.Length);
		stream.Write(length);
		stream.Write(value);
	}

	private static void WriteMpint(Stream stream, byte[] value)
	{
		ReadOnlySpan<byte> trimmed = value.AsSpan().TrimStart((byte)0);
		if (trimmed.Length > 0 && (trimmed[0] & 0x80) != 0)
		{
			byte[] padded = new byte[trimmed.Length + 1];
			trimmed.CopyTo(padded.AsSpan(1));
			WriteString(stream, padded);
			return;
		}

		WriteString(stream, trimmed);
	}

	[SuppressMessage("Security", "CA5351:Do not use broken cryptographic algorithms", Justification = "The traditional OpenSSL key encryption derives its key with MD5; the scenario needs a key in exactly that layout.")]
	// OpenSSL's traditional encryption: the key is MD5(passphrase + first 8 bytes of the IV), the cipher AES-128-CBC with PKCS#7 padding, the body base64 in 64-character lines.
	private static string Protect(RSA rsa, string passphrase)
	{
		byte[] der = rsa.ExportRSAPrivateKey();
		byte[] iv = RandomNumberGenerator.GetBytes(16);
		byte[] material = [.. Encoding.UTF8.GetBytes(passphrase), .. iv.AsSpan(0, 8)];
		byte[] key = MD5.HashData(material);
		using Aes aes = Aes.Create();
		aes.Key = key;
		byte[] encrypted = aes.EncryptCbc(der, iv, PaddingMode.PKCS7);

		StringBuilder pem = new();
		_ = pem.Append("-----BEGIN RSA PRIVATE KEY-----\n");
		_ = pem.Append("Proc-Type: 4,ENCRYPTED\n");
		_ = pem.Append(CultureInfo.InvariantCulture, $"DEK-Info: AES-128-CBC,{Convert.ToHexString(iv)}\n\n");
		_ = pem.Append(Convert.ToBase64String(encrypted, Base64FormattingOptions.InsertLineBreaks).Replace("\r\n", "\n", StringComparison.Ordinal));
		_ = pem.Append("\n-----END RSA PRIVATE KEY-----\n");
		return pem.ToString();
	}
}
