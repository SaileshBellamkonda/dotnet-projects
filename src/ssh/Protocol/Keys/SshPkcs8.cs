// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Formats.Asn1;
using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;

namespace GoldBull.Ssh.Protocol.Keys;

/// <summary>
/// The PrivateKeyInfo and EncryptedPrivateKeyInfo structures of PKCS #8, with the one encryption scheme the library
/// reads and writes: PBES2 with PBKDF2, HMAC-SHA-256 and AES-256-CBC.
/// </summary>
/// <remarks>Specification: RFC 5958 sections 2 and 3; RFC 8018 sections 6.2, A.2, A.4 and B.2.5.</remarks>
internal static class SshPkcs8
{
	private const string PBES2 = "1.2.840.113549.1.5.13";
	private const string PBKDF2 = "1.2.840.113549.1.5.12";
	private const string HMAC_SHA256 = "1.2.840.113549.2.9";
	private const string AES256_CBC = "2.16.840.1.101.3.4.1.42";
	private const int KEY_LENGTH = 32;
	private const int BLOCK = 16;
	private const int SALT = 16;

	// RFC 7468 section 10 allows BER in a file; what is written is DER.
	private const AsnEncodingRules READING = AsnEncodingRules.BER;

	/// <summary>Reads a PrivateKeyInfo: the algorithm, its encoded parameters and the key of that algorithm.</summary>
	/// <exception cref="SshKeyException">Thrown with <see cref="SshKeyFailure.Malformed"/> for any other structure.</exception>
	public static string Read(ReadOnlySpan<byte> privateKeyInfo, out ReadOnlySpan<byte> parameters, out ReadOnlySpan<byte> privateKey)
	{
		try
		{
			ReadOnlySpan<byte> info = Sequence(privateKeyInfo);
			Integer(ref info);
			ReadOnlySpan<byte> algorithm = Next(ref info);
			string identifier = ObjectIdentifier(ref algorithm);
			parameters = algorithm;
			privateKey = OctetString(ref info);

			return identifier;
		}
		catch (AsnContentException exception)
		{
			throw new SshKeyException("The private key structure is damaged.", exception) { Failure = SshKeyFailure.Malformed };
		}
	}

	/// <summary>Decrypts an EncryptedPrivateKeyInfo. The caller zeroes what it gets.</summary>
	/// <exception cref="SshKeyException">
	/// Thrown when the structure is damaged, another scheme is used, the iteration count is over the maximum or the
	/// passphrase does not open it.
	/// </exception>
	public static byte[] Decrypt(ReadOnlySpan<byte> encrypted, ReadOnlySpan<char> passphrase, int maximumIterations)
	{
		ReadOnlySpan<byte> salt;
		ReadOnlySpan<byte> iv;
		ReadOnlySpan<byte> data;
		int iterations;

		try
		{
			ReadOnlySpan<byte> info = Sequence(encrypted);
			ReadOnlySpan<byte> algorithm = Next(ref info);
			data = OctetString(ref info);
			Require(ref algorithm, PBES2);
			ReadOnlySpan<byte> scheme = Next(ref algorithm);
			ReadOnlySpan<byte> derivation = Next(ref scheme);
			ReadOnlySpan<byte> cipher = Next(ref scheme);
			Require(ref derivation, PBKDF2);
			ReadOnlySpan<byte> derivationParameters = Next(ref derivation);
			salt = OctetString(ref derivationParameters);
			iterations = Iterations(Integer(ref derivationParameters), maximumIterations);

			// The key length is optional; the function after it is needed, because its default is HMAC with SHA-1.
			if (!derivationParameters.IsEmpty && Asn1Tag.Decode(derivationParameters, out _).HasSameClassAndValue(Asn1Tag.Integer)
				&& Integer(ref derivationParameters) != KEY_LENGTH)
			{
				throw Unsupported();
			}

			if (derivationParameters.IsEmpty)
			{
				throw Unsupported();
			}

			ReadOnlySpan<byte> function = Next(ref derivationParameters);
			Require(ref function, HMAC_SHA256);
			Require(ref cipher, AES256_CBC);
			iv = OctetString(ref cipher);
		}
		catch (AsnContentException exception)
		{
			throw new SshKeyException("The encrypted private key is damaged.", exception) { Failure = SshKeyFailure.Malformed };
		}

		if (iv.Length != BLOCK || data.IsEmpty || data.Length % BLOCK != 0)
		{
			throw new SshKeyException("The encrypted private key is damaged.") { Failure = SshKeyFailure.Malformed };
		}

		return passphrase.IsEmpty ? throw Passphrase("The private key is encrypted and no passphrase is given.") : Open(data, passphrase, salt, iterations, iv);
	}

	/// <summary>Encrypts a PrivateKeyInfo with a new salt and IV.</summary>
	public static byte[] Encrypt(ReadOnlySpan<byte> privateKeyInfo, ReadOnlySpan<char> passphrase, int iterations)
	{
		Span<byte> salt = stackalloc byte[SALT];
		Span<byte> iv = stackalloc byte[BLOCK];
		RandomNumberGenerator.Fill(salt);
		RandomNumberGenerator.Fill(iv);
		byte[] key = new byte[KEY_LENGTH];
		byte[] content;

		try
		{
			Rfc2898DeriveBytes.Pbkdf2(passphrase, salt, key, iterations, HashAlgorithmName.SHA256);
			using Aes aes = Aes.Create();
			aes.Key = key;
			content = aes.EncryptCbc(privateKeyInfo, iv);
		}
		finally
		{
			CryptographicOperations.ZeroMemory(key);
		}

		AsnWriter writer = new(AsnEncodingRules.DER);

		using (writer.PushSequence())
		{
			using (writer.PushSequence())
			{
				writer.WriteObjectIdentifier(PBES2);

				using (writer.PushSequence())
				{
					using (writer.PushSequence())
					{
						writer.WriteObjectIdentifier(PBKDF2);

						using (writer.PushSequence())
						{
							writer.WriteOctetString(salt);
							writer.WriteInteger(iterations);

							using (writer.PushSequence())
							{
								writer.WriteObjectIdentifier(HMAC_SHA256);
								writer.WriteNull();
							}
						}
					}

					using (writer.PushSequence())
					{
						writer.WriteObjectIdentifier(AES256_CBC);
						writer.WriteOctetString(iv);
					}
				}
			}

			writer.WriteOctetString(content);
		}

		return writer.Encode();
	}

	/// <summary>Takes the next sequence and returns what it holds.</summary>
	public static ReadOnlySpan<byte> Next(scoped ref ReadOnlySpan<byte> rest)
	{
		AsnDecoder.ReadSequence(rest, READING, out int offset, out int length, out int consumed);
		ReadOnlySpan<byte> content = rest.Slice(offset, length);
		rest = rest[consumed..];

		return content;
	}

	/// <summary>Takes the next integer.</summary>
	public static BigInteger Integer(scoped ref ReadOnlySpan<byte> rest)
	{
		ReadOnlySpan<byte> value = AsnDecoder.ReadIntegerBytes(rest, READING, out int consumed);
		rest = rest[consumed..];

		return new BigInteger(value, isUnsigned: false, isBigEndian: true);
	}

	/// <summary>Takes the next object identifier.</summary>
	public static string ObjectIdentifier(scoped ref ReadOnlySpan<byte> rest)
	{
		string identifier = AsnDecoder.ReadObjectIdentifier(rest, READING, out int consumed);
		rest = rest[consumed..];

		return identifier;
	}

	// A structure that is the whole input.
	private static ReadOnlySpan<byte> Sequence(ReadOnlySpan<byte> input)
	{
		ReadOnlySpan<byte> content = Next(ref input);

		return input.IsEmpty ? content : throw new AsnContentException("Data follows the structure.");
	}

	private static ReadOnlySpan<byte> OctetString(scoped ref ReadOnlySpan<byte> rest)
	{
		if (!AsnDecoder.TryReadPrimitiveOctetString(rest, READING, out ReadOnlySpan<byte> value, out int consumed))
		{
			throw new AsnContentException("The octet string is not primitive.");
		}

		rest = rest[consumed..];

		return value;
	}

	private static void Require(scoped ref ReadOnlySpan<byte> rest, string identifier)
	{
		if (ObjectIdentifier(ref rest) != identifier)
		{
			throw Unsupported();
		}
	}

	private static int Iterations(BigInteger count, int maximum)
	{
		if (count < 1)
		{
			throw new AsnContentException("The iteration count is not positive.");
		}

		// Judged before any derivation, because the count comes from the file and sets the work.
		return count <= maximum
			? (int)count
			: throw new SshKeyException($"The file asks for more than {maximum.ToString(CultureInfo.InvariantCulture)} PBKDF2 iterations.")
			{
				Failure = SshKeyFailure.LimitExceeded,
			};
	}

	private static byte[] Open(ReadOnlySpan<byte> data, ReadOnlySpan<char> passphrase, ReadOnlySpan<byte> salt, int iterations, ReadOnlySpan<byte> iv)
	{
		byte[] key = new byte[KEY_LENGTH];
		byte[] plain;

		try
		{
			Rfc2898DeriveBytes.Pbkdf2(passphrase, salt, key, iterations, HashAlgorithmName.SHA256);
			using Aes aes = Aes.Create();
			aes.Key = key;
			plain = aes.DecryptCbc(data, iv);
		}
		catch (CryptographicException exception)
		{
			throw Passphrase("The passphrase does not open the private key.", exception);
		}
		finally
		{
			CryptographicOperations.ZeroMemory(key);
		}

		// A wrong passphrase passes the padding check now and then; what it gives is no key structure.
		try
		{
			Read(plain, out _, out _);
		}
		catch (SshKeyException exception)
		{
			CryptographicOperations.ZeroMemory(plain);
			throw Passphrase("The passphrase does not open the private key.", exception);
		}

		return plain;
	}

	private static SshKeyException Passphrase(string message, Exception? inner = null) => new(message, inner) { Failure = SshKeyFailure.Passphrase };

	private static SshKeyException Unsupported() =>
		new("The private key is encrypted with another scheme than PBES2 with AES-256-CBC and PBKDF2 with HMAC-SHA-256.")
		{
			Failure = SshKeyFailure.Unsupported,
		};
}
