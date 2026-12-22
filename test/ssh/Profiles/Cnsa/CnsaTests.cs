// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBSSH004 // The AES-GCM draft names are experimental.

using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Security.Cryptography;

using GoldBull.Ssh.Profiles.Cnsa.Doubles;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Profiles.Cnsa;

/// <summary>What the profile offers, and that nothing else gets in.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class CnsaTests : IDisposable
{
	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public CnsaTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(20));

	private CancellationToken Token => _timeout.Token;

	[Fact]
	[Trait("Case", "TC-CNSA-001")]
	public async Task PeerWithoutAProfileMethod_GetsAKeyExchangeFailure()
	{
		using ServiceProvider provider = CnsaHost.Create();
		await using OfferPeer server = await OfferPeer.StartAsync(CnsaHost.Registry(provider), Token);

		await server.Peer.SendPacketAsync(
			CnsaHost.KexInit(
				["ecdh-sha2-nistp256", "diffie-hellman-group14-sha256", "mlkem768nistp256-sha256", "mlkem1024nistp384-sha384"],
				[CnsaHost.AEAD],
				[CnsaHost.AEAD]),
			Token);

		Assert.Equal(["ecdh-sha2-nistp384"], Methods(server.Offer));
		Assert.Equal((uint)SshDisconnectReason.KeyExchangeFailed, await server.Peer.ReadDisconnectAsync(Token));
	}

	[Fact]
	[Trait("Case", "TC-CNSA-001")]
	public async Task PluggedInProfileGroup_IsKeptAndNegotiated()
	{
		PluggedGroup group = new();
		using ServiceProvider provider = CnsaHost.Create(scope => scope.AddKeyExchange(CnsaHost.OWNER, group));
		await using OfferPeer server = await OfferPeer.StartAsync(CnsaHost.Registry(provider), Token);

		await server.Peer.SendPacketAsync(CnsaHost.KexInit([group.Name], [CnsaHost.AEAD], [CnsaHost.AEAD]), Token);

		Assert.Equal(["diffie-hellman-group16-sha512", "ecdh-sha2-nistp384"], Methods(server.Offer).Order(StringComparer.Ordinal));
		await group.Chosen.WaitAsync(Token);
	}

	[Fact]
	[Trait("Case", "TC-CNSA-002")]
	public void OnlyTheProfileSignatureAlgorithms_AreRegistered()
	{
		using ServiceProvider provider = CnsaHost.Create();

		Assert.Equal(
			["ecdsa-sha2-nistp384", "rsa-sha2-512"],
			CnsaHost.Registry(provider).PublicKeyAlgorithms.Names.Order(StringComparer.Ordinal));
	}

	[Theory]
	[InlineData(2048, false)]
	[InlineData(3072, true)]
	[InlineData(4096, true)]
	[Trait("Case", "TC-CNSA-002")]
	public void RsaKeys_Of3072Or4096Bits_AreTheOnlyOnes(int bits, bool accepted)
	{
		byte[] blob = new PeerDataWriter()
			.WriteString("ssh-rsa")
			.WriteMpint(65537)
			.WriteMpint((BigInteger.One << (bits - 1)) + 1)
			.ToArray();
		using ServiceProvider provider = CnsaHost.Create();
		Assert.True(CnsaHost.Registry(provider).KeyTypes.TryGet("ssh-rsa", out ISshKeyType? type));

		Assert.Equal(accepted, type.IsValidPublicKey(blob));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-CNSA-003")]
	public async Task Offer_HoldsAesGcmOnly_AndAPeerWithCtrAndHmacIsDisconnected(bool optIn)
	{
		using ServiceProvider provider = CnsaHost.Create(optIn);
		await using OfferPeer server = await OfferPeer.StartAsync(CnsaHost.Registry(provider), Token);
		string[] ciphers = optIn ? [CnsaHost.AEAD, CnsaHost.PRIVATE_GCM] : [CnsaHost.AEAD];

		await server.Peer.SendPacketAsync(CnsaHost.KexInit(["ecdh-sha2-nistp384"], ["aes256-ctr"], ["hmac-sha2-256"]), Token);

		foreach (IReadOnlyList<string> offered in (IReadOnlyList<string>[])[server.Offer.EncryptionClientToServer, server.Offer.EncryptionServerToClient])
		{
			Assert.Equal(ciphers, offered.Order(StringComparer.Ordinal));
		}

		Assert.Equal([CnsaHost.AEAD], server.Offer.MacClientToServer);
		Assert.Equal([CnsaHost.AEAD], server.Offer.MacServerToClient);
		Assert.Equal((uint)SshDisconnectReason.KeyExchangeFailed, await server.Peer.ReadDisconnectAsync(Token));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-CNSA-003")]
	public async Task Negotiation_EndsInAesGcm(bool optIn)
	{
		using ServiceProvider server = CnsaHost.Create(optIn);
		using ServiceProvider client = CnsaHost.Create(optIn, profile: false);
		string expected = optIn ? CnsaHost.PRIVATE_GCM : CnsaHost.AEAD;

		if (optIn)
		{
			KeepOnly(CnsaHost.Registry(client).Ciphers, expected);
		}

		using SshEcdsaPrivateKey hostKey = CnsaHost.HostKey();

		(SshTransport near, SshTransport far) = await CnsaHost.ConnectAsync(CnsaHost.Registry(client), CnsaHost.Registry(server), hostKey, Token);

		await using (near)
		await using (far)
		{
			Assert.Equal(expected, far.Algorithms!.CipherClientToServer);

			if (optIn)
			{
				Assert.Null(far.Algorithms.MacClientToServer);
			}
		}
	}

	[Theory]
	[InlineData("rsa2048-sha256", false)]
	[InlineData("rsa2048-sha256", true)]
	[InlineData("aes128-gcm@openssh.com", false)]
	[InlineData("aes128-gcm@openssh.com", true)]
	[Trait("Case", "TC-CNSA-006")]
	public void AlgorithmOutsideTheProfile_StopsTheStart(string name, bool addedFirst)
	{
		using ServiceProvider without = Build(profile: false);
		without.GetRequiredService<IStartupValidator>().Validate();
		using ServiceProvider provider = Build(profile: true);

		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(
			() => provider.GetRequiredService<IStartupValidator>().Validate());

		Assert.Contains(name, failure.Message, StringComparison.Ordinal);

		void Add(ISshAlgorithmsBuilder scope)
		{
			if (name == "rsa2048-sha256")
			{
				scope.AddKeyExchange(CnsaHost.OWNER, new SshRsaKeyExchange());
			}
			else
			{
				scope.AddCipher(CnsaHost.OWNER, SshAesGcmCipher.Aes128PrivateName);
			}
		}

		ServiceProvider Build(bool profile)
		{
			ServiceCollection services = new();
			ISshBuilder builder = services.AddSsh();

			if (addedFirst)
			{
				builder.ConfigureAlgorithms(Add);
			}

			if (profile)
			{
				builder.UseCnsaProfile(CnsaHost.OWNER);
			}

			if (!addedFirst)
			{
				builder.ConfigureAlgorithms(Add);
			}

			return services.BuildServiceProvider();
		}
	}

	// A host key is judged by the signature algorithm alone, so that is where its size is checked too.
	[Theory]
	[InlineData(2048, false)]
	[InlineData(3072, true)]
	[Trait("Case", "TC-CNSA-002")]
	public async Task Signature_OfAnotherSizeThanTheProfiles_DoesNotVerify(int bits, bool accepted)
	{
		using ISshPrivateKey key = new SshRsaKeyType().Generate(bits);
		byte[] data = RandomNumberGenerator.GetBytes(64);
		ReadOnlyMemory<byte> signature = await key.SignAsync("rsa-sha2-512", data, Token);
		using ServiceProvider provider = CnsaHost.Create();
		Assert.True(CnsaHost.Registry(provider).PublicKeyAlgorithms.TryGet("rsa-sha2-512", out ISshPublicKeyAlgorithm? algorithm));

		Assert.Equal(accepted, algorithm.Verify(key.PublicKey, data, signature.Span));
	}

	// The server is refused before it reads anything, so no peer is needed.
	[Fact]
	[Trait("Case", "TC-CNSA-002")]
	public async Task ServerWithAHostKeyOfAnotherSize_DoesNotStart()
	{
		using ISshPrivateKey small = new SshRsaKeyType().Generate(2048);
		using ServiceProvider provider = CnsaHost.Create();
		(InMemoryCarrier near, InMemoryCarrier far) = InMemoryCarrier.CreatePair();
		await using (near)
		await using (far)
		{
			SshServerTransportOptions options = new() { Registry = CnsaHost.Registry(provider), HostKeys = [small] };

			await Assert.ThrowsAsync<ArgumentException>(() => SshTransport.AcceptAsync(far, options, Token).AsTask());
		}
	}

	[Fact]
	[Trait("Case", "TC-CNSA-006")]
	public void AlgorithmPutIntoTheRegistryLater_IsRefused()
	{
		using ServiceProvider provider = CnsaHost.Create();
		ISshRegistry registry = CnsaHost.Registry(provider);
		provider.GetRequiredService<IStartupValidator>().Validate();

		Assert.Throws<InvalidOperationException>(() => registry.Ciphers.Add(SshAesCtrCipher.Aes256));
		Assert.Throws<InvalidOperationException>(() => registry.PublicKeyAlgorithms.Replace(SshRsaAlgorithm.Sha256));
		Assert.Equal(["AEAD_AES_256_GCM"], registry.Ciphers.Names);
	}

	[Fact]
	[Trait("Case", "TC-CNSA-006")]
	public void ImpostorOfAProfileName_IsNotTakenIntoTheRegistry()
	{
		using ServiceProvider provider = CnsaHost.Create();
		ISshRegistry registry = CnsaHost.Registry(provider);

		Assert.Throws<InvalidOperationException>(() => registry.KeyExchanges.Replace(new KeyExchangeImpostor()));
		Assert.Throws<InvalidOperationException>(() => registry.PublicKeyAlgorithms.Replace(new PublicKeyImpostor()));
		Assert.Throws<InvalidOperationException>(() => registry.Ciphers.Replace(new CipherImpostor()));
		Assert.Throws<InvalidOperationException>(() => registry.KeyTypes.Replace(new KeyTypeImpostor()));
		Assert.True(registry.Ciphers.Remove(CnsaHost.AEAD));
		Assert.Throws<InvalidOperationException>(() => registry.Ciphers.Insert(0, new CipherImpostor()));
	}

	// An application's own method has no instance of the profile to compare with, so nothing replaces it later.
	[Fact]
	[Trait("Case", "TC-CNSA-006")]
	public void PluggedInMethod_IsNotReplacedInTheRegistry()
	{
		PluggedGroup group = new();
		using ServiceProvider provider = CnsaHost.Create(scope => scope.AddKeyExchange(CnsaHost.OWNER, group));
		ISshRegistry registry = CnsaHost.Registry(provider);

		Assert.Contains(group.Name, registry.KeyExchanges.Names);
		Assert.Throws<InvalidOperationException>(() => registry.KeyExchanges.Replace(new PluggedGroup()));
		Assert.True(registry.KeyExchanges.Remove(group.Name));
		Assert.Throws<InvalidOperationException>(() => registry.KeyExchanges.Add(new PluggedGroup()));
	}

	[Theory]
	[InlineData("ecdh-sha2-nistp384")]
	[InlineData("rsa-sha2-512")]
	[InlineData("AEAD_AES_256_GCM")]
	[InlineData("ecdsa-sha2-nistp384")]
	[Trait("Case", "TC-CNSA-006")]
	public void ImpostorAddedInPlaceOfABuiltIn_StopsTheStart(string name)
	{
		using ServiceProvider provider = CnsaHost.Create(scope => _ = name switch
		{
			"ecdh-sha2-nistp384" => scope.RemoveKeyExchange(CnsaHost.OWNER, name).AddKeyExchange(CnsaHost.OWNER, new KeyExchangeImpostor()),
			"rsa-sha2-512" => scope.RemovePublicKeyAlgorithm(CnsaHost.OWNER, name).AddPublicKeyAlgorithm(CnsaHost.OWNER, new PublicKeyImpostor()),
			"AEAD_AES_256_GCM" => scope.RemoveCipher(CnsaHost.OWNER, name).AddCipher(CnsaHost.OWNER, new CipherImpostor()),
			_ => scope.RemoveKeyType(CnsaHost.OWNER, name).AddKeyType(CnsaHost.OWNER, new KeyTypeImpostor()),
		});

		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(
			() => provider.GetRequiredService<IStartupValidator>().Validate());

		Assert.Contains(failure.Failures, text => text.Contains(name, StringComparison.Ordinal) && text.Contains("does not allow", StringComparison.Ordinal));
	}

	// A server key the client is told to trust is still judged by the sizes of the profile.
	[Theory]
	[InlineData(2048, false)]
	[InlineData(3072, true)]
	[Trait("Case", "TC-CNSA-002")]
	public async Task TrustedHostKey_OfAnotherSize_EndsTheExchange(int bits, bool accepted)
	{
		using ISshPrivateKey hostKey = new SshRsaKeyType().Generate(bits);
		using ServiceProvider client = CnsaHost.Create();
		using ServiceProvider server = CnsaHost.Create(profile: false);
		Task<(SshTransport Client, SshTransport Server)> connecting =
			CnsaHost.ConnectAsync(CnsaHost.Registry(client), CnsaHost.Registry(server), hostKey, Token);

		if (!accepted)
		{
			await Assert.ThrowsAnyAsync<SshException>(() => connecting);

			return;
		}

		(SshTransport near, SshTransport far) = await connecting;
		await using (near)
		await using (far)
		{
			Assert.Equal("rsa-sha2-512", near.Algorithms!.HostKey);
		}
	}

	public void Dispose() => _timeout.Dispose();

	/// <summary>The key exchange methods of an offer, without the names that only signal an extension.</summary>
	private static IEnumerable<string> Methods(SshKeyExchangeInit offer) => offer.KeyExchangeAlgorithms.Where(static name =>
		!name.StartsWith("ext-info-", StringComparison.Ordinal) && !name.StartsWith("kex-strict-", StringComparison.Ordinal));

	private static void KeepOnly(ISshRegistryList<ISshCipherAlgorithm> ciphers, string name)
	{
		foreach (string other in ciphers.Names.Where(other => other != name).ToArray())
		{
			ciphers.Remove(other);
		}

		Assert.Equal([name], ciphers.Names);
	}
}
