// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using GoldBull.Ssh.Keys;

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// Tests of <see cref="SshPrivateKeyLoader"/>: which private key forms are read, and what a refused key says (never a byte of the key, never the passphrase).
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SshPrivateKeyLoaderTests
{
	private const string PASSPHRASE = "loader-passphrase-71c2";

	private static readonly PbeParameters _protection = new(PbeEncryptionAlgorithm.Aes256Cbc, HashAlgorithmName.SHA256, iterationCount: 10_000);

	/// <summary>Verifies that the RSA forms load and give the key that was written.</summary>
	[Fact]
	public void Load_AnRsaKey_InEveryReadForm_GivesTheKey()
	{
		// Arrange
		using RSA rsa = RSA.Create(2048);
		(string Text, string? Passphrase)[] forms =
		[
			(rsa.ExportRSAPrivateKeyPem(), null),
			(rsa.ExportPkcs8PrivateKeyPem(), null),
			(rsa.ExportEncryptedPkcs8PrivateKeyPem(PASSPHRASE, _protection), PASSPHRASE),
		];

		// Act
		List<string> publicKeys = [.. forms.Select(static form => Describe(form.Text, form.Passphrase))];

		// Assert: the three forms hold one key pair.
		_ = Assert.Single(publicKeys.Distinct(StringComparer.Ordinal));
	}

	/// <summary>Verifies that the ECDSA forms load and give the key that was written.</summary>
	[Fact]
	public void Load_AnEcdsaKey_InEveryReadForm_GivesTheKey()
	{
		// Arrange
		using ECDsa ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
		(string Text, string? Passphrase)[] forms =
		[
			(ecdsa.ExportECPrivateKeyPem(), null),
			(ecdsa.ExportPkcs8PrivateKeyPem(), null),
			(ecdsa.ExportEncryptedPkcs8PrivateKeyPem(PASSPHRASE, _protection), PASSPHRASE),
		];

		// Act
		List<string> publicKeys = [.. forms.Select(static form => Describe(form.Text, form.Passphrase))];

		// Assert
		_ = Assert.Single(publicKeys.Distinct(StringComparer.Ordinal));
	}

	/// <summary>Verifies that an encrypted key without its passphrase, or with another one, says that the passphrase is the problem.</summary>
	/// <param name="passphrase">The passphrase given to the loader.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("not-the-passphrase")]
	public void Load_AnEncryptedKey_WithoutItsPassphrase_NamesThePassphrase(string? passphrase)
	{
		// Arrange
		using RSA rsa = RSA.Create(2048);
		string text = rsa.ExportEncryptedPkcs8PrivateKeyPem(PASSPHRASE, _protection);

		// Act
		DeviceAuthenticationException failure = Assert.Throws<DeviceAuthenticationException>(() => Describe(text, passphrase));

		// Assert
		Assert.Contains("The passphrase is missing or wrong.", failure.Message, StringComparison.Ordinal);
		AssertHoldsNothingOf(failure, text, passphrase ?? PASSPHRASE);
	}

	/// <summary>Verifies that every form that is not read is refused with a message that says which form it is and, where there is one, how to convert it.</summary>
	/// <param name="label">The label of the PEM block.</param>
	/// <param name="headers">The header lines of the block.</param>
	/// <param name="expected">A part of the message.</param>
	[Theory]
	[InlineData("RSA PRIVATE KEY", "Proc-Type: 4,ENCRYPTED\nDEK-Info: AES-128-CBC,00112233445566778899AABBCCDDEEFF\n\n", "old OpenSSL layout (Proc-Type) is not read. Convert it to PKCS#8")]
	[InlineData("OPENSSH PRIVATE KEY", "", "The OpenSSH private key format is not read")]
	[InlineData("CERTIFICATE", "", "not a private key in a form that is read")]
	[InlineData("RSA PRIVATE KEY", "", "Verify the private key, its path, and its passphrase.")]
	[InlineData("PRIVATE KEY", "", "Failed to load the configured private key.")]
	public void Load_AFormThatIsNotRead_SaysSoAndHoldsNoByteOfTheKey(string label, string headers, string expected)
	{
		// Arrange
		string text = $"-----BEGIN {label}-----\n{headers}c2VjcmV0LWtleS1ieXRlcy05ZjEx\n-----END {label}-----\n";

		// Act
		DeviceAuthenticationException failure = Assert.Throws<DeviceAuthenticationException>(() => Describe(text, PASSPHRASE));

		// Assert
		Assert.Contains(expected, failure.Message, StringComparison.Ordinal);
		AssertHoldsNothingOf(failure, text, PASSPHRASE);
	}

	/// <summary>Verifies that text which holds no PEM block is refused without being echoed.</summary>
	[Fact]
	public void Load_TextWithoutAPemBlock_IsRefusedWithoutBeingEchoed()
	{
		// Act
		DeviceAuthenticationException failure = Assert.Throws<DeviceAuthenticationException>(() => Describe("c2VjcmV0LWtleS1ieXRlcy05ZjEx", null));

		// Assert
		Assert.Contains("It holds no readable PEM block.", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("c2VjcmV0", failure.ToString(), StringComparison.Ordinal);
	}

	private static string Describe(string text, string? passphrase)
	{
		using ISshPrivateKey key = SshPrivateKeyLoader.Load(text, passphrase, SshHarness.Stack.Registry);
		return Convert.ToBase64String(key.PublicKey.Blob.Span);
	}

	private static void AssertHoldsNothingOf(DeviceAuthenticationException failure, string text, string passphrase)
	{
		string everything = failure.ToString();
		Assert.DoesNotContain(passphrase, everything, StringComparison.Ordinal);
		foreach (string line in text.Split('\n').Where(static line => line.Length > 8 && !line.Contains("-----", StringComparison.Ordinal) && !line.Contains(':', StringComparison.Ordinal)))
		{
			Assert.DoesNotContain(line.Trim(), everything, StringComparison.Ordinal);
		}
	}
}
