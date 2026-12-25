// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Formats.Asn1;
using System.Globalization;
using System.Numerics;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;

using GoldBull.Ssh.Protocol.Doubles;

namespace GoldBull.Ssh.Protocol.Keys;

/// <summary>Private key files as PKCS #8 (RFC 7468 sections 10 and 11).</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class Pkcs8Tests
{
	private const string PASSPHRASE = "correct horse";
	private const string ENCRYPTED = "ENCRYPTED PRIVATE KEY";
	private const string PLAIN = "PRIVATE KEY";
	private const string PBES2 = "1.2.840.113549.1.5.13";
	private const string PBKDF2 = "1.2.840.113549.1.5.12";
	private const string HMAC_SHA256 = "1.2.840.113549.2.9";
	private const string AES256_CBC = "2.16.840.1.101.3.4.1.42";

	[Theory]
	[InlineData(0, true)]
	[InlineData(0, false)]
	[InlineData(256, true)]
	[InlineData(256, false)]
	[InlineData(384, true)]
	[InlineData(384, false)]
	[InlineData(521, true)]
	[InlineData(521, false)]
	[Trait("Case", "TC-KEYS-016")]
	public void WrittenKey_ReadsBack(int curve, bool encrypted)
	{
		using RSA rsa = RSA.Create(2048);
		using ECDsa ecdsa = ECDsa.Create(curve switch
		{
			384 => ECCurve.NamedCurves.nistP384,
			521 => ECCurve.NamedCurves.nistP521,
			_ => ECCurve.NamedCurves.nistP256,
		});
		using ISshPrivateKey key = curve == 0 ? new SshRsaPrivateKey(rsa) : new SshEcdsaPrivateKey(ecdsa);

		string text = SshPrivateKeyFile.Write(key, encrypted ? Protected(10_000) : new SshPrivateKeyWriteOptions { Unencrypted = true });
		using ISshPrivateKey read = SshPrivateKeyFile.Parse(text, KeyFixtures.Registry(), encrypted ? PASSPHRASE : default(ReadOnlySpan<char>));

		Assert.Equal(encrypted ? ENCRYPTED : PLAIN, Label(text));
		Assert.Equal(key.PublicKey.Blob.ToArray(), read.PublicKey.Blob.ToArray());
	}

	[Fact]
	[Trait("Case", "TC-KEYS-017")]
	public void PassphraseAlone_GivesPbes2WithFreshSaltAndIv()
	{
		using ECDsa ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
		using SshEcdsaPrivateKey key = new(ecdsa);
		SshPrivateKeyWriteOptions options = new() { Passphrase = PASSPHRASE.AsMemory() };

		(string Salt, int Iterations, string Iv) first = Parameters(SshPrivateKeyFile.Write(key, options));
		(string Salt, int Iterations, string Iv) second = Parameters(SshPrivateKeyFile.Write(key, options));

		Assert.Equal(600_000, first.Iterations);
		Assert.NotEqual(first.Salt, second.Salt);
		Assert.NotEqual(first.Iv, second.Iv);
	}

	[Fact]
	[Trait("Case", "TC-KEYS-018")]
	public void UnencryptedFile_NeedsAnExplicitRequest()
	{
		using ECDsa ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
		using SshEcdsaPrivateKey key = new(ecdsa);

		Assert.ThrowsAny<ArgumentException>(() => SshPrivateKeyFile.Write(key, new SshPrivateKeyWriteOptions()));
		Assert.Equal(PLAIN, Label(SshPrivateKeyFile.Write(key, new SshPrivateKeyWriteOptions { Unencrypted = true })));
	}

	[Fact]
	[Trait("Case", "TC-KEYS-019")]
	public void ChosenIterationCount_IsRecordedAndReadBack()
	{
		using ECDsa ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
		using SshEcdsaPrivateKey key = new(ecdsa);

		string text = SshPrivateKeyFile.Write(key, Protected(12_345));
		using ISshPrivateKey read = SshPrivateKeyFile.Parse(text, KeyFixtures.Registry(), PASSPHRASE);

		Assert.Equal(12_345, Parameters(text).Iterations);
		Assert.Equal(key.PublicKey.Blob.ToArray(), read.PublicKey.Blob.ToArray());
	}

	// A count that is too low makes guessing the passphrase cheap, so it is not written.
	[Theory]
	[InlineData(1)]
	[InlineData(9_999)]
	[Trait("Case", "TC-KEYS-019")]
	public void IterationCountUnderTheFloor_IsNotWritten(int iterations)
	{
		using ECDsa ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
		using SshEcdsaPrivateKey key = new(ecdsa);

		Assert.Throws<ArgumentOutOfRangeException>(() => SshPrivateKeyFile.Write(key, Protected(iterations)));
		Assert.Equal(ENCRYPTED, Label(SshPrivateKeyFile.Write(key, Protected(10_000))));
	}

	[Theory]
	[InlineData("wrong")]
	[InlineData("")]
	[InlineData(null)]
	[Trait("Case", "TC-KEYS-020")]
	public void WrongPassphrase_IsItsOwnFailure(string? passphrase)
	{
		string text = EncryptedKey(10_000);

		SshKeyException exception = Assert.Throws<SshKeyException>(
			() => SshPrivateKeyFile.Parse(text, KeyFixtures.Registry(), passphrase));

		Assert.Equal(SshKeyFailure.Passphrase, exception.Failure);
		SshKeyException damaged = Assert.Throws<SshKeyException>(
			() => SshPrivateKeyFile.Parse(text.Insert(text.Length / 2, "!"), KeyFixtures.Registry(), PASSPHRASE));
		Assert.Equal(SshKeyFailure.Malformed, damaged.Failure);
	}

	[Theory]
	[InlineData("half", SshKeyFailure.Malformed)]
	[InlineData("last line", SshKeyFailure.Malformed)]
	[InlineData("base64", SshKeyFailure.Malformed)]
	[InlineData("ciphertext", SshKeyFailure.Passphrase)]
	[InlineData("no end", SshKeyFailure.Malformed)]
	[Trait("Case", "TC-KEYS-021")]
	public void DamagedFile_IsRejected(string kind, SshKeyFailure expected)
	{
		string valid = EncryptedKey(10_000);
		byte[] der = Der(valid);
		// A change in the block before the last one flips the same bit of the padding, so the padding is always wrong
		// (RFC 8018 section 6.2.2). A change in the last block would leave it right once in 256 keys.
		der[^17] ^= 1;
		string end = $"-----END {ENCRYPTED}-----";
		string text = kind switch
		{
			"half" => valid[..(valid.Length / 2)],
			"last line" => valid[..^(end.Length + 8)] + "\n" + end,
			"base64" => valid.Insert(valid.Length / 2, "!"),
			"ciphertext" => PemEncoding.WriteString(ENCRYPTED, der),
			_ => valid.Replace(end, string.Empty, StringComparison.Ordinal),
		};

		SshKeyException exception = Assert.ThrowsAny<SshKeyException>(() => SshPrivateKeyFile.Parse(text, KeyFixtures.Registry(), PASSPHRASE));

		Assert.Equal(expected, exception.Failure);
	}

	[Theory]
	[InlineData("RSA PRIVATE KEY")]
	[InlineData("EC PRIVATE KEY")]
	[InlineData("CERTIFICATE")]
	[InlineData("PUBLIC KEY")]
	[Trait("Case", "TC-KEYS-022")]
	public void OtherLabel_IsRejected(string label)
	{
		using RSA rsa = RSA.Create(2048);
		using ECDsa ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
		byte[] content = label switch
		{
			"RSA PRIVATE KEY" => rsa.ExportRSAPrivateKey(),
			"EC PRIVATE KEY" => ecdsa.ExportECPrivateKey(),
			_ => rsa.ExportSubjectPublicKeyInfo(),
		};
		string text = PemEncoding.WriteString(label, content);

		SshKeyException exception = Assert.Throws<SshKeyException>(() => SshPrivateKeyFile.Parse(text, KeyFixtures.Registry(), default));

		Assert.Equal(SshKeyFailure.Unsupported, exception.Failure);
	}

	[Fact]
	[Trait("Case", "TC-KEYS-023")]
	public void InputOverTheLimit_IsRejectedBeforeDecoding()
	{
		SshKeyException exception = Assert.Throws<SshKeyException>(() => SshPrivateKeyFile.Parse(
			new string('A', 1001),
			KeyFixtures.Registry(),
			default,
			new SshKeyFileOptions { MaximumFileSize = 1000 }));

		Assert.Equal(SshKeyFailure.LimitExceeded, exception.Failure);
	}

	[Fact]
	[Trait("Case", "TC-KEYS-024")]
	public async Task WrittenFile_IsReadableByItsOwnerOnly()
	{
		using ECDsa ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
		using SshEcdsaPrivateKey key = new(ecdsa);
		DirectoryInfo folder = Directory.CreateTempSubdirectory("ssh-keys-");

		try
		{
			string created = Path.Combine(folder.FullName, "new");
			string existing = Path.Combine(folder.FullName, "existing");
			await File.WriteAllTextAsync(existing, "open to all", TestContext.Current.CancellationToken);

			if (!OperatingSystem.IsWindows())
			{
				File.SetUnixFileMode(existing, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead);
			}

			foreach (string path in (string[])[created, existing])
			{
				await SshPrivateKeyFile.WriteFileAsync(path, key, Protected(10_000), TestContext.Current.CancellationToken);

				AssertOwnerOnly(path);
			}
		}
		finally
		{
			KeyFixtures.Discard(folder);
		}
	}

	// Only PBES2 with PBKDF2-HMAC-SHA-256 and AES-256-CBC is read; the last byte of an identifier makes another.
	[Theory]
	[InlineData(AES256_CBC, 0x02)]
	[InlineData(HMAC_SHA256, 0x0b)]
	[InlineData(PBKDF2, 0x0d)]
	[InlineData(PBES2, 0x0a)]
	[Trait("Case", "TC-KEYS-021")]
	public void OtherEncryptionScheme_IsUnsupported(string identifier, int lastArc)
	{
		byte[] der = Der(EncryptedKey(10_000));
		AsnWriter writer = new(AsnEncodingRules.DER);
		writer.WriteObjectIdentifier(identifier);
		byte[] encoded = writer.Encode();
		int at = der.AsSpan().IndexOf(encoded);
		der[at + encoded.Length - 1] = (byte)lastArc;

		SshKeyException exception = Assert.Throws<SshKeyException>(
			() => SshPrivateKeyFile.Parse(PemEncoding.WriteString(ENCRYPTED, der), KeyFixtures.Registry(), PASSPHRASE));

		Assert.Equal(SshKeyFailure.Unsupported, exception.Failure);
	}

	[Theory]
	[InlineData(null, 10_000_000, true)]
	[InlineData(null, 10_000_001, false)]
	[InlineData(null, int.MaxValue, false)]
	[InlineData(1000, 999, true)]
	[InlineData(1000, 1000, true)]
	[InlineData(1000, 1001, false)]
	[Trait("Case", "TC-KEYS-032")]
	public void IterationCountOverTheMaximum_IsRefused(int? maximum, int iterations, bool accepted)
	{
		using ECDsa ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
		string text = Build(ecdsa.ExportPkcs8PrivateKey(), iterations, derive: accepted);
		SshKeyFileOptions options = new();
		options.MaximumIterations = maximum ?? options.MaximumIterations;

		if (accepted)
		{
			using ISshPrivateKey read = SshPrivateKeyFile.Parse(text, KeyFixtures.Registry(), PASSPHRASE, options);

			Assert.Equal(KeyFixtures.EcdsaBlob(ecdsa), read.PublicKey.Blob.ToArray());
		}
		else
		{
			SshKeyException exception = Assert.Throws<SshKeyException>(
				() => SshPrivateKeyFile.Parse(text, KeyFixtures.Registry(), PASSPHRASE, options));

			Assert.Equal(SshKeyFailure.LimitExceeded, exception.Failure);
			Assert.Contains(
				options.MaximumIterations.ToString(CultureInfo.InvariantCulture),
				exception.Message.Replace(",", string.Empty, StringComparison.Ordinal),
				StringComparison.Ordinal);
		}
	}

	private static SshPrivateKeyWriteOptions Protected(int iterations) => new() { Passphrase = PASSPHRASE.AsMemory(), Iterations = iterations };

	private static string EncryptedKey(int iterations)
	{
		using ECDsa ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
		using SshEcdsaPrivateKey key = new(ecdsa);

		return SshPrivateKeyFile.Write(key, Protected(iterations));
	}

	private static string Label(string text)
	{
		PemFields fields = PemEncoding.Find(text);

		return text[fields.Label];
	}

	private static byte[] Der(string text)
	{
		PemFields fields = PemEncoding.Find(text);

		return Convert.FromBase64String(text[fields.Base64Data]);
	}

	/// <summary>Reads the PBES2 parameters of an encrypted file and checks the algorithms.</summary>
	private static (string Salt, int Iterations, string Iv) Parameters(string text)
	{
		Assert.Equal(ENCRYPTED, Label(text));
		AsnReader info = new AsnReader(Der(text), AsnEncodingRules.DER).ReadSequence();
		AsnReader algorithm = info.ReadSequence();
		Assert.Equal(PBES2, algorithm.ReadObjectIdentifier());
		AsnReader parameters = algorithm.ReadSequence();
		AsnReader derivation = parameters.ReadSequence();
		Assert.Equal(PBKDF2, derivation.ReadObjectIdentifier());
		AsnReader derivationParameters = derivation.ReadSequence();
		string salt = Convert.ToHexString(derivationParameters.ReadOctetString());
		Assert.True(derivationParameters.TryReadInt32(out int iterations));

		if (derivationParameters.PeekTag().HasSameClassAndValue(Asn1Tag.Integer))
		{
			derivationParameters.ReadInteger();
		}

		Assert.Equal(HMAC_SHA256, derivationParameters.ReadSequence().ReadObjectIdentifier());
		AsnReader encryption = parameters.ReadSequence();
		Assert.Equal(AES256_CBC, encryption.ReadObjectIdentifier());

		return (salt, iterations, Convert.ToHexString(encryption.ReadOctetString()));
	}

	/// <summary>
	/// Builds an encrypted file with a given iteration count. A file that is to be refused gets random content, so that no
	/// key has to be derived for it here.
	/// </summary>
	private static string Build(byte[] privateKeyInfo, int iterations, bool derive)
	{
		byte[] salt = RandomNumberGenerator.GetBytes(16);
		byte[] iv = RandomNumberGenerator.GetBytes(16);
		byte[] content = RandomNumberGenerator.GetBytes(160);

		if (derive)
		{
			using Aes aes = Aes.Create();
			aes.Key = Rfc2898DeriveBytes.Pbkdf2(PASSPHRASE, salt, iterations, HashAlgorithmName.SHA256, 32);
			content = aes.EncryptCbc(privateKeyInfo, iv);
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
							writer.WriteInteger(new BigInteger(iterations));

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

		return PemEncoding.WriteString(ENCRYPTED, writer.Encode());
	}

	private static void AssertOwnerOnly(string path)
	{
		if (OperatingSystem.IsWindows())
		{
			SecurityIdentifier? owner = WindowsIdentity.GetCurrent().User;
			AuthorizationRuleCollection rules = new FileInfo(path).GetAccessControl().GetAccessRules(true, true, typeof(SecurityIdentifier));


			foreach (FileSystemAccessRule rule in rules.Cast<FileSystemAccessRule>())
			{
				Assert.Equal(owner, rule.IdentityReference);
			}
		}
		else
		{
			Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(path));
		}
	}
}
