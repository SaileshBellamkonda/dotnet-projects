// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Text;

using GoldBull.Ssh.Extensions.Experimental.Doubles;
using GoldBull.Ssh.HostKeys.Rotation;
using GoldBull.Ssh.Protocol.Keys;
using GoldBull.Ssh.TestKit.InMemory;
using GoldBull.Ssh.TestKit.Peers;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Extensions.Experimental;

/// <summary>Server algorithm preference (draft-bider-ssh-server-algs-00), and what holds for the draft packages.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "The listener holds nothing; the server disposes it.")]
public sealed partial class ServerAlgorithmsTests : IDisposable
{
	private const string CLIENT_INDICATOR = "server-algs-c";
	private const string SERVER_INDICATOR = "server-algs-s";

	private readonly CancellationTokenSource _cts = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private readonly QueueListener _listener = new();
	private readonly SshEcdsaPrivateKey _hostKey = TestKeys.Ecdsa();

	public ServerAlgorithmsTests() => _cts.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _cts.Token;

	public void Dispose()
	{
		_hostKey.Dispose();
		_cts.Dispose();
	}

	[Theory]
	[InlineData(true, false)]
	[InlineData(false, true)]
	[Trait("Case", "TC-EXT-001")]
	public async Task SideWithoutThePackage_SendsNoIndicator_AndTheClientOrderDecides(bool client, bool server)
	{
		TappedCarrier? clientSide = null;
		TappedCarrier? serverSide = null;
		QueueConnector connector = new(_listener) { Wrap = carrier => clientSide = new TappedCarrier(carrier) };
		_listener.Wrap = carrier => serverSide = new TappedCarrier(carrier);
		await using LibraryServer host = await LibraryServer.StartAsync(
			_listener,
			[_hostKey],
			builder => Configure(builder, server, SshAlgorithmCategory.Cipher, "aes256-ctr", "aes128-ctr"),
			Token);
		await using LibraryClient consumer = new(connector, builder => Configure(builder, client, SshAlgorithmCategory.Cipher, "aes128-ctr", "aes256-ctr"));

		await using ISshConnection connection = await consumer.ConnectAsync(Token);

		SshKeyExchangeInit fromServer = Seen.Parse(clientSide!.CopySeen()).Offer;
		SshKeyExchangeInit fromClient = Seen.Parse(serverSide!.CopySeen()).Offer;
		Assert.Equal(client, fromClient.KeyExchangeAlgorithms.Contains(CLIENT_INDICATOR));
		Assert.Equal(server, fromServer.KeyExchangeAlgorithms.Contains(SERVER_INDICATOR));
		Assert.DoesNotContain(SERVER_INDICATOR, fromClient.KeyExchangeAlgorithms);
		Assert.DoesNotContain(CLIENT_INDICATOR, fromServer.KeyExchangeAlgorithms);
		Assert.Equal("aes128-ctr", connection.Algorithms.CipherClientToServer);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[Trait("Case", "TC-EXT-002")]
	public async Task BothIndicators_ApplyTheServerOrderToEveryList(bool preference)
	{
		using SshRsaPrivateKey second = TestKeys.Rsa();
		(SshAlgorithmCategory Category, string First, string Other)[] orders =
		[
			(SshAlgorithmCategory.KeyExchange, "ecdh-sha2-nistp256", "ecdh-sha2-nistp384"),
			(SshAlgorithmCategory.HostKey, "ecdsa-sha2-nistp256", "rsa-sha2-256"),
			(SshAlgorithmCategory.Cipher, "aes128-ctr", "aes256-ctr"),
			(SshAlgorithmCategory.Mac, "hmac-sha2-256", "hmac-sha2-512"),
			(SshAlgorithmCategory.Compression, "none", "zlib"),
		];
		await using LibraryServer server = await LibraryServer.StartAsync(_listener, [_hostKey, second], builder => Ordered(builder, preference, reversed: true), Token);
		await using LibraryClient client = new(new QueueConnector(_listener), builder => Ordered(builder, preference, reversed: false));

		await using ISshConnection connection = await client.ConnectAsync(Token);

		SshNegotiatedAlgorithms chosen = connection.Algorithms;
		string[] expected = [.. orders.Select(order => preference ? order.Other : order.First)];
		Assert.Equal(
			[expected[0], expected[1], expected[2], expected[2], expected[3], expected[3], expected[4], expected[4]],
			[
				chosen.KeyExchange,
				chosen.HostKey,
				chosen.CipherClientToServer,
				chosen.CipherServerToClient,
				chosen.MacClientToServer,
				chosen.MacServerToClient,
				chosen.CompressionClientToServer,
				chosen.CompressionServerToClient,
			]);

		void Ordered(ISshBuilder builder, bool indicate, bool reversed)
		{
			if (indicate)
			{
				builder.UseServerAlgorithmPreference(Ends.OWNER);
			}

			builder.ConfigureAlgorithms(algorithms =>
			{
				algorithms.AddCompression(Ends.OWNER, SshZlibCompression.Zlib);

				foreach ((SshAlgorithmCategory category, string first, string other) in orders)
				{
					algorithms.UpdateAlgorithmOrder(Ends.OWNER, category, _ => reversed ? [other, first] : [first, other]);
				}
			});
		}
	}

	[Theory]
	[InlineData(CLIENT_INDICATOR, true, RawClient.P384)]
	[InlineData(CLIENT_INDICATOR, false, RawClient.P384)]
	[InlineData(SERVER_INDICATOR, false, RawClient.P256)]
	[Trait("Case", "TC-EXT-003")]
	[Trait("Case", "TC-EXT-004")]
	[Trait("Case", "TC-EXT-008")]
	public async Task RawClient_GetsTheServerOrderOnlyForItsOwnIndicator(string indicator, bool guess, string chosen)
	{
		using ECDsa key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
		using SshEcdsaPrivateKey hostKey = TestKeys.CopyOf(key);
		await using LibraryServer server = await StartOrderedAsync(hostKey);
		await using RawClient client = new(_listener.Connect());
		await client.IdentifyAsync(null, Token);
		byte[] offer = RawClient.KexInit(guess ? [indicator, RawClient.P256, RawClient.P384] : [RawClient.P256, RawClient.P384, indicator], guess);
		byte[] theirOffer = await client.ReceiveAsync(Token);
		await client.SendAsync(offer, Token);

		if (guess)
		{
			(ECDiffieHellman wrong, _, byte[] message) = RawClient.Init(RawClient.P256);
			using ECDiffieHellman held = wrong;
			await client.SendAsync(message, Token);
		}

		await client.FinishExchangeAsync(chosen, offer, theirOffer, key, Token);

		Assert.Contains(SERVER_INDICATOR, SshKeyExchangeInit.Parse(theirOffer).KeyExchangeAlgorithms);
	}

	[Fact]
	[Trait("Case", "TC-EXT-005")]
	public async Task IndicatorOfOneRound_DoesNotCarryIntoTheNext()
	{
		using ECDsa key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
		using SshEcdsaPrivateKey hostKey = TestKeys.CopyOf(key);
		await using LibraryServer server = await StartOrderedAsync(hostKey);
		await using RawClient client = new(_listener.Connect());
		await client.IdentifyAsync(null, Token);
		byte[] offer = RawClient.KexInit([RawClient.P256, RawClient.P384, CLIENT_INDICATOR]);
		byte[] theirOffer = await client.ReceiveAsync(Token);
		await client.SendAsync(offer, Token);
		await client.FinishExchangeAsync(RawClient.P384, offer, theirOffer, key, Token);

		byte[] again = RawClient.KexInit([RawClient.P256, RawClient.P384]);
		await client.SendAsync(again, Token);
		byte[] theirNext = await client.ExpectAsync(SshMessageNumbers.KEXINIT, Token);

		await client.FinishExchangeAsync(RawClient.P256, again, theirNext, key, Token);
	}

	[Fact]
	[Trait("Case", "TC-EXT-006")]
	public async Task AeadCipher_NeedsNoOtherCommonMac()
	{
		await using LibraryServer server = await LibraryServer.StartAsync(_listener, [_hostKey], builder => Aead(builder, "hmac-sha2-512"), Token);
		await using LibraryClient client = new(new QueueConnector(_listener), builder => Aead(builder, "hmac-sha2-256"));

		await using ISshConnection connection = await client.ConnectAsync(Token);

		Assert.Equal("AEAD_AES_256_GCM", connection.Algorithms.CipherClientToServer);

		static void Aead(ISshBuilder builder, string mac)
		{
			builder.UseServerAlgorithmPreference(Ends.OWNER);
			builder.ConfigureAlgorithms(algorithms => algorithms
				.AddCipher(Ends.OWNER, SshAesGcmCipher.Aes256)
				.UpdateAlgorithmOrder(Ends.OWNER, SshAlgorithmCategory.Cipher, _ => ["AEAD_AES_256_GCM"])
				.UpdateAlgorithmOrder(Ends.OWNER, SshAlgorithmCategory.Mac, _ => ["AEAD_AES_256_GCM", mac]));
		}
	}

	[Fact]
	[Trait("Case", "TC-EXT-006")]
	public async Task NoCommonCipher_EndsTheExchange()
	{
		await using LibraryServer server = await LibraryServer.StartAsync(_listener, [_hostKey], builder => OnlyCipher(builder, "aes256-ctr"), Token);
		await using LibraryClient client = new(new QueueConnector(_listener), builder => OnlyCipher(builder, "aes128-ctr"));

		SshNegotiationException ended = await Assert.ThrowsAsync<SshNegotiationException>(() => client.ConnectAsync(Token));

		Assert.Equal((SshAlgorithmCategory.Cipher, SshDisconnectReason.KeyExchangeFailed), (ended.Category, ended.DisconnectReason));
	}

	[Theory]
	[InlineData(true, "second@example.com")]
	[InlineData(false, "first@example.com")]
	[Trait("Case", "TC-EXT-007")]
	public async Task DelayedCompression_FollowsTheServerOrder(bool preference, string expected)
	{
		ConcurrentQueue<string> created = new();
		await using LibraryServer server = await LibraryServer.StartAsync(
			_listener,
			[_hostKey],
			builder => Delayed(builder, ["second@example.com", "first@example.com"]),
			Token);
		await using LibraryClient client = new(new QueueConnector(_listener), builder => Delayed(builder, ["first@example.com", "second@example.com"]));

		await using ISshConnection connection = await client.ConnectAsync(Token);
		await connection.SendGlobalRequestAsync(new SshRequest("ping@example.com", default, WantReply: true), Token);

		Assert.Equal([expected], created.Distinct());

		void Delayed(ISshBuilder builder, string[] order)
		{
			if (preference)
			{
				builder.UseServerAlgorithmPreference(Ends.OWNER);
			}

			builder.ConfigureAlgorithms(algorithms => algorithms
				.AddCompression(Ends.OWNER, new NamedCompression("first@example.com", created))
				.AddCompression(Ends.OWNER, new NamedCompression("second@example.com", created))
				.UpdateAlgorithmOrder(Ends.OWNER, SshAlgorithmCategory.Compression, _ => ["none"]));
			builder.ConfigureTransport(transport => transport.AddExtension(Ends.OWNER, new SshDelayCompression(order, order)));
		}
	}

	[Fact]
	[Trait("Case", "TC-EXT-007")]
	public async Task SignatureAlgorithmList_IsNotReordered()
	{
		string with = await ServerSignatureListAsync(preference: true);
		string without = await ServerSignatureListAsync(preference: false);

		Assert.Contains("ecdsa-sha2-nistp256", with.Split(','));
		Assert.Equal(without, with);
	}

	[Fact]
	[Trait("Case", "TC-EXT-009")]
	public async Task ServerPreference_BringsInNothingTheClientDoesNotList()
	{
		await using LibraryServer server = await LibraryServer.StartAsync(
			_listener,
			[_hostKey],
			builder =>
			{
				builder.UseServerAlgorithmPreference(Ends.OWNER);
				builder.ConfigureAlgorithms(algorithms => algorithms
					.AddLegacyAlgorithms(Ends.OWNER)
					.UpdateAlgorithmOrder(Ends.OWNER, SshAlgorithmCategory.Cipher, _ => ["aes128-cbc", "aes256-ctr", "aes128-ctr"]));
			},
			Token);
		await using LibraryClient client = new(new QueueConnector(_listener), builder => Configure(builder, true, SshAlgorithmCategory.Cipher, "aes128-ctr", "aes256-ctr"));

		await using ISshConnection connection = await client.ConnectAsync(Token);

		Assert.Equal("aes256-ctr", connection.Algorithms.CipherClientToServer);
	}

	[Fact(Skip = "Waits for host key rotation, which advertises the keys and is not implemented yet.")]
	[Trait("Category", "Pending")]
	[Trait("Case", "TC-EXT-010")]
	public async Task HostKeyAdvertisement_HoldsKeysTheClientDidNotList()
	{
		using SshRsaPrivateKey second = TestKeys.Rsa();
		await using LibraryServer server = await LibraryServer.StartAsync(
			_listener,
			[_hostKey, second],
			builder =>
			{
				builder.UseServerAlgorithmPreference(Ends.OWNER);
				builder.AddHostKeyRotation(Ends.OWNER);
			},
			Token);
		await using LibraryClient client = new(new QueueConnector(_listener), builder =>
		{
			builder.UseServerAlgorithmPreference(Ends.OWNER);
			builder.AddHostKeyRotation(Ends.OWNER);
			builder.ConfigureAuthentication(authentication => authentication.UseKnownHostStore(Ends.OWNER, new OneHost(_hostKey.PublicKey)));
			builder.ConfigureAlgorithms(algorithms => algorithms.UpdateAlgorithmOrder(Ends.OWNER, SshAlgorithmCategory.HostKey, _ => ["ecdsa-sha2-nistp256"]));
		});
		await using ISshConnection connection = await client.ConnectAsync(Token, trust: null);
		await connection.SendGlobalRequestAsync(new SshRequest("ping@example.com", default, WantReply: true), Token);
		(SshRawSession raw, System.Threading.Channels.ChannelReader<SshRequest> advertised) = await SshRawSession.ConnectAsync(_listener, Token, builder =>
		{
			builder.UseServerAlgorithmPreference(Ends.OWNER);
			builder.ConfigureAlgorithms(algorithms => algorithms.UpdateAlgorithmOrder(Ends.OWNER, SshAlgorithmCategory.HostKey, _ => ["ecdsa-sha2-nistp256"]));
		});
		await using SshRawSession session = raw;

		SshRequest advertisement = await advertised.ReadAsync(Token);

		PeerDataReader blobs = new(advertisement.Data);
		List<string> listed = [];

		while (blobs.Remaining > 0)
		{
			listed.Add(Convert.ToHexString(blobs.ReadString().Span));
		}

		Assert.Equal(
			new[] { _hostKey.PublicKey.Blob, second.PublicKey.Blob }.Select(blob => Convert.ToHexString(blob.Span)).Order(),
			listed.Order());
		Assert.False(connection.Closed.IsCompleted);
	}

	[Fact]
	[Trait("Case", "TC-EXT-029")]
	public async Task StrictKeyExchange_HoldsWithPreferenceAndPreAuthentication()
	{
		byte[] secret = RandomNumberGenerator.GetBytes(32);
		await using LibraryServer server = await LibraryServer.StartAsync(
			_listener,
			[_hostKey],
			builder =>
			{
				builder.UseServerAlgorithmPreference(Ends.OWNER);
				builder.UsePreAuthentication(Ends.OWNER, options => options.Secret = secret);
			},
			Token);
		await using RawClient client = new(_listener.Connect());
		await client.IdentifyAsync(secret, Token);
		SshKeyExchangeInit theirs = SshKeyExchangeInit.Parse(await client.ReceiveAsync(Token));
		await client.SendAsync(RawClient.KexInit([RawClient.P256, "kex-strict-c", "kex-strict-c-v00@openssh.com", CLIENT_INDICATOR]), Token);

		await client.SendAsync([SshMessageNumbers.IGNORE, 0, 0, 0, 0], Token);

		Assert.Contains("kex-strict-s", theirs.KeyExchangeAlgorithms);
		PeerDataReader disconnect = new(await client.ExpectAsync(SshMessageNumbers.DISCONNECT, Token));
		disconnect.ReadByte();
		Assert.Equal((uint)SshDisconnectReason.ProtocolError, disconnect.ReadUInt32());
	}

	// Turns the preference on and leaves one cipher of the library.
	private static void OnlyCipher(ISshBuilder builder, string kept)
	{
		ServiceCollection services = new();
		services.AddSsh();
		using ServiceProvider provider = services.BuildServiceProvider();
		string[] others = [.. provider.GetRequiredService<ISshRegistry>().Ciphers.Names.Where(name => name != kept)];

		builder.UseServerAlgorithmPreference(Ends.OWNER);
		builder.ConfigureAlgorithms(algorithms =>
		{
			foreach (string name in others)
			{
				algorithms.RemoveCipher(Ends.OWNER, name);
			}
		});
	}

	private static void Configure(ISshBuilder builder, bool preference, SshAlgorithmCategory category, params string[] order)
	{
		if (preference)
		{
			builder.UseServerAlgorithmPreference(Ends.OWNER);
		}

		builder.ConfigureAlgorithms(algorithms => algorithms.UpdateAlgorithmOrder(Ends.OWNER, category, _ => order));
	}

	private Task<LibraryServer> StartOrderedAsync(SshEcdsaPrivateKey hostKey) => LibraryServer.StartAsync(
		_listener,
		[hostKey],
		builder => Configure(builder, true, SshAlgorithmCategory.KeyExchange, RawClient.P384, RawClient.P256),
		Token);

	private async Task<string> ServerSignatureListAsync(bool preference)
	{
		await using QueueListener listener = new();
		using ECDsa key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
		using SshEcdsaPrivateKey hostKey = TestKeys.CopyOf(key);
		await using LibraryServer server = await LibraryServer.StartAsync(
			listener,
			[hostKey],
			builder => Configure(builder, preference, SshAlgorithmCategory.KeyExchange, RawClient.P256),
			Token);
		await using RawClient client = new(listener.Connect());
		await client.IdentifyAsync(null, Token);
		byte[] offer = RawClient.KexInit([RawClient.P256, "ext-info-c", CLIENT_INDICATOR]);
		byte[] theirOffer = await client.ReceiveAsync(Token);
		await client.SendAsync(offer, Token);
		await client.FinishExchangeAsync(RawClient.P256, offer, theirOffer, key, Token);
		PeerDataReader info = new(await client.ExpectAsync(SshMessageNumbers.EXT_INFO, Token));
		info.ReadByte();

		for (uint left = info.ReadUInt32(); left > 0; left--)
		{
			string name = info.ReadText();
			ReadOnlyMemory<byte> value = info.ReadString();

			if (name == "server-sig-algs")
			{
				return Encoding.ASCII.GetString(value.Span);
			}
		}

		return string.Empty;
	}
}
