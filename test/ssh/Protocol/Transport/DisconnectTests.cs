// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Protocol.Doubles;

namespace GoldBull.Ssh.Protocol.Transport;

/// <summary>SSH_MSG_DISCONNECT, IGNORE and DEBUG (RFC 4253 section 11).</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DisconnectTests
{
	[Theory]
	[InlineData(1u)]
	[InlineData(2u)]
	[InlineData(3u)]
	[InlineData(5u)]
	[InlineData(6u)]
	[InlineData(7u)]
	[InlineData(8u)]
	[InlineData(9u)]
	[InlineData(10u)]
	[InlineData(11u)]
	[InlineData(12u)]
	[InlineData(13u)]
	[InlineData(14u)]
	[InlineData(15u)]
	[InlineData(0xfe000001u)]
	[Trait("Case", "TC-TRANSPORT-053")]
	public void Disconnect_ReadsBackWithItsReason(uint reason)
	{
		byte[] payload = SshTransportMessages.Disconnect((SshDisconnectReason)reason, "why", "en");

		SshDisconnect disconnect = SshTransportMessages.ParseDisconnect(payload);

		Assert.Equal((SshDisconnectReason)reason, disconnect.Reason);
		Assert.Equal(reason <= 15, Enum.IsDefined(disconnect.Reason));
		Assert.Equal("why", disconnect.Description);
		Assert.Equal("en", disconnect.LanguageTag);
		Assert.True(disconnect.SentByPeer);
	}

	[Fact]
	[Trait("Case", "TC-TRANSPORT-053")]
	public void ReservedReason_IsNeverSent_AndIsReadAsItIs()
	{
		Assert.Throws<ArgumentOutOfRangeException>(static () => SshTransportMessages.Disconnect((SshDisconnectReason)4));

		byte[] payload = new PeerDataWriter().WriteByte(SshMessageNumbers.DISCONNECT).WriteUInt32(4).WriteString("").WriteString("").ToArray();

		Assert.Equal((SshDisconnectReason)4, SshTransportMessages.ParseDisconnect(payload).Reason);
	}

	[Fact]
	[Trait("Case", "TC-TRANSPORT-054")]
	public async Task SentDisconnect_IsTheLastPacket_AlsoWithDataQueued()
	{
		await using PeerSession session = new();
		await using SshTransport transport = await session.ConnectServerAsync();
		_ = transport.RequestKeyExchangeAsync(session.Token).AsTask();
		await session.ReadKexInitAsync();
		ValueTask queued = transport.SendAsync(new SshMessage(SshMessageNumbers.CHANNEL_DATA, new byte[100]), session.Token);
		await transport.DisconnectAsync(cancellationToken: session.Token);

		await session.ExpectDisconnectAsync(SshDisconnectReason.ByApplication);
		await Assert.ThrowsAsync<SshDisconnectedException>(async () => await transport.SendAsync(new SshMessage(SshMessageNumbers.CHANNEL_DATA, new byte[1]), session.Token));

		// A send that was still waiting for its turn may finish after the disconnect has, and then reports the end.
		Exception? outcome = await Record.ExceptionAsync(() => queued.AsTask().WaitAsync(session.Token));
		Assert.True(outcome is null or SshDisconnectedException, outcome?.ToString());
	}

	// The peer says why and closes, and this side sends before it has read that.
	[Fact]
	[Trait("Case", "TC-TRANSPORT-054")]
	public async Task SendThatFindsThePeerGone_GivesTheReasonThePeerSent()
	{
		await using PeerSession session = new();
		await using TappedCarrier slow = new(session.SutEnd);
		Task<SshTransport> accepting = SshTransport.AcceptAsync(session.PeerEnd, PeerSession.ServerOptions(), session.Token).AsTask();
		await using SshTransport client = await SshTransport.ConnectAsync(slow, PeerSession.ClientOptions(), session.Token);
		await using SshTransport server = await accepting;
		slow.HoldReads();
		await server.DisconnectAsync(SshDisconnectReason.NoMoreAuthMethodsAvailable, cancellationToken: session.Token);

		Task send = client.SendAsync(ServiceRequest(), session.Token).AsTask();
		Assert.NotSame(send, await Task.WhenAny(send, Task.Delay(TimeSpan.FromMilliseconds(200), session.Token)));
		slow.ReleaseReads();

		SshDisconnectedException ended = await Assert.ThrowsAsync<SshDisconnectedException>(() => send);
		Assert.Equal(SshDisconnectReason.NoMoreAuthMethodsAvailable, ended.Disconnect?.Reason);
		Assert.True(ended.Disconnect?.SentByPeer);
	}

	// Nothing more may ever be read, so the wait for the peer's last word has an end.
	[Fact]
	[Trait("Case", "TC-TRANSPORT-054")]
	public async Task SendThatFindsThePeerGone_IsALostConnectionWhenNothingMoreArrives()
	{
		await using PeerSession session = new();
		await using TappedCarrier silent = new(session.SutEnd);
		Task<SshTransport> accepting = SshTransport.AcceptAsync(session.PeerEnd, PeerSession.ServerOptions(), session.Token).AsTask();
		await using SshTransport client = await SshTransport.ConnectAsync(silent, PeerSession.ClientOptions(), session.Token);
		await using SshTransport server = await accepting;
		silent.HoldReads();
		await session.PeerEnd.DisposeAsync();

		SshDisconnectedException ended = await Assert.ThrowsAsync<SshDisconnectedException>(
			() => client.SendAsync(ServiceRequest(), session.Token).AsTask().WaitAsync(TimeSpan.FromSeconds(10), session.Token));

		Assert.Equal(SshDisconnectReason.ConnectionLost, ended.DisconnectReason);
	}

	// The send that waits for the peer's last word holds what the disconnect needs, and on a clock that stands still only
	// the disconnect can end that wait.
	[Fact]
	[Trait("Case", "TC-TRANSPORT-054")]
	public async Task Disconnect_DoesNotWaitForASendThatFoundThePeerGone()
	{
		await using PeerSession session = new();
		await using TappedCarrier silent = new(session.SutEnd);
		SshClientTransportOptions options = PeerSession.ClientOptions();
		options.TimeProvider = new ManualTimeProvider();
		Task<SshTransport> accepting = SshTransport.AcceptAsync(session.PeerEnd, PeerSession.ServerOptions(), session.Token).AsTask();
		await using SshTransport client = await SshTransport.ConnectAsync(silent, options, session.Token);
		await using SshTransport server = await accepting;
		silent.HoldReads();
		await session.PeerEnd.DisposeAsync();
		Task send = client.SendAsync(ServiceRequest(), session.Token).AsTask();
		Assert.NotSame(send, await Task.WhenAny(send, Task.Delay(TimeSpan.FromMilliseconds(200), session.Token)));

		await client.DisconnectAsync(cancellationToken: session.Token).AsTask().WaitAsync(TimeSpan.FromSeconds(10), session.Token);

		await Assert.ThrowsAsync<SshDisconnectedException>(() => send);
	}

	[Fact]
	[Trait("Case", "TC-TRANSPORT-054")]
	public async Task ReceivedDisconnect_StopsDelivery()
	{
		await using PeerSession session = new();
		await using SshTransport transport = await session.ConnectServerAsync();

		// One write, because the transport may close as soon as it has the first packet.
		byte[] disconnect = new PeerPacketFrame { Payload = Disconnect(SshDisconnectReason.ByApplication, "bye") }.ToArray();
		byte[] after = new PeerPacketFrame { Payload = new byte[] { SshMessageNumbers.GLOBAL_REQUEST } }.ToArray();
		await session.Peer.SendBytesAsync((byte[])[.. disconnect, .. after], session.Token);

		SshDisconnectedException exception = await Assert.ThrowsAsync<SshDisconnectedException>(async () => await transport.ReceiveAsync(session.Token));

		Assert.True(exception.Disconnect?.SentByPeer);
		await Assert.ThrowsAsync<SshDisconnectedException>(async () => await transport.ReceiveAsync(session.Token));
	}

	[Fact]
	[Trait("Case", "TC-TRANSPORT-055")]
	public async Task DisconnectDuringAnExchange_FailsPendingCallsWithItsReason()
	{
		await using PeerSession session = new();
		await using SshTransport transport = await session.ConnectServerAsync();
		ValueTask exchange = transport.RequestKeyExchangeAsync(session.Token);
		await session.ReadKexInitAsync();
		await session.SendAsync(Disconnect(SshDisconnectReason.ByApplication, "going away"));

		SshDisconnectedException exception = await Assert.ThrowsAsync<SshDisconnectedException>(async () => await exchange);

		Assert.Equal(SshDisconnectReason.ByApplication, exception.Disconnect?.Reason);
		Assert.Equal("going away", exception.Disconnect?.Description);
	}

	[Fact]
	[Trait("Case", "TC-TRANSPORT-056")]
	public async Task TruncatedDisconnect_EndsWithoutADescription()
	{
		await using PeerSession session = new();
		await using SshTransport transport = await session.ConnectServerAsync();
		await session.SendAsync(new PeerDataWriter().WriteByte(SshMessageNumbers.DISCONNECT).WriteUInt32(11).WriteUInt32(100).WriteRaw("abc"u8).ToArray());

		SshDisconnectedException exception = await Assert.ThrowsAsync<SshDisconnectedException>(async () => await transport.ReceiveAsync(session.Token));

		Assert.True(string.IsNullOrEmpty(exception.Disconnect?.Description));
		Assert.Empty(await session.Peer.ReadToEndAsync(session.Token));
	}

	[Theory]
	[InlineData(0)]
	[InlineData(1000)]
	[Trait("Case", "TC-TRANSPORT-057")]
	public async Task Ignore_IsDroppedAtAnyTime(int length)
	{
		await using PeerSession session = new() { Strict = true };
		await using SshTransport transport = await session.ConnectServerAsync(init: PeerKexInit.With("kex-strict-c"));
		byte[] ignore = new PeerDataWriter().WriteByte(SshMessageNumbers.IGNORE).WriteString(new byte[length]).ToArray();
		ValueTask<string> accepted = transport.AcceptServiceAsync(session.Token);
		await session.SendAsync(ignore);
		await session.SendAsync(new PeerDataWriter().WriteByte(SshMessageNumbers.SERVICE_REQUEST).WriteString("ssh-userauth").ToArray());
		await session.ExpectAsync(SshMessageNumbers.SERVICE_ACCEPT);
		await session.SendAsync(ignore);
		await session.SendAsync([SshMessageNumbers.GLOBAL_REQUEST]);

		Assert.Equal("ssh-userauth", await accepted);
		Assert.Equal(SshMessageNumbers.GLOBAL_REQUEST, (await transport.ReceiveAsync(session.Token)).Number);
	}

	[Theory]
	[InlineData(false, false, 0)]
	[InlineData(true, false, 1)]
	[InlineData(true, true, 2)]
	[Trait("Case", "TC-TRANSPORT-058")]
	public async Task Debug_IsShownAsThePeerAsksAndEscaped(bool listens, bool wantsOptional, int expected)
	{
		await using PeerSession session = new();
		ConcurrentQueue<SshDebugMessage> messages = new();
		SshClientTransportOptions options = PeerSession.ClientOptions();
		options.DebugListener = listens ? messages.Enqueue : null;
		options.IncludeOptionalDebugMessages = wantsOptional;
		await using SshTransport transport = await session.ConnectClientAsync(options);

		foreach (bool always in (bool[])[true, false])
		{
			await session.SendAsync(new PeerDataWriter().WriteByte(SshMessageNumbers.DEBUG).WriteBoolean(always).WriteString("x\u001b\u0090y").WriteString("").ToArray());
		}

		await session.SendAsync([SshMessageNumbers.GLOBAL_REQUEST]);
		await transport.ReceiveAsync(session.Token);

		Assert.Equal(expected, messages.Count);
		Assert.All(messages, static message => Assert.DoesNotContain(message.TerminalText, char.IsControl));
	}

	private static byte[] Disconnect(SshDisconnectReason reason, string description) =>
		new PeerDataWriter().WriteByte(SshMessageNumbers.DISCONNECT).WriteUInt32((uint)reason).WriteString(description).WriteString("").ToArray();

	private static SshMessage ServiceRequest() =>
		new(SshMessageNumbers.SERVICE_REQUEST, new PeerDataWriter().WriteString("ssh-userauth").ToArray());
}
