// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using GoldBull.Ssh.Algorithms.Legacy.Doubles;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Algorithms.Legacy;

public sealed partial class LegacyTests
{
	[Theory]
	[InlineData("ssh-rsa", "SHA1")]
	[InlineData("rsa-sha2-256", "SHA256")]
	[InlineData("rsa-sha2-512", "SHA512")]
	[Trait("Case", "TC-LEGACY-012")]
	public async Task RsaKeyOfTheRegistry_SignsWithEveryRsaName(string algorithm, string hash)
	{
		using RSA rsa = RSA.Create(2048);
		using ServiceProvider provider = LegacyHost.Create();
		ISshRegistry registry = LegacyHost.Registry(provider);
		Assert.True(registry.KeyTypes.TryGet("ssh-rsa", out ISshKeyType? type));
		Assert.True(registry.PublicKeyAlgorithms.TryGet(algorithm, out ISshPublicKeyAlgorithm? verifier));
		using ISshPrivateKey? key = type.ImportPkcs8PrivateKey(rsa.ExportPkcs8PrivateKey());
		byte[] data = RandomNumberGenerator.GetBytes(64);

		Assert.NotNull(key);
		Assert.Contains("ssh-rsa", key.Algorithms);
		ReadOnlyMemory<byte> signature = await key.SignAsync(algorithm, data, Token);

		PeerDataReader reader = new(signature);
		Assert.Equal(algorithm, reader.ReadText());
		Assert.True(rsa.VerifyData(data, reader.ReadString().ToArray(), new HashAlgorithmName(hash), RSASignaturePadding.Pkcs1));
		Assert.True(verifier.Verify(key.PublicKey, data, signature.Span));
		data[0] ^= 1;
		Assert.False(verifier.Verify(key.PublicKey, data, signature.Span));
	}

	[Theory]
	[InlineData("ssh-rsa")]
	[InlineData("rsa-sha2-256")]
	[InlineData("rsa-sha2-512")]
	[Trait("Case", "TC-LEGACY-008")]
	public async Task SmallRsaKey_SignsAndVerifies_OnlyWithLegacy(string algorithm)
	{
		using RSA rsa = RSA.Create(1024);
		using ServiceProvider provider = LegacyHost.Create();
		ISshRegistry registry = LegacyHost.Registry(provider);
		Assert.True(registry.KeyTypes.TryGet("ssh-rsa", out ISshKeyType? type));
		Assert.True(registry.PublicKeyAlgorithms.TryGet(algorithm, out ISshPublicKeyAlgorithm? verifier));
		using ISshPrivateKey? key = type.ImportPkcs8PrivateKey(rsa.ExportPkcs8PrivateKey());
		Assert.NotNull(key);
		byte[] data = RandomNumberGenerator.GetBytes(64);

		ReadOnlyMemory<byte> signature = await key.SignAsync(algorithm, data, Token);

		Assert.True(verifier.Verify(key.PublicKey, data, signature.Span));
		ServiceCollection services = new();
		services.AddSsh();
		using ServiceProvider modern = services.BuildServiceProvider();
		ISshRegistry defaults = LegacyHost.Registry(modern);
		Assert.True(defaults.KeyTypes.TryGet("ssh-rsa", out ISshKeyType? strict));
		Assert.False(strict.IsValidPublicKey(key.PublicKey.Blob.Span));
		Assert.False(defaults.PublicKeyAlgorithms.TryGet(algorithm, out ISshPublicKeyAlgorithm? usual) && usual.Verify(key.PublicKey, data, signature.Span));
	}

	[Theory]
	[InlineData("ssh-rsa")]
	[InlineData("ssh-dss")]
	[Trait("Case", "TC-LEGACY-009")]
	public async Task LegacyKey_ComesBackFromItsAgentForm(string name)
	{
		using ServiceProvider provider = LegacyHost.Create();
		ISshRegistry registry = LegacyHost.Registry(provider);
		Assert.True(registry.KeyTypes.TryGet(name, out ISshKeyType? type));
		Assert.True(registry.PublicKeyAlgorithms.TryGet(name, out ISshPublicKeyAlgorithm? verifier));
		using AsymmetricAlgorithm generated = name == "ssh-dss" ? DSA.Create(1024) : RSA.Create(2048);
		using ISshPrivateKey? key = type.ImportPkcs8PrivateKey(generated.ExportPkcs8PrivateKey());
		Assert.NotNull(key);
		byte[] form = [.. key.ExportAgentPrivateKey().Span, 1, 2, 3];

		using ISshPrivateKey back = type.ImportAgentPrivateKey(form, out int read);

		Assert.Equal(form.Length - 3, read);
		Assert.Equal(key.PublicKey.Blob.ToArray(), back.PublicKey.Blob.ToArray());
		byte[] data = RandomNumberGenerator.GetBytes(64);
		ReadOnlyMemory<byte> signature = await back.SignAsync(name, data, Token);
		Assert.True(verifier.Verify(key.PublicKey, data, signature.Span));
	}

	[Theory]
	[InlineData("aes128-cbc", 16)]
	[InlineData("aes192-cbc", 24)]
	[InlineData("aes256-cbc", 32)]
	[InlineData("3des-cbc", 24)]
	[Trait("Case", "TC-LEGACY-002")]
	public void Cbc_ReadsTheLengthWithoutMovingTheChain(string name, int keyLength)
	{
		using ServiceProvider provider = LegacyHost.Create();
		ISshCipherAlgorithm cipher = Cipher(provider, name);
		byte[] key = RandomNumberGenerator.GetBytes(keyLength);
		byte[] iv = RandomNumberGenerator.GetBytes(cipher.BlockSize);
		using ISshPacketEncryptor encryptor = cipher.CreateEncryptor(key, iv);
		using ISshPacketDecryptor decryptor = cipher.CreateDecryptor(key, iv);

		for (uint sequence = 0; sequence < 3; sequence++)
		{
			byte[] plain = RandomNumberGenerator.GetBytes(cipher.BlockSize * 3);
			plain[0] = 0;
			plain[1] = 0;
			byte[] packet = [.. plain];
			encryptor.Encrypt(sequence, packet, []);

			uint length = decryptor.ReadPacketLength(sequence, packet.AsSpan(0, cipher.BlockSize));

			Assert.Equal((plain[2] << 8) | plain[3], (int)length);
			Assert.True(decryptor.TryDecrypt(sequence, packet, []));
			Assert.Equal(plain, packet);
		}

		Assert.Equal((true, true, SshPacketLengthEncoding.EncryptedWithPacket), (cipher.ExposesNextIv, cipher.AlignsLengthField, cipher.LengthEncoding));
	}

	[Fact]
	[Trait("Case", "TC-LEGACY-013")]
	public void AddingTwice_RegistersEachNameOnce()
	{
		using ServiceProvider provider = LegacyHost.Create(static scope => scope.AddLegacyAlgorithms(LegacyHost.OWNER));

		ISshRegistry registry = LegacyHost.Registry(provider);
		provider.GetRequiredService<IStartupValidator>().Validate();

		Assert.Equal(registry.PublicKeyAlgorithms.Names.Distinct(StringComparer.Ordinal), registry.PublicKeyAlgorithms.Names);
		Assert.Equal(["rsa-sha2-512", "rsa-sha2-256", "ssh-rsa", "ssh-dss"], registry.PublicKeyAlgorithms.Names.TakeLast(4));
		Assert.Equal(registry.Ciphers.Names.Distinct(StringComparer.Ordinal), registry.Ciphers.Names);
	}
}
