// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBSSH004 // The AES-GCM draft names are experimental.

using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Security.Cryptography;

using GoldBull.Ssh.Protocol.Doubles;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Protocol.Algorithms;

/// <summary>Which ciphers are offered and how one is chosen (RFC 4253 section 7.1; RFC 5647 section 5.1).</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CipherSelectionTests
{
	private const string OTHER = "other@goldbull.test";
	private const string SEPARATE = "separate@goldbull.test";

	private static readonly string[] _draftNames = ["aes128-gcm", "aes256-gcm"];
	private static readonly string[] _privateNames = ["aes128-gcm@openssh.com", "aes256-gcm@openssh.com"];

	private static readonly string[] _forbidden =
	[
		"arcfour", "arcfour128", "arcfour256", "none", "3des-ctr", "blowfish-cbc", "blowfish-ctr", "twofish-cbc",
		"twofish128-cbc", "twofish192-cbc", "twofish256-cbc", "twofish128-ctr", "twofish192-ctr", "twofish256-ctr",
		"serpent128-cbc", "serpent192-cbc", "serpent256-cbc", "serpent128-ctr", "serpent192-ctr", "serpent256-ctr",
		"idea-cbc", "idea-ctr", "cast128-cbc", "cast128-ctr", "chacha20-poly1305", "chacha20-poly1305@openssh.com",
	];

	[Fact]
	[Trait("Case", "TC-CIPHER-001")]
	public void DefaultCiphers_AreTheAesModes()
	{
		using ServiceProvider provider = DefaultServer.Host();

		Assert.Equal(
			((string[])
			[
				SshCipherNames.AEAD_AES_128_GCM, SshCipherNames.AEAD_AES_256_GCM, .. _privateNames,
				SshCipherNames.AES128_CTR, SshCipherNames.AES192_CTR, SshCipherNames.AES256_CTR,
			]).Order(StringComparer.Ordinal),
			TestHost.Registry(provider).Ciphers.Names.Order(StringComparer.Ordinal));
	}

	[Theory]
	[InlineData("aes128-cbc", "3des-cbc")]
	[Trait("Case", "TC-CIPHER-002")]
	public async Task PeerWithOnlyLegacyCiphers_GetsAKeyExchangeFailure(string first, string second) =>
		await AssertCipherRefusedAsync(first, second);

	[Fact]
	[Trait("Case", "TC-CIPHER-003")]
	public void ForbiddenCiphers_AreNotRegistered()
	{
		using ServiceProvider provider = DefaultServer.Host();
		using ServiceProvider experimental = DefaultServer.Host(static scope => scope
			.AddCipher(TestHost.OWNER, SshAesGcmCipher.Aes128)
			.AddCipher(TestHost.OWNER, SshAesGcmCipher.Aes256));

		foreach (ServiceProvider registration in (ServiceProvider[])[provider, experimental])
		{
			Assert.Empty(TestHost.Registry(registration).Ciphers.Names.Intersect(_forbidden, StringComparer.Ordinal));
		}
	}

	[Fact]
	[Trait("Case", "TC-CIPHER-004")]
	public async Task PeerWithOnlyForbiddenCiphers_GetsAKeyExchangeFailureAndNothingElse() =>
		await AssertCipherRefusedAsync("arcfour", "none");

	[Fact]
	[Trait("Case", "TC-CIPHER-012")]
	public async Task EachDirection_TakesItsOwnFirstChoiceAndKeys()
	{
		await using PeerSession session = new();
		CryptoLog log = new();
		SshServerTransportOptions options = PeerSession.ServerOptions(TestRegistry.Default(log));
		options.Registry.Ciphers.Add(new PlainCipher(SshCipherNames.AES128_CTR) { Log = log });
		options.Registry.Ciphers.Add(new PlainCipher(SshCipherNames.AES256_CTR) { Log = log });
		ToySigner signer = new(TestRegistry.HOST_KEY);
		options.HostKeys = [signer];
		PeerKexInit init = new()
		{
			CipherClientToServer = [SshCipherNames.AES128_CTR, SshCipherNames.AES256_CTR],
			CipherServerToClient = [SshCipherNames.AES256_CTR, SshCipherNames.AES128_CTR],
		};

		await using SshTransport transport = await session.ConnectServerAsync(options, init);

		Assert.Equal(SshCipherNames.AES128_CTR, transport.Algorithms?.CipherClientToServer);
		Assert.Equal(SshCipherNames.AES256_CTR, transport.Algorithms?.CipherServerToClient);
		Assert.Equal(SshCipherNames.AES256_CTR, log.Keys.Single(static key => key.Outbound).Algorithm);
		Assert.Equal(SshCipherNames.AES128_CTR, log.Keys.Single(static key => !key.Outbound).Algorithm);
		byte[] secret = KexPeer.Str(ToyKeyExchange.SharedSecret.Span);
		byte[] fields =
		[
			.. KexPeer.Str(signer.PublicKey.Blob.Span),
			.. KexPeer.Str(ToyKeyExchange.ClientValue.Span),
			.. KexPeer.Str(ToyKeyExchange.ServerValue.Span),
		];
		byte[] hash = KexPeer.ExchangeHash(HashAlgorithmName.SHA256, session, init, sutIsServer: true, fields, secret);
		KexPeer.AssertKeys(log, sutIsServer: true, HashAlgorithmName.SHA256, secret, hash);
	}

	[Fact]
	[Trait("Case", "TC-CIPHER-022")]
	public async Task GcmNames_AppearInNoMacList()
	{
		await using PeerSession session = new();
		SshClientTransportOptions options = PeerSession.ClientOptions();
		options.Registry.Ciphers.Add(SshAesGcmCipher.Aes128);
		options.Registry.Ciphers.Add(SshAesGcmCipher.Aes256);
		options.Registry.Ciphers.Add(SshAesGcmCipher.Aes128PrivateName);
		options.Registry.Ciphers.Add(SshAesGcmCipher.Aes256PrivateName);
		_ = session.StartClient(options);
		await session.ExchangeIdentificationAsync();

		SshKeyExchangeInit init = SshKeyExchangeInit.Parse(await session.ReadKexInitAsync());

		foreach (string name in (string[])[.. _draftNames, .. _privateNames])
		{
			Assert.Contains(name, init.EncryptionClientToServer);
			Assert.Contains(name, init.EncryptionServerToClient);
			Assert.DoesNotContain(name, init.MacClientToServer);
			Assert.DoesNotContain(name, init.MacServerToClient);
		}
	}

	[Theory]
	[InlineData(true, false)]
	[InlineData(false, false)]
	[InlineData(true, true)]
	[InlineData(false, true)]
	[Trait("Case", "TC-CIPHER-023")]
	public async Task SelectedGcm_SkipsTheMacNegotiation(bool first, bool bothDirections)
	{
		await using PeerSession session = new();
		SshServerTransportOptions options = PeerSession.ServerOptions();
		options.Registry.Ciphers.Add(SshAesGcmCipher.Aes256);
		options.Registry.Ciphers.Add(new PlainCipher(SEPARATE) { MacMode = SshCipherMacMode.Separate });
		string[] gcm = first ? ["aes256-gcm"] : [OTHER, "aes256-gcm"];
		PeerKexInit init = new()
		{
			CipherServerToClient = [SEPARATE],
			CipherClientToServer = gcm,
			MacClientToServer = ["none-in-common@goldbull.test"],
		};

		if (bothDirections)
		{
			init = init with { CipherServerToClient = gcm, MacServerToClient = ["none-in-common@goldbull.test"] };
		}

		await using SshTransport transport = await session.ConnectServerAsync(options, init);

		Assert.Equal("aes256-gcm", transport.Algorithms?.CipherClientToServer);
		Assert.Null(transport.Algorithms?.MacClientToServer);
		Assert.Equal(bothDirections, transport.Algorithms?.MacServerToClient is null);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[Trait("Case", "TC-CIPHER-024")]
	public async Task AeadName_InOneListOnly_FailsTheNegotiation(bool asCipher)
	{
		await using PeerSession session = new();
		SshServerTransportOptions options = PeerSession.ServerOptions();
		options.Registry.Ciphers.Add(SshAesGcmCipher.AeadAes256);
		options.Registry.Ciphers.Add(new PlainCipher(SEPARATE) { MacMode = SshCipherMacMode.Separate });
		_ = session.StartServer(options);
		await session.ExchangeIdentificationAsync();
		string[] aead = [SshCipherNames.AEAD_AES_256_GCM];
		PeerKexInit init = asCipher
			? new() { CipherClientToServer = aead, CipherServerToClient = aead }
			: new() { CipherClientToServer = [SEPARATE], CipherServerToClient = [SEPARATE], MacClientToServer = aead, MacServerToClient = aead };

		await session.ExchangeKexInitAsync(init);

		await session.ExpectDisconnectAsync(SshDisconnectReason.KeyExchangeFailed);
	}

	[Fact]
	[Trait("Case", "TC-CIPHER-024")]
	public async Task AeadName_InBothLists_Succeeds()
	{
		await using PeerSession session = new();
		SshServerTransportOptions options = PeerSession.ServerOptions();
		options.Registry.Ciphers.Add(SshAesGcmCipher.AeadAes256);
		string[] aead = [SshCipherNames.AEAD_AES_256_GCM];
		PeerKexInit init = new() { CipherClientToServer = aead, CipherServerToClient = aead, MacClientToServer = aead, MacServerToClient = aead };

		await using SshTransport transport = await session.ConnectServerAsync(options, init);

		Assert.Equal(SshCipherNames.AEAD_AES_256_GCM, transport.Algorithms?.CipherClientToServer);
	}

	// A peer that knows the @openssh.com names only, and no MAC of ours, against the default registration.
	[Theory]
	[InlineData("aes128-gcm@openssh.com")]
	[InlineData("aes256-gcm@openssh.com")]
	[Trait("Case", "TC-CIPHER-025")]
	public async Task PrivateName_IsNegotiatedByDefault_WithoutAMac(string name)
	{
		using ServiceProvider provider = DefaultServer.Host();
		await using PeerSession session = new();
		using EcdsaHostKey hostKey = new();
		SshServerTransportOptions options = PeerSession.ServerOptions();
		options.Registry = TestHost.Registry(provider);
		options.HostKeys = [hostKey];
		_ = session.StartServer(options);
		await session.ExchangeIdentificationAsync();
		SshKeyExchangeInit offered = SshKeyExchangeInit.Parse(await session.ReadKexInitAsync());

		PeerKexInit peer = DefaultServer.Init() with
		{
			CipherClientToServer = [name],
			CipherServerToClient = [name],
			MacClientToServer = ["none-in-common@goldbull.test"],
			MacServerToClient = ["none-in-common@goldbull.test"],
		};
		SshNegotiatedAlgorithms chosen = SshNegotiator.Negotiate(SshKeyExchangeInit.Parse(peer.ToPayload()), offered, options.Registry).Algorithms;

		Assert.Equal((name, name), (chosen.CipherClientToServer, chosen.CipherServerToClient));
		Assert.Equal((null, null), (chosen.MacClientToServer, chosen.MacServerToClient));
	}

	// A mark would make a consumer opt in to use what the libraries already offer.
	[Theory]
	[InlineData(nameof(SshAesGcmCipher.Aes128), true)]
	[InlineData(nameof(SshAesGcmCipher.Aes256), true)]
	[InlineData(nameof(SshAesGcmCipher.Aes128PrivateName), false)]
	[InlineData(nameof(SshAesGcmCipher.Aes256PrivateName), false)]
	[InlineData(nameof(SshAesGcmCipher.AeadAes128), false)]
	[InlineData(nameof(SshAesGcmCipher.AeadAes256), false)]
	[Trait("Case", "TC-CIPHER-026")]
	public void ExperimentalMark_IsOnTheUnsuffixedDraftNamesOnly(string member, bool marked)
	{
		PropertyInfo property = typeof(SshAesGcmCipher).GetProperty(member)!;

		Assert.Equal(marked, property.IsDefined(typeof(ExperimentalAttribute), inherit: false));
	}

	[Fact]
	[Trait("Case", "TC-CIPHER-026")]
	public async Task DraftNames_AreOffUntilAdded()
	{
		using ServiceProvider provider = DefaultServer.Host();
		ISshRegistry registry = TestHost.Registry(provider);

		Assert.Empty(registry.Ciphers.Names.Intersect(_draftNames, StringComparer.Ordinal));
		Assert.Contains(SshCipherNames.AEAD_AES_128_GCM, registry.Ciphers.Names);
		Assert.Contains(SshCipherNames.AEAD_AES_256_GCM, registry.Ciphers.Names);
		await DefaultServer.AssertRefusesAsync(
			registry,
			DefaultServer.Init() with { CipherClientToServer = _draftNames, CipherServerToClient = _draftNames },
			SshAlgorithmCategory.Cipher);
	}

	private static async Task AssertCipherRefusedAsync(params string[] ciphers)
	{
		using ServiceProvider provider = DefaultServer.Host();

		await DefaultServer.AssertRefusesAsync(
			TestHost.Registry(provider),
			DefaultServer.Init() with { CipherClientToServer = ciphers, CipherServerToClient = ciphers },
			SshAlgorithmCategory.Cipher);
	}
}
