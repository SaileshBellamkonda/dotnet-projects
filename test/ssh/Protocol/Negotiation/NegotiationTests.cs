// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

using GoldBull.Ssh.Protocol.Doubles;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Protocol.Negotiation;

/// <summary>Algorithm negotiation of RFC 4253 section 7.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class NegotiationTests
{
	private const string A = "a@goldbull.test";
	private const string B = "b@goldbull.test";
	private const string C = "c@goldbull.test";

	[Fact]
	[Trait("Case", "TC-NEG-001")]
	public async Task KexInit_HasItsFieldsAndNothingMore()
	{
		await using PeerSession session = new();
		_ = session.StartClient();
		await session.ExchangeIdentificationAsync();

		PeerDataReader reader = new(await session.ReadKexInitAsync());

		Assert.Equal(SshMessageNumbers.KEXINIT, reader.ReadByte());

		for (int index = 0; index < 16; index++)
		{
			reader.ReadByte();
		}

		for (int list = 0; list < 10; list++)
		{
			reader.ReadNameList();
		}

		reader.ReadBoolean();
		Assert.Equal(0u, reader.ReadUInt32());
		Assert.Equal(0, reader.Remaining);
	}

	[Fact]
	[Trait("Case", "TC-NEG-002")]
	public async Task Cookie_IsFreshForEveryKexInit()
	{
		await using PeerSession session = new();
		await using SshTransport transport = await session.ConnectServerAsync();
		List<string> cookies = [Cookie(session.SutKexInit)];

		for (int exchange = 0; exchange < 2; exchange++)
		{
			await session.RekeyAsync(sutIsServer: true);
			cookies.Add(Cookie(session.SutKexInit));
		}

		Assert.Equal(3, cookies.Distinct(StringComparer.Ordinal).Count());
	}

	[Fact]
	[Trait("Case", "TC-NEG-003")]
	public async Task KexInit_KeepsTheConfiguredOrder()
	{
		await using PeerSession session = new();
		_ = session.StartClient(PeerSession.ClientOptions(Registry(B, A)));
		await session.ExchangeIdentificationAsync();

		SshKeyExchangeInit init = SshKeyExchangeInit.Parse(await session.ReadKexInitAsync());

		Assert.Equal([B, A], init.KeyExchangeAlgorithms.Where(static name => name is A or B));
		Assert.Equal([B, A], init.EncryptionClientToServer);
	}

	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	[InlineData(2)]
	[InlineData(3)]
	[InlineData(4)]
	[InlineData(5)]
	[InlineData(6)]
	[InlineData(7)]
	[Trait("Case", "TC-NEG-004")]
	public Task EmptyAlgorithmList_IsAProtocolError(int list)
	{
		PeerKexInit init = list switch
		{
			0 => new() { KeyExchange = [] },
			1 => new() { HostKey = [] },
			2 => new() { CipherClientToServer = [] },
			3 => new() { CipherServerToClient = [] },
			4 => new() { MacClientToServer = [] },
			5 => new() { MacServerToClient = [] },
			6 => new() { CompressionClientToServer = [] },
			_ => new() { CompressionServerToClient = [] },
		};

		return AssertDisconnectAsync(init.ToPayload(), SshDisconnectReason.ProtocolError);
	}

	[Theory]
	[InlineData("")]
	[InlineData("en-US,fr")]
	[Trait("Case", "TC-NEG-005")]
	public Task Languages_HaveNoEffect(string list)
	{
		ArgumentNullException.ThrowIfNull(list);
		string[] languages = list.Split(',', StringSplitOptions.RemoveEmptyEntries);

		return AssertConnectsAsync(new PeerKexInit { LanguagesClientToServer = languages, LanguagesServerToClient = languages });
	}

	[Fact]
	[Trait("Case", "TC-NEG-006")]
	public void SamePreferredMethod_IsChosen() =>
		Assert.Equal(A, Negotiate(Init([A, B]), Init([A, C]), Registry(A, B, C)).KeyExchange);

	[Fact]
	[Trait("Case", "TC-NEG-007")]
	public void DifferentPreferences_FollowTheClient()
	{
		TestRegistry registry = Registry(A, B, C);

		Assert.Equal(B, Negotiate(Init([B, A, C]), Init([C, A, B]), registry).KeyExchange);
		Assert.Equal(C, Negotiate(Init([C, A, B]), Init([B, A, C]), registry).KeyExchange);
	}

	[Fact]
	[Trait("Case", "TC-NEG-008")]
	public void MethodWhoseHostKeyNeedIsNotMet_IsPassedOver()
	{
		TestRegistry registry = Registry(A);
		registry.KeyExchanges.Replace(new ToyKeyExchange(A) { RequiredHostKeyCapabilities = SshHostKeyCapabilities.Encryption });
		registry.KeyExchanges.Add(new ToyKeyExchange(B));

		Assert.Equal(B, Negotiate(Init([A, B], [A]), Init([A, B], [A]), registry).KeyExchange);
	}

	[Fact]
	[Trait("Case", "TC-NEG-009")]
	public void HostKeyAlgorithm_MeetsTheNeedOfTheMethod()
	{
		TestRegistry registry = Registry(A, B);
		registry.PublicKeyAlgorithms.Replace(new ToyPublicKeyAlgorithm(A) { Capabilities = SshHostKeyCapabilities.Encryption });

		Assert.Equal(B, Negotiate(Init([A], [A, B]), Init([A], [A, B]), registry).HostKey);
	}

	[Fact]
	[Trait("Case", "TC-NEG-010")]
	public void CiphersMacsAndCompression_AreChosenPerDirection()
	{
		SshKeyExchangeInit client = Init([A]) with
		{
			EncryptionClientToServer = [B, A],
			EncryptionServerToClient = [A, B],
			MacClientToServer = [B, A],
			MacServerToClient = [A, B],
			CompressionClientToServer = [B, A],
			CompressionServerToClient = [A, B],
		};
		SshKeyExchangeInit server = Init([A]) with
		{
			EncryptionClientToServer = [A, B],
			EncryptionServerToClient = [B, A],
			MacClientToServer = [A, B],
			MacServerToClient = [B, A],
			CompressionClientToServer = [A, B],
			CompressionServerToClient = [B, A],
		};

		SshNegotiatedAlgorithms chosen = Negotiate(client, server, Registry(A, B));

		Assert.Equal((B, A), (chosen.CipherClientToServer, chosen.CipherServerToClient));
		Assert.Equal((B, A), (chosen.MacClientToServer, chosen.MacServerToClient));
		Assert.Equal((B, A), (chosen.CompressionClientToServer, chosen.CompressionServerToClient));
	}

	[Fact]
	[Trait("Case", "TC-NEG-011")]
	public async Task NoCommonMethod_FailsBeforeAnythingIsDerived()
	{
		await using PeerSession session = new();
		CryptoLog log = new();
		Task<SshTransport> transport = session.StartServer(PeerSession.ServerOptions(TestRegistry.Default(log)));
		await session.ExchangeIdentificationAsync();
		await session.ExchangeKexInitAsync(new PeerKexInit { KeyExchange = [A] });

		await session.ExpectDisconnectAsync(SshDisconnectReason.KeyExchangeFailed);
		await Assert.ThrowsAnyAsync<SshException>(() => transport);
		Assert.Empty(log.Keys);
	}

	[Theory]
	[InlineData(SshAlgorithmCategory.HostKey, true)]
	[InlineData(SshAlgorithmCategory.Cipher, true)]
	[InlineData(SshAlgorithmCategory.Cipher, false)]
	[InlineData(SshAlgorithmCategory.Mac, true)]
	[InlineData(SshAlgorithmCategory.Mac, false)]
	[InlineData(SshAlgorithmCategory.Compression, true)]
	[InlineData(SshAlgorithmCategory.Compression, false)]
	[Trait("Case", "TC-NEG-012")]
	public void NoCommonAlgorithm_Fails(SshAlgorithmCategory category, bool clientToServer)
	{
		SshKeyExchangeInit server = Init([A]);
		server = (category, clientToServer) switch
		{
			(SshAlgorithmCategory.HostKey, _) => server with { ServerHostKeyAlgorithms = [B] },
			(SshAlgorithmCategory.Cipher, true) => server with { EncryptionClientToServer = [B] },
			(SshAlgorithmCategory.Cipher, false) => server with { EncryptionServerToClient = [B] },
			(SshAlgorithmCategory.Mac, true) => server with { MacClientToServer = [B] },
			(SshAlgorithmCategory.Mac, false) => server with { MacServerToClient = [B] },
			(_, true) => server with { CompressionClientToServer = [B] },
			_ => server with { CompressionServerToClient = [B] },
		};

		SshNegotiationException exception = Assert.Throws<SshNegotiationException>(() => Negotiate(Init([A]), server, Registry(A, B)));

		Assert.Equal(SshDisconnectReason.KeyExchangeFailed, exception.DisconnectReason);
		Assert.Equal(category, exception.Category);
	}

	[Fact]
	[Trait("Case", "TC-NEG-013")]
	public void None_IsChosenOnlyWhenBothListIt()
	{
		TestRegistry registry = Registry(A);
		registry.Compressions.Add(new CopyCompression(TestRegistry.NO_COMPRESSION));
		SshKeyExchangeInit client = Init([A]) with { CompressionClientToServer = ["none"], CompressionServerToClient = ["none"] };

		SshNegotiationException exception = Assert.Throws<SshNegotiationException>(() => Negotiate(client, Init([A]), registry));

		Assert.Equal(SshDisconnectReason.KeyExchangeFailed, exception.DisconnectReason);
		Assert.Equal("none", Negotiate(client, client, registry).CompressionClientToServer);
	}

	[Fact]
	[Trait("Case", "TC-NEG-014")]
	[Trait("Category", "Pending")]
	public void HostKeyAlgorithmWithoutACapability_StopsTheHost() =>
		AssertHostDoesNotStart(
			static scope => scope.AddPublicKeyAlgorithm(TestHost.OWNER, new ToyPublicKeyAlgorithm(A) { Capabilities = SshHostKeyCapabilities.None }),
			A);

	[Fact]
	[Trait("Case", "TC-NEG-014")]
	[Trait("Category", "Pending")]
	public void MethodWithoutAHostKeyNeed_StopsTheHost() =>
		AssertHostDoesNotStart(
			static scope => scope.AddKeyExchange(TestHost.OWNER, new ToyKeyExchange(B) { RequiredHostKeyCapabilities = SshHostKeyCapabilities.None }),
			B);

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[Trait("Case", "TC-NEG-015")]
	public async Task GuessFlag_IsSetExactlyWhenAPacketFollows(bool guess)
	{
		await using PeerSession session = new();
		SshClientTransportOptions options = PeerSession.ClientOptions();
		options.SendGuessedKeyExchange = guess;
		_ = session.StartClient(options);
		await session.ExchangeIdentificationAsync();

		SshKeyExchangeInit init = SshKeyExchangeInit.Parse(await session.ReadKexInitAsync());

		Assert.Equal(guess, init.FirstKexPacketFollows);
		Task<byte[]> next = session.ReadAsync();
		await Task.Delay(200, session.Token);
		Assert.Equal(guess, next.IsCompleted);
	}

	[Fact]
	[Trait("Case", "TC-NEG-016")]
	public async Task RightGuess_IsNotSentAgainByTheClient()
	{
		await using PeerSession session = new();
		SshClientTransportOptions options = PeerSession.ClientOptions();
		options.SendGuessedKeyExchange = true;
		_ = session.StartClient(options);
		await session.ExchangeIdentificationAsync();
		await session.ReadKexInitAsync();
		await session.ExpectAsync(ToyKeyExchange.CLIENT_MESSAGE);
		await session.SendAsync(new PeerKexInit().ToPayload());
		await session.SendAsync(PeerSession.ServerMessage());

		await session.ExpectAsync(SshMessageNumbers.NEWKEYS);
	}

	[Fact]
	[Trait("Case", "TC-NEG-016")]
	public async Task RightGuess_IsTheFirstMessageOfTheExchange()
	{
		await using PeerSession session = new();
		_ = session.StartServer();
		await session.ExchangeIdentificationAsync();
		await session.SendAsync(new PeerKexInit { FirstKexPacketFollows = true }.ToPayload());
		await session.SendAsync(PeerSession.ClientMessage());
		await session.ReadKexInitAsync();

		await session.ExpectAsync(ToyKeyExchange.SERVER_MESSAGE);
	}

	[Fact]
	[Trait("Case", "TC-NEG-017")]
	public Task WrongGuessOfTheMethod_IsDiscarded() =>
		AssertDiscardsGuessAsync(new PeerKexInit { KeyExchange = [A, TestRegistry.KEY_EXCHANGE], FirstKexPacketFollows = true });

	[Fact]
	[Trait("Case", "TC-NEG-018")]
	public Task WrongGuessOfTheHostKeyAlgorithm_IsDiscarded() =>
		AssertDiscardsGuessAsync(new PeerKexInit { HostKey = [A, TestRegistry.HOST_KEY], FirstKexPacketFollows = true });

	[Fact]
	[Trait("Case", "TC-NEG-019")]
	public async Task GuessThatNeverArrives_EndsAtTheHandshakeTimeout()
	{
		await using PeerSession session = new();
		ManualTimeProvider clock = new();
		SshServerTransportOptions options = PeerSession.ServerOptions();
		options.TimeProvider = clock;
		_ = session.StartServer(options);
		await session.ExchangeIdentificationAsync();
		await session.ExchangeKexInitAsync(new PeerKexInit { FirstKexPacketFollows = true });
		Task ended = session.ExpectDisconnectAsync(SshDisconnectReason.KeyExchangeFailed);

		clock.Advance(TimeSpan.FromSeconds(29));
		await Task.Delay(100, session.Token);
		Assert.False(ended.IsCompleted);

		clock.Advance(TimeSpan.FromSeconds(1));
		await ended;
	}

	[Fact]
	[Trait("Case", "TC-NEG-020")]
	[Trait("Category", "Pending")]
	public void DefaultMethods_AreOrderedByStrength()
	{
		using ServiceProvider provider = Host(static _ => { });
		string[] hybrids = MLKem.IsSupported ? [SshKeyExchangeNames.MLKEM1024_NISTP384_SHA384, SshKeyExchangeNames.MLKEM768_NISTP256_SHA256] : [];

		Assert.Equal(
			[.. hybrids, SshKeyExchangeNames.ECDH_SHA2_NISTP521, SshKeyExchangeNames.ECDH_SHA2_NISTP384, SshKeyExchangeNames.ECDH_SHA2_NISTP256],
			TestHost.Registry(provider).KeyExchanges.Names);
	}

	[Fact]
	[Trait("Case", "TC-NEG-021")]
	[Trait("Category", "Pending")]
	public void DefaultLists_HoldNothingWeak()
	{
		using ServiceProvider provider = Host(static _ => { });
		ISshRegistry registry = TestHost.Registry(provider);
		string[] offered =
		[
			.. registry.KeyExchanges.Names, .. registry.PublicKeyAlgorithms.Names, .. registry.Ciphers.Names,
			.. registry.Macs.Names, .. registry.Compressions.Names,
		];
		string[] weak = ["sha1", "md5", "rsa1024", "rsa2048", "ssh-rsa", "ssh-dss", "arcfour", "3des", "-cbc", "-gcm@", "zlib", "group1-"];

		Assert.NotEmpty(offered);
		Assert.DoesNotContain(offered, name => weak.Any(part => name.Contains(part, StringComparison.Ordinal)));
		Assert.DoesNotContain("none", registry.Ciphers.Names);
		Assert.DoesNotContain("none", registry.Macs.Names);
	}

	[Fact]
	[Trait("Case", "TC-NEG-022")]
	[Trait("Category", "Pending")]
	public void AddedSha1Method_GoesLast()
	{
		using ServiceProvider provider = Host(static scope => scope.AddKeyExchange(TestHost.OWNER, new ToyKeyExchange(A) { Hash = ToyHash.Sha1 }));

		Assert.Equal(A, TestHost.Registry(provider).KeyExchanges.Names[^1]);
	}

	[Theory]
	[InlineData("")]
	[InlineData("bad name")]
	[InlineData("bad\0name")]
	[InlineData("é")]
	[Trait("Case", "TC-NEG-023")]
	public Task MalformedNameList_IsAProtocolError(string name) =>
		AssertDisconnectAsync(PeerKexInit.With(name).ToPayload(), SshDisconnectReason.ProtocolError);

	[Fact]
	[Trait("Case", "TC-NEG-024")]
	public Task LongAndUnknownNames_AreSkipped() =>
		AssertConnectsAsync(new PeerKexInit { KeyExchange = [new string('u', 1000), "x@example.com", TestRegistry.KEY_EXCHANGE] });

	[Fact]
	[Trait("Case", "TC-NEG-025")]
	public void RepeatedNames_AreIgnored() =>
		Assert.Equal(A, Negotiate(Init([A, A, B]), Init([B, A]), Registry(A, B)).KeyExchange);

	[Fact]
	[Trait("Case", "TC-NEG-026")]
	public void VeryLargeLists_AreNegotiatedInLinearTime()
	{
		TimeSpan once = Time(12000);
		TimeSpan twice = Time(24000);

		Assert.True(twice < TimeSpan.FromSeconds(1), $"Took {twice}.");
		Assert.True(twice < (once * 3) + TimeSpan.FromMilliseconds(20), $"{once} then {twice}.");

		static TimeSpan Time(int unknown)
		{
			byte[] payload = new PeerKexInit
			{
				KeyExchange = [.. Enumerable.Range(0, unknown).Select(static index => $"u{index}"), A],
				HostKey = [A],
				CipherClientToServer = [A],
				CipherServerToClient = [A],
				MacClientToServer = [A],
				MacServerToClient = [A],
				CompressionClientToServer = [A],
				CompressionServerToClient = [A],
			}.ToPayload();
			TestRegistry registry = Registry(A);
			TimeSpan best = TimeSpan.MaxValue;

			for (int run = 0; run < 5; run++)
			{
				long start = Stopwatch.GetTimestamp();
				Assert.Equal(A, Negotiate(SshKeyExchangeInit.Parse(payload), Init([A]), registry).KeyExchange);
				TimeSpan elapsed = Stopwatch.GetElapsedTime(start);
				best = elapsed < best ? elapsed : best;
			}

			return best;
		}
	}

	[Fact]
	[Trait("Case", "TC-NEG-027")]
	public async Task ReservedField_IsIgnored_AndTheHashCoversThePayloadAsReceived()
	{
		await using PeerSession session = new();
		ToySigner signer = new(TestRegistry.HOST_KEY);
		SshServerTransportOptions options = PeerSession.ServerOptions();
		options.HostKeys = [signer];
		PeerKexInit init = new() { Reserved = uint.MaxValue };
		await using SshTransport transport = await session.ConnectServerAsync(options, init);

		byte[] hashed = new PeerDataWriter()
			.WriteString(ScriptedPeer.IDENTIFICATION)
			.WriteString(session.SutIdentification)
			.WriteString(init.ToPayload())
			.WriteString(session.SutKexInit)
			.WriteString(signer.PublicKey.Blob.Span)
			.WriteString(ToyKeyExchange.ClientValue.Span)
			.WriteString(ToyKeyExchange.ServerValue.Span)
			.WriteString(ToyKeyExchange.SharedSecret.Span)
			.ToArray();

		Assert.Equal(SHA256.HashData(hashed), Assert.Single(signer.Signed));
	}

	[Fact]
	[Trait("Case", "TC-NEG-028")]
	public Task TrailingByte_IsAProtocolError() =>
		AssertDisconnectAsync([.. new PeerKexInit().ToPayload(), 0], SshDisconnectReason.ProtocolError);

	[Theory]
	[InlineData(10)]
	[InlineData(25)]
	[InlineData(-5)]
	[Trait("Case", "TC-NEG-029")]
	public Task TruncatedKexInit_IsAProtocolError(int length)
	{
		byte[] payload = new PeerKexInit().ToPayload();

		return AssertDisconnectAsync(payload[..(length < 0 ? payload.Length + length : length)], SshDisconnectReason.ProtocolError);
	}

	[Fact]
	[Trait("Case", "TC-NEG-030")]
	public void PluggedInAlgorithms_NegotiateLikeAnyOther()
	{
		SshNegotiatedAlgorithms both = NegotiateOffers(Registry(A, B), Registry(A, B));

		Assert.Equal((A, A), (both.KeyExchange, both.CipherClientToServer));

		SshNegotiatedAlgorithms one = NegotiateOffers(Registry(A, B), Registry(B));

		Assert.Equal((B, B), (one.KeyExchange, one.CipherClientToServer));

		SshNegotiationException exception = Assert.Throws<SshNegotiationException>(static () => NegotiateOffers(Registry(A), Registry(B)));

		Assert.Equal(SshDisconnectReason.KeyExchangeFailed, exception.DisconnectReason);

		static SshNegotiatedAlgorithms NegotiateOffers(TestRegistry client, TestRegistry server) =>
			Negotiate(SshKeyExchangeInit.Create(client, new FakeRandom()), SshKeyExchangeInit.Create(server, new FakeRandom()), client);
	}

	[Theory]
	[InlineData(SshAlgorithmCategory.KeyExchange)]
	[InlineData(SshAlgorithmCategory.HostKey)]
	[InlineData(SshAlgorithmCategory.Cipher)]
	[InlineData(SshAlgorithmCategory.Mac)]
	[InlineData(SshAlgorithmCategory.Compression)]
	[Trait("Case", "TC-NEG-031")]
	[Trait("Category", "Pending")]
	public void RemovingAWholeCategory_StopsTheHost(SshAlgorithmCategory category)
	{
		string[] names;

		using (ServiceProvider defaults = Host(static _ => { }))
		{
			ISshRegistry registry = TestHost.Registry(defaults);
			names = [.. category switch
			{
				SshAlgorithmCategory.KeyExchange => registry.KeyExchanges.Names,
				SshAlgorithmCategory.HostKey => registry.PublicKeyAlgorithms.Names,
				SshAlgorithmCategory.Cipher => registry.Ciphers.Names,
				SshAlgorithmCategory.Mac => registry.Macs.Names,
				_ => registry.Compressions.Names,
			}];
		}

		using ServiceProvider provider = Host(scope =>
		{
			foreach (string name in names)
			{
				_ = category switch
				{
					SshAlgorithmCategory.KeyExchange => scope.RemoveKeyExchange(TestHost.OWNER, name),
					SshAlgorithmCategory.HostKey => scope.RemovePublicKeyAlgorithm(TestHost.OWNER, name),
					SshAlgorithmCategory.Cipher => scope.RemoveCipher(TestHost.OWNER, name),
					SshAlgorithmCategory.Mac => scope.RemoveMac(TestHost.OWNER, name),
					_ => scope.RemoveCompression(TestHost.OWNER, name),
				};
			}
		});

		Assert.Throws<OptionsValidationException>(() => TestHost.Start(provider));
	}

	private static ServiceProvider Host(Action<ISshAlgorithmsBuilder> configure)
	{
		ServiceCollection services = new();
		services.AddSsh().ConfigureAlgorithms(configure);

		return services.BuildServiceProvider();
	}

	private static void AssertHostDoesNotStart(Action<ISshAlgorithmsBuilder> configure, string name)
	{
		using ServiceProvider provider = Host(configure);

		OptionsValidationException exception = Assert.Throws<OptionsValidationException>(() => TestHost.Start(provider));

		Assert.Contains(name, exception.Message, StringComparison.Ordinal);
	}

	/// <summary>A registry that holds one toy algorithm of every category under each name.</summary>
	private static TestRegistry Registry(params string[] names)
	{
		TestRegistry registry = new();

		foreach (string name in names)
		{
			registry.KeyExchanges.Add(new ToyKeyExchange(name));
			registry.PublicKeyAlgorithms.Add(new ToyPublicKeyAlgorithm(name));
			// Separate, so that a MAC is negotiated too.
			registry.Ciphers.Add(new PlainCipher(name) { MacMode = SshCipherMacMode.Separate });
			registry.Macs.Add(new SequenceMac(name));
			registry.Compressions.Add(new CopyCompression(name));
		}

		return registry;
	}

	private static SshKeyExchangeInit Init(IReadOnlyList<string> keyExchange, IReadOnlyList<string>? hostKey = null) =>
		new()
		{
			Cookie = new byte[16],
			KeyExchangeAlgorithms = keyExchange,
			ServerHostKeyAlgorithms = hostKey ?? [A],
			EncryptionClientToServer = [A],
			EncryptionServerToClient = [A],
			MacClientToServer = [A],
			MacServerToClient = [A],
			CompressionClientToServer = [A],
			CompressionServerToClient = [A],
		};

	private static SshNegotiatedAlgorithms Negotiate(SshKeyExchangeInit client, SshKeyExchangeInit server, ISshRegistry registry) =>
		SshNegotiator.Negotiate(client, server, registry).Algorithms;

	private static string Cookie(byte[] kexInit) => Convert.ToHexString(kexInit.AsSpan(1, 16));

	private static async Task AssertDisconnectAsync(byte[] kexInit, SshDisconnectReason reason)
	{
		await using PeerSession session = new();
		_ = session.StartServer();
		await session.ExchangeIdentificationAsync();
		await session.SendAsync(kexInit);

		await session.ExpectDisconnectAsync(reason);
	}

	private static async Task AssertConnectsAsync(PeerKexInit init)
	{
		await using PeerSession session = new();
		await using SshTransport transport = await session.ConnectServerAsync(init: init);

		Assert.Equal(TestRegistry.KEY_EXCHANGE, transport.Algorithms?.KeyExchange);
	}

	private static async Task AssertDiscardsGuessAsync(PeerKexInit init)
	{
		await using PeerSession session = new();
		_ = session.StartServer();
		await session.ExchangeIdentificationAsync();
		await session.SendAsync(init.ToPayload());
		await session.SendAsync([ToyKeyExchange.CLIENT_MESSAGE, 0xff]);
		await session.ReadKexInitAsync();

		await session.RunMethodAsync(sutIsServer: true);
	}
}
