// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Security.Cryptography;

using GoldBull.Ssh.Algorithms.Legacy.Doubles;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Algorithms.Legacy;

/// <summary>What the legacy package registers and how its algorithms work.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Security", "CA5350:Do Not Use Weak Cryptographic Algorithms", Justification = "The legacy algorithms are what is tested.")]
[SuppressMessage("Security", "CA5351:Do Not Use Broken Cryptographic Algorithms", Justification = "The legacy algorithms are what is tested.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "A host key owns the key it is given.")]
public sealed partial class LegacyTests : IDisposable
{
	private static readonly string[] _legacyCiphers = ["aes128-cbc", "aes192-cbc", "aes256-cbc", "3des-cbc"];

	private static readonly string[] _forbiddenCiphers =
	[
		"arcfour", "arcfour128", "arcfour256", "none", "3des-ctr", "blowfish-cbc", "blowfish-ctr", "twofish-cbc",
		"twofish128-cbc", "twofish192-cbc", "twofish256-cbc", "twofish128-ctr", "twofish192-ctr", "twofish256-ctr",
		"serpent128-cbc", "serpent192-cbc", "serpent256-cbc", "serpent128-ctr", "serpent192-ctr", "serpent256-ctr",
		"idea-cbc", "idea-ctr", "cast128-cbc", "cast128-ctr", "chacha20-poly1305", "chacha20-poly1305@openssh.com",
	];

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public LegacyTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(20));

	private CancellationToken Token => _timeout.Token;

	[Fact]
	[Trait("Case", "TC-LEGACY-001")]
	public void WithEveryPackage_TheForbiddenCiphersAreAbsent()
	{
		using ServiceProvider provider = LegacyHost.Everything();

		IReadOnlyList<string> names = LegacyHost.Registry(provider).Ciphers.Names;

		Assert.Superset(_legacyCiphers.ToHashSet(StringComparer.Ordinal), names.ToHashSet(StringComparer.Ordinal));
		Assert.Empty(names.Intersect(_forbiddenCiphers, StringComparer.Ordinal));
	}

	[Fact]
	[Trait("Case", "TC-LEGACY-013")]
	public void WithoutTheCall_NoLegacyNameIsRegistered()
	{
		ServiceCollection services = new();
		services.AddSsh();
		using ServiceProvider provider = services.BuildServiceProvider();

		ISshRegistry registry = LegacyHost.Registry(provider);

		Assert.Empty(registry.Ciphers.Names.Intersect(_legacyCiphers, StringComparer.Ordinal));
		Assert.DoesNotContain(registry.Macs.Names, static name => name.StartsWith("hmac-sha1", StringComparison.Ordinal) || name.StartsWith("hmac-md5", StringComparison.Ordinal));
		Assert.Empty(registry.PublicKeyAlgorithms.Names.Intersect(["ssh-rsa", "ssh-dss"], StringComparer.Ordinal));
		Assert.False(registry.KeyTypes.TryGet("ssh-dss", out _));
	}

	[Fact]
	[Trait("Case", "TC-LEGACY-002")]
	public void Cbc_ChainsAcrossPackets()
	{
		// NIST SP 800-38A F.2.5, CBC-AES256.Encrypt, sent as two packets of two blocks.
		byte[] key = Convert.FromHexString("603deb1015ca71be2b73aef0857d77811f352c073b6108d72d9810a30914dff4");
		byte[] iv = Convert.FromHexString("000102030405060708090a0b0c0d0e0f");
		byte[] plain = Convert.FromHexString(
			"6bc1bee22e409f96e93d7e117393172aae2d8a571e03ac9c9eb76fac45af8e51" +
			"30c81c46a35ce411e5fbc1191a0a52eff69f2445df4f9b17ad2b417be66c3710");
		byte[] expected = Convert.FromHexString(
			"f58c4c04d6e5f1ba779eabfb5f7bfbd69cfc4e967edb808d679f777bc6702c7d" +
			"39f23369a9d9bacfa530e26304231461b2eb05e2c39be9fcda6c19078c6a9d1b");
		using ServiceProvider provider = LegacyHost.Create();
		ISshCipherAlgorithm cipher = Cipher(provider, "aes256-cbc");
		using ISshPacketEncryptor encryptor = cipher.CreateEncryptor(key, iv);
		using ISshPacketDecryptor decryptor = cipher.CreateDecryptor(key, iv);
		byte[] first = plain[..32];
		byte[] second = plain[32..];

		encryptor.Encrypt(0, first, []);
		encryptor.Encrypt(1, second, []);

		Assert.Equal((32, 16, 16, 0), (cipher.KeyLength, cipher.IvLength, cipher.BlockSize, cipher.TagLength));
		Assert.Equal(expected, (byte[])[.. first, .. second]);
		Assert.True(decryptor.TryDecrypt(0, first, []));
		Assert.True(decryptor.TryDecrypt(1, second, []));
		Assert.Equal(plain, (byte[])[.. first, .. second]);
	}

	[Fact]
	[Trait("Case", "TC-LEGACY-003")]
	public void TripleDes_UsesThreeKeys()
	{
		byte[] key = RandomNumberGenerator.GetBytes(24);
		byte[] iv = RandomNumberGenerator.GetBytes(8);
		byte[] plain = RandomNumberGenerator.GetBytes(16);
		using TripleDES reference = TripleDES.Create();
		reference.Key = key;
		using ServiceProvider provider = LegacyHost.Create();
		ISshCipherAlgorithm cipher = Cipher(provider, "3des-cbc");
		using ISshPacketEncryptor encryptor = cipher.CreateEncryptor(key, iv);
		using ISshPacketDecryptor decryptor = cipher.CreateDecryptor(key, iv);
		byte[] packet = [.. plain];

		encryptor.Encrypt(0, packet, []);

		Assert.Equal((24, 8, 8, 0), (cipher.KeyLength, cipher.IvLength, cipher.BlockSize, cipher.TagLength));
		Assert.Equal(reference.EncryptCbc(plain, iv, PaddingMode.None), packet);
		Assert.True(decryptor.TryDecrypt(0, packet, []));
		Assert.Equal(plain, packet);
	}

	[Theory]
	[InlineData("hmac-sha1", 20, 20)]
	[InlineData("hmac-sha1-96", 20, 12)]
	[InlineData("hmac-md5", 16, 16)]
	[InlineData("hmac-md5-96", 16, 12)]
	[Trait("Case", "TC-LEGACY-004")]
	public void LegacyMac_HasItsLengths(string name, int keyLength, int tagLength)
	{
		ArgumentNullException.ThrowIfNull(name);
		const uint SEQUENCE = 7;
		byte[] key = RandomNumberGenerator.GetBytes(keyLength);
		byte[] packet = RandomNumberGenerator.GetBytes(64);
		byte[] covered = [0, 0, 0, 0, .. packet];
		BinaryPrimitives.WriteUInt32BigEndian(covered, SEQUENCE);
		byte[] full = name.StartsWith("hmac-sha1", StringComparison.Ordinal) ? HMACSHA1.HashData(key, covered) : HMACMD5.HashData(key, covered);
		using ServiceProvider provider = LegacyHost.Create();
		Assert.True(LegacyHost.Registry(provider).Macs.TryGet(name, out ISshMacAlgorithm? algorithm));
		using ISshMac mac = algorithm.Create(key);
		byte[] tag = new byte[algorithm.TagLength];

		mac.Compute(SEQUENCE, packet, tag);

		Assert.Equal((keyLength, tagLength), (algorithm.KeyLength, algorithm.TagLength));
		Assert.False(algorithm.EncryptThenMac);
		Assert.Equal(full[..tagLength], tag);
		Assert.True(mac.Verify(SEQUENCE, packet, tag));

		if (tagLength < full.Length)
		{
			Assert.False(mac.Verify(SEQUENCE, packet, full));
		}
	}

	[Fact]
	[Trait("Case", "TC-LEGACY-005")]
	public void Sha2Macs_ComeBeforeSha1()
	{
		using ServiceProvider provider = LegacyHost.Create();

		List<string> offered = [.. LegacyHost.Registry(provider).Macs.Names];

		int sha1 = offered.IndexOf("hmac-sha1");
		Assert.InRange(offered.IndexOf("hmac-sha2-256"), 0, sha1 - 1);
		Assert.InRange(offered.IndexOf("hmac-sha2-512"), 0, sha1 - 1);
	}

	[Theory]
	[InlineData(1023, false)]
	[InlineData(1024, true)]
	[Trait("Case", "TC-LEGACY-008")]
	public void RsaKeys_Of1024BitsAndMore_AreAccepted(int bits, bool accepted)
	{
		using ServiceProvider provider = LegacyHost.Create();
		Assert.True(LegacyHost.Registry(provider).KeyTypes.TryGet("ssh-rsa", out ISshKeyType? type));

		Assert.Equal(accepted, type.IsValidPublicKey(LegacyHost.RsaPublicKey(bits).Blob.Span));
	}

	[Fact]
	[Trait("Case", "TC-LEGACY-009")]
	public async Task DsaKey_HasTheBlobOfItsIntegers()
	{
		using DSA dsa = DSA.Create(1024);
		DSAParameters values = dsa.ExportParameters(includePrivateParameters: false);
		byte[] blob = new PeerDataWriter()
			.WriteString("ssh-dss")
			.WriteMpint(Number(values.P!))
			.WriteMpint(Number(values.Q!))
			.WriteMpint(Number(values.G!))
			.WriteMpint(Number(values.Y!))
			.ToArray();
		byte[] data = RandomNumberGenerator.GetBytes(48);
		using ServiceProvider provider = LegacyHost.Create();
		ISshRegistry registry = LegacyHost.Registry(provider);
		Assert.True(registry.KeyTypes.TryGet("ssh-dss", out ISshKeyType? type));
		Assert.True(registry.PublicKeyAlgorithms.TryGet("ssh-dss", out ISshPublicKeyAlgorithm? algorithm));

		using ISshPrivateKey? key = type.ImportPkcs8PrivateKey(dsa.ExportPkcs8PrivateKey());

		Assert.True(type.IsValidPublicKey(blob));
		Assert.False(type.IsValidPublicKey(blob.AsSpan(0, blob.Length - 1)));
		Assert.NotNull(key);
		Assert.Equal(blob, key.PublicKey.Blob.ToArray());
		ReadOnlyMemory<byte> signature = await key.SignAsync("ssh-dss", data, Token);
		PeerDataReader reader = new(signature);
		Assert.Equal("ssh-dss", reader.ReadText());
		byte[] pair = reader.ReadString().ToArray();
		Assert.Equal(40, pair.Length);
		Assert.True(dsa.VerifyData(data, pair, HashAlgorithmName.SHA1, DSASignatureFormat.IeeeP1363FixedFieldConcatenation));
		Assert.True(algorithm.Verify(key.PublicKey, data, signature.Span));
	}

	// Values of order two or of the whole group are in range and are still no key of the subgroup.
	[Theory]
	[InlineData("g", "minus one")]
	[InlineData("y", "minus one")]
	[InlineData("y", "two")]
	[Trait("Case", "TC-LEGACY-009")]
	public void DsaNumberOutsideTheSubgroup_IsRefused(string field, string value)
	{
		using DSA dsa = DSA.Create(1024);
		DSAParameters values = dsa.ExportParameters(includePrivateParameters: false);
		BigInteger outside = value == "two" ? 2 : Number(values.P!) - 1;
		byte[] blob = new PeerDataWriter()
			.WriteString("ssh-dss")
			.WriteMpint(Number(values.P!))
			.WriteMpint(Number(values.Q!))
			.WriteMpint(field == "g" ? outside : Number(values.G!))
			.WriteMpint(field == "y" ? outside : Number(values.Y!))
			.ToArray();
		using ServiceProvider provider = LegacyHost.Create();
		Assert.True(LegacyHost.Registry(provider).KeyTypes.TryGet("ssh-dss", out ISshKeyType? type));

		Assert.False(type.IsValidPublicKey(blob));
	}

	[Fact]
	[Trait("Case", "TC-LEGACY-010")]
	public void WithEveryPackage_TheForbiddenMethodsAreAbsent()
	{
		using ServiceProvider provider = LegacyHost.Everything();

		IReadOnlyList<string> names = LegacyHost.Registry(provider).KeyExchanges.Names;

		Assert.Contains("rsa2048-sha256", names);
		Assert.Empty(names.Intersect(["rsa1024-sha1", "diffie-hellman-group1-sha1", "diffie-hellman-group14-sha1"], StringComparer.Ordinal));
	}

	public void Dispose() => _timeout.Dispose();

	private static ISshCipherAlgorithm Cipher(ServiceProvider provider, string name)
	{
		Assert.True(LegacyHost.Registry(provider).Ciphers.TryGet(name, out ISshCipherAlgorithm? cipher));

		return cipher;
	}

	private static BigInteger Number(byte[] magnitude) => new(magnitude, isUnsigned: true, isBigEndian: true);
}
