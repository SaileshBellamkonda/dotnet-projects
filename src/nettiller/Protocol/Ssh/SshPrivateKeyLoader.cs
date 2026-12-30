// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using GoldBull.Ssh.Keys;
using GoldBull.Ssh.Protocol.Keys;
using GoldBull.Ssh.Registry;

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// Loads a configured private key. PKCS#8 (plain, or encrypted with PBES2, AES-256-CBC and PBKDF2 with HMAC-SHA-256), and unencrypted PKCS#1 (<c>RSA PRIVATE KEY</c>) and SEC1 (<c>EC PRIVATE KEY</c>) PEM
/// are read. The OpenSSH private key format and passphrase-protected PKCS#1 or SEC1 PEM are not.
/// </summary>
/// <remarks>
/// Every failure is a <see cref="DeviceAuthenticationException"/> with a fixed message that never holds a part of the key, the passphrase or the text of a parser.
/// </remarks>
internal static class SshPrivateKeyLoader
{
	private const string FAILED = "Failed to load the configured private key. ";

	private const string CONVERT = "Convert it to PKCS#8, for example with 'openssl pkcs8 -topk8 -v2 aes-256-cbc -v2prf hmacWithSHA256'.";

	/// <summary>Loads a key from its text.</summary>
	/// <param name="text">The whole key file.</param>
	/// <param name="passphrase">The passphrase, or <see langword="null"/> or empty for an unencrypted key.</param>
	/// <param name="registry">The key types of the client.</param>
	/// <returns>The key, which the caller disposes.</returns>
	/// <exception cref="DeviceAuthenticationException">The key is of a form that is not read, is damaged, or the passphrase does not open it.</exception>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types",
		Justification = "A configured private key can fail to load for many library- and format-specific reasons; all are reported uniformly without echoing the parser message, which can include key bytes.")]
	internal static ISshPrivateKey Load(string text, string? passphrase, ISshRegistry registry)
	{
		ArgumentNullException.ThrowIfNull(text);
		ArgumentNullException.ThrowIfNull(registry);

		// The headers of the old encrypted layout are not PEM to RFC 7468, so it is recognized before the block is parsed.
		if (text.Contains("Proc-Type:", StringComparison.Ordinal) && text.Contains("ENCRYPTED", StringComparison.Ordinal))
		{
			throw Refused("A passphrase-protected PEM in the old OpenSSL layout (Proc-Type) is not read. " + CONVERT);
		}

		if (!PemEncoding.TryFind(text, out PemFields fields))
		{
			throw Refused("It holds no readable PEM block. Verify the private key, its path, and its passphrase.");
		}

		try
		{
			switch (text[fields.Label])
			{
				case "PRIVATE KEY":
				case "ENCRYPTED PRIVATE KEY":
					return SshPrivateKeyFile.Parse(text, registry, passphrase);
				case "RSA PRIVATE KEY":
					using (RSA rsa = RSA.Create())
					{
						rsa.ImportFromPem(text);
						return FromPkcs8(rsa.ExportPkcs8PrivateKey(), registry);
					}

				case "EC PRIVATE KEY":
					using (ECDsa ecdsa = ECDsa.Create())
					{
						ecdsa.ImportFromPem(text);
						return FromPkcs8(ecdsa.ExportPkcs8PrivateKey(), registry);
					}

				case "OPENSSH PRIVATE KEY":
					throw Refused("The OpenSSH private key format is not read. Rewrite it as PEM ('ssh-keygen -p -m PEM'), without a passphrase or followed by the conversion to PKCS#8.");
				default:
					throw Refused("The PEM block is not a private key in a form that is read (PKCS#8, or unencrypted PKCS#1 or SEC1).");
			}
		}
		catch (Exception ex) when (ex is not (OutOfMemoryException or DeviceAuthenticationException))
		{
			// Deliberately neither ex.Message nor ex: key-parsing exceptions can include raw key bytes, and an inner exception is part of ToString. The stand-in names the type only.
			string detail = ex is SshKeyException key
				? key.Failure switch
				{
					SshKeyFailure.Passphrase => "The passphrase is missing or wrong.",
					SshKeyFailure.Unsupported => "Its key type or its encryption is not supported (an encrypted PKCS#8 key uses AES-256-CBC and PBKDF2 with HMAC-SHA-256; other key types need their algorithm package on the SSH client).",
					_ => "Verify the private key, its path, and its passphrase.",
				}
				: "Verify the private key, its path, and its passphrase.";
			throw Refused(detail, SshExceptionSanitizer.Sanitize(ex));
		}
	}

	// The one creation site of this file. The exception accepts a null inner exception, which its constructor does not say.
	private static DeviceAuthenticationException Refused(string detail, Exception? inner = null) => new DeviceAuthenticationException(FAILED + detail, inner!);

	// The key is imported by the key types of the client, so that a key type an application registered, such as the one that signs with ssh-rsa, applies to every format.
	private static ISshPrivateKey FromPkcs8(byte[] information, ISshRegistry registry)
	{
		char[] pem = new char[PemEncoding.GetEncodedSize("PRIVATE KEY".Length, information.Length)];
		try
		{
			_ = PemEncoding.TryWrite("PRIVATE KEY", information, pem, out _);
			return SshPrivateKeyFile.Parse(pem, registry);
		}
		finally
		{
			CryptographicOperations.ZeroMemory(information);
			Array.Clear(pem);
		}
	}
}
