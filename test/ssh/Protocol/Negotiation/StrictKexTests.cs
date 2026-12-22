// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBSSH002 // Strict key exchange is experimental.

using System.Diagnostics.CodeAnalysis;
using System.IO.Pipelines;

using GoldBull.Ssh.Protocol.Doubles;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Protocol.Negotiation;

/// <summary>Strict key exchange of draft-ietf-sshm-strict-kex-03 section 3.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class StrictKexTests
{
	private const string CLIENT = "kex-strict-c";
	private const string SERVER = "kex-strict-s";
	private const string EARLY_CLIENT = "kex-strict-c-v00@openssh.com";
	private const string EARLY_SERVER = "kex-strict-s-v00@openssh.com";
	private const string TWO_ROUNDS = "two-round-kex@goldbull.test";

	[Theory]
	[InlineData(true, SERVER)]
	[InlineData(false, CLIENT)]
	[Trait("Case", "TC-STRICTKEX-001")]
	public async Task Marker_IsOfferedByDefault(bool sutIsServer, string marker) =>
		Assert.Contains(marker, await FirstMethodsAsync(sutIsServer));

	[Theory]
	[InlineData(true, EARLY_SERVER)]
	[InlineData(false, EARLY_CLIENT)]
	[Trait("Case", "TC-STRICTKEX-002")]
	public async Task EarlierMarker_IsOfferedToo(bool sutIsServer, string marker) =>
		Assert.Contains(marker, await FirstMethodsAsync(sutIsServer));

	[Theory]
	[InlineData(true, CLIENT)]
	[InlineData(false, SERVER)]
	[Trait("Case", "TC-STRICTKEX-003")]
	public Task StandardPair_EnablesStrictMode(bool sutIsServer, string peerMarker) => AssertStrictAsync(sutIsServer, peerMarker, strict: true);

	[Theory]
	[InlineData(true, EARLY_CLIENT)]
	[InlineData(false, EARLY_SERVER)]
	[Trait("Case", "TC-STRICTKEX-004")]
	public Task EarlierPair_EnablesStrictMode(bool sutIsServer, string peerMarker) => AssertStrictAsync(sutIsServer, peerMarker, strict: true);

	[Theory]
	[InlineData(CLIENT, EARLY_SERVER)]
	[InlineData(EARLY_CLIENT, SERVER)]
	[Trait("Case", "TC-STRICTKEX-005")]
	public void MixedPair_StaysOff(string client, string server) =>
		Assert.False(SshStrictKeyExchange.IsAgreed(Init(client), Init(server)));

	[Fact]
	[Trait("Case", "TC-STRICTKEX-006")]
	public Task MarkerOfTheWrongRole_StaysOff() => AssertStrictAsync(sutIsServer: false, CLIENT, strict: false);

	[Fact]
	[Trait("Case", "TC-STRICTKEX-007")]
	public async Task Markers_AreNeverAMethod()
	{
		await using PeerSession session = new();
		_ = session.StartServer();
		await session.ExchangeIdentificationAsync();
		await session.ExchangeKexInitAsync(new PeerKexInit { KeyExchange = [SERVER] });

		await session.ExpectDisconnectAsync(SshDisconnectReason.KeyExchangeFailed);
	}

	[Fact]
	[Trait("Case", "TC-STRICTKEX-008")]
	public async Task StrictMode_HoldsForTheConnection()
	{
		await using PeerSession session = new() { Strict = true };
		await using SshTransport transport = await session.ConnectServerAsync(init: PeerKexInit.With(CLIENT));
		await session.RekeyAsync(sutIsServer: true);
		await session.SendAsync([9]);

		Assert.Equal(0u, await session.ExpectUnimplementedAsync());
		Assert.True(transport.IsStrictKeyExchange);
	}

	[Fact]
	[Trait("Case", "TC-STRICTKEX-009")]
	public async Task LateMarker_IsIgnored()
	{
		await using PeerSession session = new();
		await using SshTransport transport = await session.ConnectServerAsync();
		await session.RekeyAsync(sutIsServer: true, PeerKexInit.With(CLIENT));
		await session.SendAsync([9]);

		Assert.Equal(6u, await session.ExpectUnimplementedAsync());
		Assert.False(transport.IsStrictKeyExchange);
	}

	[Fact]
	[Trait("Case", "TC-STRICTKEX-010")]
	[Trait("Case", "TC-STRICTKEX-020")]
	public Task Ignore_InTheFirstExchange_EndsTheConnection() => AssertInFirstExchangeAsync([SshMessageNumbers.IGNORE, 0, 0, 0, 0]);

	[Theory]
	[InlineData(SshMessageNumbers.DEBUG)]
	[InlineData(SshMessageNumbers.UNIMPLEMENTED)]
	[Trait("Case", "TC-STRICTKEX-011")]
	[Trait("Case", "TC-STRICTKEX-020")]
	public Task DebugOrUnimplemented_InTheFirstExchange_EndsTheConnection(byte message) =>
		AssertInFirstExchangeAsync(message == SshMessageNumbers.DEBUG
			? [message, 1, 0, 0, 0, 0, 0, 0, 0, 0]
			: [message, 0, 0, 0, 0]);

	[Theory]
	[InlineData(SshMessageNumbers.SERVICE_REQUEST)]
	[InlineData(SshMessageNumbers.EXT_INFO)]
	[InlineData((byte)192)]
	[InlineData(SshMessageNumbers.CHANNEL_DATA)]
	[Trait("Case", "TC-STRICTKEX-012")]
	[Trait("Case", "TC-STRICTKEX-020")]
	public Task OtherMessage_InTheFirstExchange_EndsTheConnection(byte message) => AssertInFirstExchangeAsync([message, 0, 0, 0, 0]);

	[Fact]
	[Trait("Case", "TC-STRICTKEX-013")]
	public async Task Disconnect_InTheFirstExchange_IsHonoured()
	{
		await using PeerSession session = new() { Strict = true };
		Task<SshTransport> transport = session.StartServer();
		await session.ExchangeIdentificationAsync();
		await session.ExchangeKexInitAsync(PeerKexInit.With(CLIENT));
		await session.SendAsync(new PeerDataWriter().WriteByte(SshMessageNumbers.DISCONNECT).WriteUInt32(11).WriteString("bye").WriteString("").ToArray());

		SshDisconnectedException exception = await Assert.ThrowsAsync<SshDisconnectedException>(() => transport);

		Assert.Equal("bye", exception.Disconnect?.Description);
	}

	[Theory]
	[InlineData(SshMessageNumbers.IGNORE)]
	[InlineData(SshMessageNumbers.DEBUG)]
	[Trait("Case", "TC-STRICTKEX-014")]
	[Trait("Case", "TC-STRICTKEX-020")]
	public async Task MessageBeforeKexInit_EndsTheConnection(byte message)
	{
		await using PeerSession session = new() { Strict = true };
		_ = session.StartServer();
		await session.ExchangeIdentificationAsync();
		await session.SendAsync(message == SshMessageNumbers.DEBUG ? [message, 1, 0, 0, 0, 0, 0, 0, 0, 0] : [message, 0, 0, 0, 0]);
		await session.ExchangeKexInitAsync(PeerKexInit.With(CLIENT));

		await session.ExpectDisconnectAsync(SshDisconnectReason.ProtocolError);
	}

	[Fact]
	[Trait("Case", "TC-STRICTKEX-015")]
	public async Task KexInitFirst_Proceeds()
	{
		await using PeerSession session = new() { Strict = true };

		await using SshTransport transport = await session.ConnectServerAsync(init: PeerKexInit.With(CLIENT));

		Assert.True(transport.IsStrictKeyExchange);
	}

	[Fact]
	[Trait("Case", "TC-STRICTKEX-016")]
	[Trait("Case", "TC-STRICTKEX-020")]
	public async Task SequenceNumber_DoesNotWrapInTheFirstExchange()
	{
		Pipe pipe = new();
		SshPacketWriter writer = new(pipe.Writer, firstSequenceNumber: uint.MaxValue) { RefuseSequenceWrap = true };

		SshException sent = await Assert.ThrowsAsync<SshException>(async () => await writer.WriteAsync(new byte[] { 30 }, TestContext.Current.CancellationToken));

		Assert.Equal(SshDisconnectReason.ProtocolError, sent.DisconnectReason);

		await pipe.Writer.WriteAsync(new PeerPacketFrame { Payload = new byte[] { 30 } }.ToArray(), TestContext.Current.CancellationToken);
		SshPacketReader reader = new(pipe.Reader, new SshLimits(), uint.MaxValue) { RefuseSequenceWrap = true };

		SshException received = await Assert.ThrowsAsync<SshException>(async () => await reader.ReadAsync(TestContext.Current.CancellationToken));

		Assert.Equal(SshDisconnectReason.ProtocolError, received.DisconnectReason);
	}

	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	[InlineData(2)]
	[InlineData(3)]
	[Trait("Case", "TC-STRICTKEX-017")]
	[Trait("Case", "TC-STRICTKEX-020")]
	public async Task RepeatedExchangeMessage_EndsTheConnection(int repeated)
	{
		bool sutIsServer = repeated != 1;
		string marker = sutIsServer ? CLIENT : SERVER;
		await using PeerSession session = new() { Strict = true };
		_ = sutIsServer ? session.StartServer() : session.StartClient();
		await session.ExchangeIdentificationAsync();
		await session.ExchangeKexInitAsync(PeerKexInit.With(marker));

		switch (repeated)
		{
			case 0:
				await session.SendAsync(PeerSession.ClientMessage());
				await session.SendAsync(PeerSession.ClientMessage());
				break;
			case 1:
				await session.ExpectAsync(ToyKeyExchange.CLIENT_MESSAGE);
				await session.SendAsync(PeerSession.ServerMessage());
				await session.SendAsync(PeerSession.ServerMessage());
				break;
			case 2:
				await session.SendAsync(PeerKexInit.With(marker).ToPayload());
				break;
			default:
				await session.SendAsync(PeerSession.ClientMessage());
				await session.ExpectAsync(ToyKeyExchange.SERVER_MESSAGE);
				await session.Peer.SendPacketAsync(new byte[] { SshMessageNumbers.NEWKEYS }, session.Token);
				await session.Peer.SendPacketAsync(new byte[] { SshMessageNumbers.NEWKEYS }, session.Token);
				break;
		}

		await session.ExpectDisconnectAsync(SshDisconnectReason.ProtocolError);
	}

	[Theory]
	[InlineData(false, SshMessageNumbers.NEWKEYS)]
	[InlineData(true, ToyKeyExchange.SERVER_MESSAGE)]
	[InlineData(false, ToyKeyExchange.CLIENT_MESSAGE)]
	[Trait("Case", "TC-STRICTKEX-018")]
	[Trait("Case", "TC-STRICTKEX-020")]
	public async Task ReorderedMessage_EndsTheConnection(bool sutIsServer, byte message)
	{
		await using PeerSession session = new() { Strict = true };
		_ = sutIsServer ? session.StartServer() : session.StartClient();
		await session.ExchangeIdentificationAsync();
		await session.ExchangeKexInitAsync(PeerKexInit.With(sutIsServer ? CLIENT : SERVER));

		if (!sutIsServer)
		{
			await session.ExpectAsync(ToyKeyExchange.CLIENT_MESSAGE);
		}

		await session.SendAsync([message, 0, 0, 0, 0]);

		await session.ExpectDisconnectAsync(SshDisconnectReason.ProtocolError);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-STRICTKEX-019")]
	[Trait("Case", "TC-STRICTKEX-020")]
	public async Task DiscardedGuess_IsNotCounted(bool oneCopyTooMany)
	{
		await using PeerSession session = new() { Strict = true };
		_ = session.StartServer();
		await session.ExchangeIdentificationAsync();
		PeerKexInit init = new() { KeyExchange = ["other@goldbull.test", TestRegistry.KEY_EXCHANGE, CLIENT], FirstKexPacketFollows = true };
		await session.SendAsync(init.ToPayload());
		await session.SendAsync(PeerSession.ClientMessage());
		await session.ReadKexInitAsync();
		await session.SendAsync(PeerSession.ClientMessage());
		await session.ExpectAsync(ToyKeyExchange.SERVER_MESSAGE);

		if (oneCopyTooMany)
		{
			await session.SendAsync(PeerSession.ClientMessage());
			await session.ExpectDisconnectAsync(SshDisconnectReason.ProtocolError);
		}
		else
		{
			await session.SendAsync([SshMessageNumbers.NEWKEYS]);
			await session.ExpectAsync(SshMessageNumbers.NEWKEYS);
		}
	}

	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	[InlineData(2)]
	[Trait("Case", "TC-STRICTKEX-020")]
	[Trait("Case", "TC-STRICTKEX-021")]
	public async Task PluggedInMethod_IsHeldToItsDeclaration(int run)
	{
		await using PeerSession session = new() { Strict = true };
		TestRegistry registry = TestRegistry.Default();
		registry.KeyExchanges.Insert(0, new ToyKeyExchange(TWO_ROUNDS, rounds: 2));
		_ = session.StartServer(PeerSession.ServerOptions(registry));
		await session.ExchangeIdentificationAsync();
		await session.ExchangeKexInitAsync(new PeerKexInit { KeyExchange = [TWO_ROUNDS, CLIENT] });
		await session.SendAsync(PeerSession.ClientMessage());
		await session.ExpectAsync(ToyKeyExchange.SERVER_MESSAGE);

		if (run > 0)
		{
			await session.SendAsync(run == 1 ? [40] : PeerSession.ClientMessage());
			await session.ExpectDisconnectAsync(SshDisconnectReason.ProtocolError);
			return;
		}

		await session.SendAsync([32]);
		await session.ExpectAsync(33);
		await session.SendAsync([SshMessageNumbers.NEWKEYS]);
		await session.ExpectAsync(SshMessageNumbers.NEWKEYS);
	}

	[Fact]
	[Trait("Case", "TC-STRICTKEX-022")]
	[Trait("Category", "Pending")]
	public void MethodWithoutADeclaration_StopsTheHost()
	{
		ServiceCollection services = new();
		services.AddSsh().ConfigureAlgorithms(static scope => scope.AddKeyExchange(TestHost.OWNER, new ToyKeyExchange(TWO_ROUNDS) { Messages = [] }));
		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Throws<OptionsValidationException>(() => TestHost.Start(provider));
	}

	[Theory]
	[InlineData(SshCipherMacMode.Separate)]
	[InlineData(SshCipherMacMode.Integrated)]
	[Trait("Case", "TC-STRICTKEX-023")]
	public async Task SendSequenceNumber_RestartsAtEveryNewKeys(SshCipherMacMode mode)
	{
		CryptoLog log = new();
		await using PeerSession session = new() { Strict = true, UsesMac = mode == SshCipherMacMode.Separate };
		await using SshTransport transport = await session.ConnectServerAsync(PeerSession.ServerOptions(Recording(log, mode)), PeerKexInit.With(CLIENT));

		for (int exchange = 0; exchange < 2; exchange++)
		{
			await transport.SendAsync(new SshMessage(SshMessageNumbers.GLOBAL_REQUEST, default), session.Token);
			await session.ExpectAsync(SshMessageNumbers.GLOBAL_REQUEST);
			await session.RekeyAsync(sutIsServer: true);
		}

		var sent = log.Packets.Where(static packet => packet.Outbound && packet.Message == SshMessageNumbers.GLOBAL_REQUEST).ToList();
		Assert.NotEmpty(sent);
		Assert.All(sent, static packet => Assert.Equal(0u, packet.SequenceNumber));
	}

	[Fact]
	[Trait("Case", "TC-STRICTKEX-024")]
	public async Task ReceiveSequenceNumber_RestartsAtEveryNewKeys()
	{
		CryptoLog log = new();
		await using PeerSession session = new() { Strict = true, UsesMac = true };
		await using SshTransport transport = await session.ConnectServerAsync(PeerSession.ServerOptions(Recording(log, SshCipherMacMode.Separate)), PeerKexInit.With(CLIENT));
		await session.SendAsync([SshMessageNumbers.GLOBAL_REQUEST]);
		await transport.ReceiveAsync(session.Token);

		Assert.All(
			log.Packets.Where(static packet => !packet.Outbound && packet.Message == SshMessageNumbers.GLOBAL_REQUEST),
			static packet => Assert.Equal(0u, packet.SequenceNumber));

		// Numbered as if the counter had not restarted after the three packets of the exchange.
		byte[] stale = new PeerPacketFrame { Payload = new byte[] { SshMessageNumbers.GLOBAL_REQUEST } }.ToArray();
		await session.Peer.SendBytesAsync((byte[])[.. stale, .. SequenceMac.Tag(4, stale)], session.Token);

		await session.ExpectDisconnectAsync(SshDisconnectReason.MacError);
	}

	[Fact]
	[Trait("Case", "TC-STRICTKEX-025")]
	public async Task Unimplemented_UsesTheRestartedNumbers()
	{
		await using PeerSession session = new() { Strict = true };
		await using SshTransport transport = await session.ConnectServerAsync(init: PeerKexInit.With(CLIENT));
		await session.RekeyAsync(sutIsServer: true);
		await session.SendAsync([9]);
		await session.SendAsync([SshMessageNumbers.IGNORE, 0, 0, 0, 0]);
		await session.SendAsync([9]);

		Assert.Equal(0u, await session.ExpectUnimplementedAsync());
		Assert.Equal(2u, await session.ExpectUnimplementedAsync());
	}

	[Fact]
	[Trait("Case", "TC-STRICTKEX-026")]
	public async Task IgnoreAndDebug_AreAcceptedInALaterExchange()
	{
		await using PeerSession session = new() { Strict = true };
		await using SshTransport transport = await session.ConnectServerAsync(init: PeerKexInit.With(CLIENT));
		await session.ExchangeKexInitAsync();
		await session.SendAsync([SshMessageNumbers.IGNORE, 0, 0, 0, 0]);
		await session.SendAsync([SshMessageNumbers.DEBUG, 1, 0, 0, 0, 0, 0, 0, 0, 0]);
		await session.RunMethodAsync(sutIsServer: true);
		await session.SendAsync([SshMessageNumbers.GLOBAL_REQUEST]);

		Assert.Equal(SshMessageNumbers.GLOBAL_REQUEST, (await transport.ReceiveAsync(session.Token)).Number);
	}

	private static TestRegistry Recording(CryptoLog log, SshCipherMacMode mode)
	{
		TestRegistry registry = TestRegistry.Default(log);
		registry.Ciphers.Replace(new PlainCipher(TestRegistry.CIPHER) { Log = log, MacMode = mode });

		return registry;
	}

	private static SshKeyExchangeInit Init(string marker) =>
		SshKeyExchangeInit.Parse(PeerKexInit.With(marker).ToPayload());

	private static async Task<IReadOnlyList<string>> FirstMethodsAsync(bool sutIsServer)
	{
		await using PeerSession session = new();
		_ = sutIsServer ? session.StartServer() : session.StartClient();
		await session.ExchangeIdentificationAsync();

		return SshKeyExchangeInit.Parse(await session.ReadKexInitAsync()).KeyExchangeAlgorithms;
	}

	private static async Task AssertStrictAsync(bool sutIsServer, string peerMarker, bool strict)
	{
		await using PeerSession session = new() { Strict = strict };
		PeerKexInit init = PeerKexInit.With(peerMarker);

		await using SshTransport transport = sutIsServer
			? await session.ConnectServerAsync(init: init)
			: await session.ConnectClientAsync(init: init);

		Assert.Equal(strict, transport.IsStrictKeyExchange);
	}

	private static async Task AssertInFirstExchangeAsync(byte[] payload)
	{
		await using PeerSession session = new() { Strict = true };
		_ = session.StartServer();
		await session.ExchangeIdentificationAsync();
		await session.ExchangeKexInitAsync(PeerKexInit.With(CLIENT));
		await session.SendAsync(payload);

		await session.ExpectDisconnectAsync(SshDisconnectReason.ProtocolError);
	}
}
