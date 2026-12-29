// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Numerics;
using System.Security.Cryptography;

namespace GoldBull.Ssh.Fuzz;

/// <summary>
/// Keys and signatures in the forms a peer or a file hands over: public key blobs (RFC 4253 section 6.6, RFC 5656
/// section 3.1), private key files (PKCS#8, RFC 7468), public key files (RFC 4716) and the private keys of the agent
/// protocol (RFC 9987). Each is read or refused with an <see cref="SshKeyException"/>.
/// </summary>
public sealed class KeyFuzzTests
{
	private const string PASSPHRASE = "passphrase";

	[Fact]
	public Task PublicKeyBlobs() => Fuzzer.RunAsync(
		[Seeds.Rsa.PublicKey.Blob.ToArray(), Seeds.Ecdsa.PublicKey.Blob.ToArray()],
		static input =>
		{
			_ = SshKeyEncoding.TryReadRsa(input, out _);
			_ = SshKeyEncoding.TryReadEcdsa(input, SshNistCurve.P256, out _);

			if (SshKeyEncoding.ReadPublicKey(input) is SshPublicKey key)
			{
				foreach (ISshKeyType type in Seeds.Registry.KeyTypes)
				{
					if (type.Name == key.KeyType && type.IsValidPublicKey(input))
					{
						_ = type.GetFingerprintInput(key);
					}
				}
			}
		},
		20_000);

	[Fact]
	public Task TextAuthorizedKeyLines()
	{
		byte[] blob = Seeds.Ecdsa.PublicKey.Blob.ToArray();
		string key = $"{Seeds.Ecdsa.PublicKey.KeyType} {Convert.ToBase64String(blob)}";

		return Fuzzer.RunAsync(
			[
				Seeds.Utf8(key + " comment"),
				Seeds.Utf8("restrict,pty,command=\"a \\\"b\\\"\",from=\"192.0.2.0/24,2001:db8::1\" " + key),
				Seeds.Utf8("expiry-time=\"202701311230Z\",permitopen=\"[::1]:22\",permitlisten=\"8080\",no-port-forwarding " + key),
			],
			input =>
			{
				_ = SshTextAuthorizedKeys.ParseLine(input, out _);
				_ = SshTextAuthorizedKeys.HoldsKey(input, blob);
			},
			20_000);
	}

	[Fact]
	public async Task Signatures()
	{
		CancellationToken token = TestContext.Current.CancellationToken;
		byte[] data = Seeds.Utf8("signed data");

		foreach ((ISshSigner signer, string name) in new (ISshSigner, string)[] { (Seeds.Rsa, "rsa-sha2-256"), (Seeds.Ecdsa, "ecdsa-sha2-nistp256") })
		{
			Assert.True(Seeds.Registry.PublicKeyAlgorithms.TryGet(name, out ISshPublicKeyAlgorithm? algorithm));
			SshPublicKey key = signer.PublicKey;
			byte[] signature = (await signer.SignAsync(name, data, token)).ToArray();

			// The signature is what the peer sends; the key that goes with it is its choice as well.
			await Fuzzer.RunAsync([signature], input => _ = algorithm.Verify(key, data, input), 5_000);
			await Fuzzer.RunAsync(
				[key.Blob.ToArray()],
				input => _ = algorithm.Verify(new SshPublicKey { KeyType = key.KeyType, Blob = input }, data, signature),
				5_000);
		}
	}

	[Fact]
	public Task PrivateKeyFiles() => Fuzzer.RunAsync(
		[
			Seeds.Utf8(SshPrivateKeyFile.Write(Seeds.Ecdsa, new SshPrivateKeyWriteOptions { Unencrypted = true })),
			Seeds.Utf8(SshPrivateKeyFile.Write(Seeds.Rsa, new SshPrivateKeyWriteOptions { Unencrypted = true })),
		],
		static input => ReadPrivateKey(input, passphrase: ""),
		5_000,
		typeof(SshKeyException));

	// A derivation costs time, so this form gets fewer inputs and a low bound on the count a file may ask for.
	[Fact]
	public Task EncryptedPrivateKeyFiles() => Fuzzer.RunAsync(
		[Seeds.Utf8(SshPrivateKeyFile.Write(Seeds.Ecdsa, new SshPrivateKeyWriteOptions { Passphrase = PASSPHRASE.ToCharArray(), Iterations = 10_000 }))],
		static input => ReadPrivateKey(input, PASSPHRASE),
		1_500,
		typeof(SshKeyException));

	// The same structures without the armor, where a mutation reaches the DER itself.
	[Fact]
	public async Task PrivateKeyStructures()
	{
		using RSA rsa = RSA.Create(2048);
		using ECDsa ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);

		await Fuzzer.RunAsync(
			[rsa.ExportPkcs8PrivateKey(), ecdsa.ExportPkcs8PrivateKey()],
			static input => ReadPrivateKey(Armor("PRIVATE KEY", input), passphrase: ""),
			10_000,
			typeof(SshKeyException));
		await Fuzzer.RunAsync(
			[ecdsa.ExportEncryptedPkcs8PrivateKey(PASSPHRASE, new PbeParameters(PbeEncryptionAlgorithm.Aes256Cbc, HashAlgorithmName.SHA256, 10_000))],
			static input => ReadPrivateKey(Armor("ENCRYPTED PRIVATE KEY", input), PASSPHRASE),
			1_500,
			typeof(SshKeyException));
	}

	[Fact]
	public Task PublicKeyFiles() => Fuzzer.RunAsync(
		[
			Seeds.Utf8(new SshPublicKeyFile
			{
				Key = Seeds.Ecdsa.PublicKey,
				Comment = "a key",
				Headers = [new("Subject", "alice"), new("x-long", new string('v', 200))],
			}.Write()),
		],
		static input => SshPublicKeyFile.Parse(System.Text.Encoding.UTF8.GetString(input), Seeds.Registry),
		20_000,
		typeof(SshKeyException));

	[Fact]
	public async Task PrivateKeysOfTheAgentProtocol()
	{
		RSAParameters rsa = Seeds.Rsa is null ? default : Parameters();
		using ECDsa ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
		ECParameters curve = ecdsa.ExportParameters(includePrivateParameters: true);

		await AgentKey(
			"ssh-rsa",
			Seeds.Fields((ref writer) =>
			{
				foreach (byte[] number in new[] { rsa.Modulus!, rsa.Exponent!, rsa.D!, rsa.InverseQ!, rsa.P!, rsa.Q! })
				{
					writer.WriteMpint(new BigInteger(number, isUnsigned: true, isBigEndian: true));
				}
			}));
		await AgentKey(
			"ecdsa-sha2-nistp256",
			Seeds.Fields((ref writer) =>
			{
				writer.WriteString("nistp256");
				writer.WriteString(Seeds.Join([4], curve.Q.X!, curve.Q.Y!));
				writer.WriteMpint(new BigInteger(curve.D!, isUnsigned: true, isBigEndian: true));
			}));

		static RSAParameters Parameters()
		{
			using RSA key = RSA.Create(2048);

			return key.ExportParameters(includePrivateParameters: true);
		}

		static Task AgentKey(string name, byte[] seed)
		{
			Assert.True(Seeds.Registry.KeyTypes.TryGet(name, out ISshKeyType? type));

			return Fuzzer.RunAsync([seed], input => type.ImportAgentPrivateKey(input, out _).Dispose(), 5_000, typeof(SshKeyException));
		}
	}

	private static void ReadPrivateKey(byte[] text, string passphrase) =>
		SshPrivateKeyFile.Parse(
			System.Text.Encoding.UTF8.GetString(text),
			Seeds.Registry,
			passphrase,
			new SshKeyFileOptions { MaximumIterations = 20_000 }).Dispose();

	private static byte[] Armor(string label, byte[] content) => Seeds.Utf8(PemEncoding.WriteString(label, content));
}
