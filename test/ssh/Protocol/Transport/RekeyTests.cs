// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Protocol.Doubles;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Protocol.Transport;

/// <summary>Re-exchanging keys (RFC 4253 section 9, RFC 4344 section 3).</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class RekeyTests
{
	private const string OTHER = "other@goldbull.test";
	private const string COPY = "copy@goldbull.test";
	private const long GIB = 1L << 30;

	[Fact]
	[Trait("Case", "TC-REKEY-001")]
	public async Task KexInitFromThePeer_IsAnswered()
	{
		await using PeerSession session = new();
		await using SshTransport transport = await session.ConnectServerAsync();

		await session.RekeyAsync(sutIsServer: true);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-REKEY-002")]
	public async Task EitherSide_Starts_AndTheRolesStay(bool sutIsServer)
	{
		await using PeerSession session = new();
		await using SshTransport transport = sutIsServer ? await session.ConnectServerAsync() : await session.ConnectClientAsync();
		ValueTask exchange = transport.RequestKeyExchangeAsync(session.Token);
		await CompleteAsync(session, sutIsServer);

		await exchange;
		Assert.Equal(sutIsServer, transport.IsServer);
	}

	[Fact]
	[Trait("Case", "TC-REKEY-003")]
	public async Task OldAlgorithms_HoldUntilNewKeys()
	{
		await using PeerSession session = new();
		CryptoLog log = new();
		TestRegistry registry = TestRegistry.Default(log);
		registry.Ciphers.Add(new PlainCipher(OTHER) { Log = log });
		registry.Macs.Add(new SequenceMac(OTHER) { Log = log });
		await using SshTransport transport = await session.ConnectServerAsync(PeerSession.ServerOptions(registry));
		await SendBothWaysAsync(session, transport);
		PeerKexInit init = new() { CipherClientToServer = [OTHER], CipherServerToClient = [OTHER], MacClientToServer = [OTHER], MacServerToClient = [OTHER] };
		await session.RekeyAsync(sutIsServer: true, init);
		await SendBothWaysAsync(session, transport);

		foreach (bool outbound in (bool[])[true, false])
		{
			var packets = log.Packets.Where(packet => packet.Outbound == outbound).ToList();
			Assert.Equal(TestRegistry.CIPHER, packets.Last(static packet => packet.Message == SshMessageNumbers.NEWKEYS).Algorithm);
			Assert.Equal(OTHER, packets.Last().Algorithm);
		}
	}

	[Fact]
	[Trait("Case", "TC-REKEY-004")]
	public async Task Rekey_MakesNewKeysAndContexts()
	{
		await using PeerSession session = new();
		CryptoLog log = new();
		TestRegistry registry = TestRegistry.Default(log);
		registry.Compressions.Insert(0, new CopyCompression(COPY) { Log = log });
		PeerKexInit init = new() { CompressionClientToServer = [COPY], CompressionServerToClient = [COPY] };
		await using SshTransport transport = await session.ConnectServerAsync(PeerSession.ServerOptions(registry), init);
		await SendBothWaysAsync(session, transport);
		await session.RekeyAsync(sutIsServer: true, init);
		await SendBothWaysAsync(session, transport);

		foreach (bool outbound in (bool[])[true, false])
		{
			Assert.Equal(2, log.Keys.Where(key => key.Outbound == outbound).Select(static key => key.KeyAndIv).Distinct(StringComparer.Ordinal).Count());
			Assert.Equal(2, log.Compressions.Count(context => context.Outbound == outbound));
		}
	}

	[Fact]
	[Trait("Case", "TC-REKEY-005")]
	public async Task Rekey_CanChangeAlgorithms_ButNotTheSessionIdentifier()
	{
		await using PeerSession session = new();
		TestRegistry registry = TestRegistry.Default();
		registry.KeyExchanges.Add(new ToyKeyExchange(OTHER) { Hash = ToyHash.Sha384 });
		registry.PublicKeyAlgorithms.Add(new ToyPublicKeyAlgorithm(OTHER));
		await using SshTransport transport = await session.ConnectClientAsync(PeerSession.ClientOptions(registry));
		byte[] identifier = transport.SessionId.ToArray();
		await session.ExchangeKexInitAsync(new PeerKexInit { KeyExchange = [OTHER], HostKey = [OTHER] });
		await session.ExpectAsync(ToyKeyExchange.CLIENT_MESSAGE);
		await session.SendAsync(new PeerDataWriter()
			.WriteByte(ToyKeyExchange.SERVER_MESSAGE)
			.WriteString(ToySigner.Blob(OTHER, "first"))
			.WriteString(ToyKeyExchange.ServerValue.Span)
			.WriteString(new PeerDataWriter().WriteString(OTHER).WriteString("signature").ToArray())
			.ToArray());
		await session.SendAsync([SshMessageNumbers.NEWKEYS]);
		await session.ExpectAsync(SshMessageNumbers.NEWKEYS);
		await SendBothWaysAsync(session, transport);

		Assert.Equal(OTHER, transport.Algorithms?.KeyExchange);
		Assert.Equal(OTHER, transport.Algorithms?.HostKey);
		Assert.Equal(identifier, transport.SessionId.ToArray());
		Assert.Equal(32, identifier.Length);
	}

	[Fact]
	[Trait("Case", "TC-REKEY-006")]
	public async Task OtherHostKeyOnRekey_IsRefused()
	{
		await using PeerSession session = new();
		RecordingVerifier verifier = new(ToySigner.Blob(TestRegistry.HOST_KEY, "first"));
		SshClientTransportOptions options = PeerSession.ClientOptions();
		options.HostKeyVerifier = verifier;
		await using SshTransport transport = await session.ConnectClientAsync(options);
		await session.ExchangeKexInitAsync();
		await session.ExpectAsync(ToyKeyExchange.CLIENT_MESSAGE);
		await session.SendAsync(PeerSession.ServerMessage("second"));

		await session.ExpectDisconnectAsync(SshDisconnectReason.HostKeyNotVerifiable);
		await transport.Closed.WaitAsync(session.Token);
		Assert.Equal(2, verifier.Asked.Count);
		Assert.True(verifier.Asked.Last().IsReExchange);
	}

	[Fact]
	[Trait("Case", "TC-REKEY-007")]
	public void DataLimit_IsDueAtOneGibibyte_AndStartsAgain()
	{
		SshKeyUsage usage = new(new SshLimits(), blockSize: 16);
		usage.Add(1, GIB - 1);
		Assert.False(usage.IsRekeyDue);

		usage.Add(1, 1);
		Assert.True(usage.IsRekeyDue);

		usage.Reset();
		Assert.False(usage.IsRekeyDue);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-REKEY-008")]
	public async Task EitherDirection_StartsARekey(bool outbound)
	{
		await using PeerSession session = new();
		await using SshTransport transport = await session.ConnectServerAsync(Limited(static limits => limits.ReExchangeDataLimit = 1024 * 1024));

		if (outbound)
		{
			await SendUntilKexInitAsync(session, transport);
			return;
		}

		byte[] data = Data(32 * 1024);

		for (int packet = 0; packet < 32; packet++)
		{
			await session.SendAsync(data);
			await transport.ReceiveAsync(session.Token);
		}

		await session.ReadKexInitAsync();
	}

	[Fact]
	[Trait("Case", "TC-REKEY-009")]
	public async Task TimeLimit_StartsARekeyEveryHour()
	{
		await using PeerSession session = new();
		ManualTimeProvider clock = new();
		SshServerTransportOptions options = PeerSession.ServerOptions();
		options.TimeProvider = clock;
		await using SshTransport transport = await session.ConnectServerAsync(options);

		for (int hour = 0; hour < 2; hour++)
		{
			Task<byte[]> next = session.ReadKexInitAsync();
			clock.Advance(TimeSpan.FromHours(1) - TimeSpan.FromSeconds(1));
			await Task.Delay(100, session.Token);
			Assert.False(next.IsCompleted);

			clock.Advance(TimeSpan.FromSeconds(1));
			await next;
			await session.SendAsync(new PeerKexInit().ToPayload());
			await session.RunMethodAsync(sutIsServer: true);
			await SendBothWaysAsync(session, transport);
		}
	}

	[Fact]
	[Trait("Case", "TC-REKEY-010")]
	public void OutboundPackets_AreDueAt2To31() => AssertPacketLimit();

	[Fact]
	[Trait("Case", "TC-REKEY-011")]
	public void InboundPackets_AreDueAt2To31() => AssertPacketLimit();

	[Fact]
	[Trait("Case", "TC-REKEY-012")]
	public void OneKey_NeverCovers2To32Packets()
	{
		SshKeyUsage usage = new(new SshLimits(), blockSize: 16);
		usage.Add((1L << 32) - 1, 1);
		Assert.True(usage.IsRekeyDue);

		SshException exception = Assert.Throws<SshException>(() => usage.Add(1, 16));

		Assert.Equal(SshDisconnectReason.KeyExchangeFailed, exception.DisconnectReason);
	}

	[Fact]
	[Trait("Case", "TC-REKEY-013")]
	public void LargeBlockCipher_IsDueAt2To32Blocks() => AssertByteLimit(new SshLimits { ReExchangeDataLimit = long.MaxValue }, blockSize: 16, (1L << 32) * 16);

	[Fact]
	[Trait("Case", "TC-REKEY-014")]
	public void SmallBlockCipher_IsDueAtOneGibibyte() => AssertByteLimit(new SshLimits { ReExchangeDataLimit = long.MaxValue }, blockSize: 8, GIB);

	[Fact]
	[Trait("Case", "TC-REKEY-015")]
	public void CipherWithoutABlockSize_StopsTheHost()
	{
		ServiceCollection services = new();
		services.AddSsh().ConfigureAlgorithms(static scope => scope.AddCipher(TestHost.OWNER, new PlainCipher(OTHER) { BlockSize = 0 }));
		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Throws<OptionsValidationException>(() => TestHost.Start(provider));
	}

	[Fact]
	[Trait("Case", "TC-REKEY-016")]
	public void SmallPackets_HaveNoLimitAt2To28()
	{
		SshKeyUsage usage = new(new SshLimits(), blockSize: 16);
		usage.Add((1L << 26) - 1, ((1L << 26) - 1) * 16);
		Assert.False(usage.IsRekeyDue);

		usage.Add(1, 16);
		Assert.True(usage.IsRekeyDue);

		SshKeyUsage raised = new(new SshLimits { ReExchangeDataLimit = long.MaxValue }, blockSize: 16);
		raised.Add(1L << 28, (1L << 28) * 16);
		Assert.False(raised.IsRekeyDue);
	}

	[Fact]
	[Trait("Case", "TC-REKEY-017")]
	public async Task UpperMessages_WaitForOurNewKeys()
	{
		await using PeerSession session = new();
		await using SshTransport transport = await session.ConnectServerAsync();
		ValueTask exchange = transport.RequestKeyExchangeAsync(session.Token);
		await session.ReadKexInitAsync();
		byte[] queued = [SshMessageNumbers.CHANNEL_DATA, SshMessageNumbers.CHANNEL_WINDOW_ADJUST, SshMessageNumbers.GLOBAL_REQUEST];
		Task[] sends = [.. queued.Select(number => transport.SendAsync(new SshMessage(number, default), session.Token).AsTask())];
		await session.SendAsync(new PeerKexInit().ToPayload());
		await session.RunMethodAsync(sutIsServer: true);

		foreach (byte number in queued)
		{
			await session.ExpectAsync(number);
		}

		await Task.WhenAll(sends);
		await exchange;
	}

	[Fact]
	[Trait("Case", "TC-REKEY-018")]
	public async Task ServiceRequestAndSecondRekey_WaitAndJoin()
	{
		await using PeerSession session = new();
		await using SshTransport transport = await session.ConnectClientAsync();
		ValueTask first = transport.RequestKeyExchangeAsync(session.Token);
		await session.ReadKexInitAsync();
		Task service = transport.RequestServiceAsync("ssh-userauth", session.Token).AsTask();
		ValueTask second = transport.RequestKeyExchangeAsync(session.Token);
		await session.SendAsync(new PeerKexInit().ToPayload());
		await session.RunMethodAsync(sutIsServer: false);

		await session.ExpectAsync(SshMessageNumbers.SERVICE_REQUEST);
		await session.SendAsync(new PeerDataWriter().WriteByte(SshMessageNumbers.SERVICE_ACCEPT).WriteString("ssh-userauth").ToArray());
		await first;
		await second;
		await service;
	}

	[Fact]
	[Trait("Case", "TC-REKEY-019")]
	public async Task DataAfterThePeersKexInit_IsAProtocolError()
	{
		await using PeerSession session = new();
		await using SshTransport transport = await session.ConnectServerAsync();
		await session.ExchangeKexInitAsync();
		await session.SendAsync([SshMessageNumbers.CHANNEL_DATA, 0, 0, 0, 0]);

		await session.ExpectDisconnectAsync(SshDisconnectReason.ProtocolError);
	}

	[Fact]
	[Trait("Case", "TC-REKEY-020")]
	public async Task MessagesInFlight_AreProcessedBeforeThePeersKexInit()
	{
		await using PeerSession session = new();
		await using SshTransport transport = await session.ConnectServerAsync();
		ValueTask exchange = transport.RequestKeyExchangeAsync(session.Token);
		await session.ReadKexInitAsync();
		await session.SendAsync([SshMessageNumbers.CHANNEL_DATA]);
		await session.SendAsync([SshMessageNumbers.GLOBAL_REQUEST]);
		await session.SendAsync(new PeerKexInit().ToPayload());
		await session.RunMethodAsync(sutIsServer: true);

		Assert.Equal(SshMessageNumbers.CHANNEL_DATA, (await transport.ReceiveAsync(session.Token)).Number);
		Assert.Equal(SshMessageNumbers.GLOBAL_REQUEST, (await transport.ReceiveAsync(session.Token)).Number);
		await exchange;
	}

	[Fact]
	[Trait("Case", "TC-REKEY-021")]
	public async Task SecondKexInit_EndsTheConnectionAtOnce()
	{
		await using PeerSession session = new();
		await using SshTransport transport = await session.ConnectServerAsync();
		byte[] init = new PeerKexInit().ToPayload();
		await session.SendAsync(init);
		Task flood = Task.Run(
			async () =>
			{
				for (int copy = 0; copy < 1001; copy++)
				{
					await session.SendAsync(init);
				}
			},
			session.Token);

		await session.ExpectDisconnectAsync(SshDisconnectReason.ProtocolError);
		await Task.WhenAny(flood);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-REKEY-022")]
	public async Task RekeyThePeerNeverFinishes_EndsAtTheTimeLimit(bool peerSendsKexInit)
	{
		await using PeerSession session = new();
		ManualTimeProvider clock = new();
		SshServerTransportOptions options = Limited(static limits => limits.ReExchangeTimeout = TimeSpan.FromSeconds(10));
		options.TimeProvider = clock;
		await using SshTransport transport = await session.ConnectServerAsync(options);
		ValueTask exchange = transport.RequestKeyExchangeAsync(session.Token);
		await session.ReadKexInitAsync();

		if (peerSendsKexInit)
		{
			await session.SendAsync(new PeerKexInit().ToPayload());
			await Task.Delay(100, session.Token);
		}

		clock.Advance(TimeSpan.FromSeconds(9));
		Assert.False(transport.Closed.IsCompleted);

		clock.Advance(TimeSpan.FromSeconds(1));
		await session.ExpectDisconnectAsync(SshDisconnectReason.KeyExchangeFailed);
		await Assert.ThrowsAsync<SshDisconnectedException>(async () => await exchange);
	}

	[Fact]
	[Trait("Case", "TC-REKEY-023")]
	public async Task DataQueuedDuringARekey_IsBounded()
	{
		await using PeerSession session = new();
		ManualTimeProvider clock = new();
		SshServerTransportOptions options = Limited(static limits => limits.MaximumQueuedBytes = 64 * 1024);
		options.TimeProvider = clock;
		await using SshTransport transport = await session.ConnectServerAsync(options);
		ValueTask exchange = transport.RequestKeyExchangeAsync(session.Token);
		await session.ReadKexInitAsync();
		int accepted = 0;
		Task writing = Task.Run(
			async () =>
			{
				while (true)
				{
					await transport.SendAsync(new SshMessage(SshMessageNumbers.CHANNEL_DATA, new byte[16 * 1024]), session.Token);
					Interlocked.Increment(ref accepted);
				}
			},
			session.Token);
		await Task.Delay(200, session.Token);

		Assert.False(writing.IsCompleted);
		Assert.InRange(Volatile.Read(ref accepted), 1, 5);

		clock.Advance(TimeSpan.FromMinutes(1));
		await Assert.ThrowsAsync<SshDisconnectedException>(() => writing);
		await Assert.ThrowsAsync<SshDisconnectedException>(async () => await exchange);
	}

	[Fact]
	[Trait("Case", "TC-REKEY-024")]
	public async Task PeerThatNeverRekeys_GetsOurRekeys()
	{
		await using PeerSession session = new();
		ManualTimeProvider clock = new();
		SshServerTransportOptions options = Limited(static limits => limits.ReExchangeDataLimit = 64 * 1024);
		options.TimeProvider = clock;
		await using SshTransport transport = await session.ConnectServerAsync(options);
		await SendUntilKexInitAsync(session, transport);
		await session.SendAsync(new PeerKexInit().ToPayload());
		await session.SendAsync(PeerSession.ClientMessage());

		byte[] payload = await session.ReadAsync();

		while (payload[0] != SshMessageNumbers.NEWKEYS)
		{
			payload = await session.ReadAsync();
		}

		await session.SendAsync([SshMessageNumbers.NEWKEYS]);

		// The hour starts when the exchange is over, which a message delivered after NEWKEYS shows.
		await session.SendAsync([SshMessageNumbers.GLOBAL_REQUEST]);
		await transport.ReceiveAsync(session.Token);
		clock.Advance(TimeSpan.FromHours(1));

		while (payload[0] != SshMessageNumbers.KEXINIT)
		{
			payload = await session.ReadAsync();
		}
	}

	[Fact]
	[Trait("Case", "TC-REKEY-025")]
	public async Task RekeysBackToBack_DeliverInOrderAndHoldNothing()
	{
		await using PeerSession session = new();
		await using SshTransport transport = await session.ConnectServerAsync(Limited(static limits => limits.MaximumPeerReExchangesPerMinute = 100));

		for (byte exchange = 0; exchange < 20; exchange++)
		{
			foreach (byte half in (byte[])[0, 1])
			{
				byte[] data = Data(32 * 1024);
				data[1] = exchange;
				data[2] = half;
				await session.SendAsync(data);

				SshMessage received = await transport.ReceiveAsync(session.Token);

				Assert.Equal((exchange, half), (received.Body.Span[0], received.Body.Span[1]));
			}

			await session.RekeyAsync(sutIsServer: true);
			Assert.Equal(0, transport.BufferedBytes);
		}

		Assert.False(transport.Closed.IsCompleted);
	}

	[Fact]
	[Trait("Case", "TC-REKEY-026")]
	public void Aes_IsDueAtTheDataLimitFirst() => AssertByteLimit(new SshLimits(), blockSize: 16, GIB);

	private static void AssertByteLimit(SshLimits limits, int blockSize, long due)
	{
		SshKeyUsage usage = new(limits, blockSize);
		usage.Add(1, due - blockSize);
		Assert.False(usage.IsRekeyDue);

		usage.Add(1, blockSize);
		Assert.True(usage.IsRekeyDue);
	}

	private static void AssertPacketLimit()
	{
		SshKeyUsage usage = new(new SshLimits(), blockSize: 16);
		usage.Add((1L << 31) - 1, 16);
		Assert.False(usage.IsRekeyDue);

		usage.Add(1, 16);
		Assert.True(usage.IsRekeyDue);
	}

	private static SshServerTransportOptions Limited(Action<SshLimits> set)
	{
		SshServerTransportOptions options = PeerSession.ServerOptions();
		set(options.Limits);

		return options;
	}

	private static byte[] Data(int length)
	{
		byte[] data = new byte[length];
		data[0] = SshMessageNumbers.CHANNEL_DATA;

		return data;
	}

	/// <summary>Runs the rest of an exchange the side under test has started.</summary>
	private static async Task CompleteAsync(PeerSession session, bool sutIsServer)
	{
		await session.ReadKexInitAsync();
		await session.SendAsync(new PeerKexInit().ToPayload());
		await session.RunMethodAsync(sutIsServer);
	}

	private static async Task SendBothWaysAsync(PeerSession session, SshTransport transport)
	{
		await transport.SendAsync(new SshMessage(SshMessageNumbers.GLOBAL_REQUEST, default), session.Token);
		await session.ExpectAsync(SshMessageNumbers.GLOBAL_REQUEST);
		await session.SendAsync([SshMessageNumbers.GLOBAL_REQUEST]);
		await transport.ReceiveAsync(session.Token);
	}

	private static async Task SendUntilKexInitAsync(PeerSession session, SshTransport transport)
	{
		_ = Task.Run(
			async () =>
			{
				for (int packet = 0; packet < 40; packet++)
				{
					await transport.SendAsync(new SshMessage(SshMessageNumbers.CHANNEL_DATA, new byte[32 * 1024]), session.Token);
				}
			},
			session.Token);
		byte[] payload = await session.ReadAsync();

		while (payload[0] != SshMessageNumbers.KEXINIT)
		{
			payload = await session.ReadAsync();
		}
	}
}
