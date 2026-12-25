// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Protocol.Connection;
using GoldBull.Ssh.Protocol.Doubles;
using GoldBull.Ssh.Protocol.Negotiation;
using GoldBull.Ssh.Protocol.Packets;

namespace GoldBull.Ssh.Protocol.Transport;

// Specification: none (GoldBull design). What the meter of the transport and its channels reports.
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TransportTelemetryTests
{
	private const string HANDSHAKE = "ssh.protocol.handshake.duration";
	private const string REKEY = "ssh.protocol.rekey.duration";
	private const string CHANNELS = "ssh.protocol.channels";
	private const string REFUSED = "ssh.protocol.channels.refused";

	[Theory]
	[InlineData(false, "client")]
	[InlineData(true, "server")]
	[Trait("Case", "TC-SRVTEL-006")]
	public async Task HandshakeAndRekey_AreTimed(bool sutIsServer, string role)
	{
		using TelemetryRecorder telemetry = new();
		await using PeerSession session = new();
		await using SshTransport transport = sutIsServer ? await session.ConnectServerAsync() : await session.ConnectClientAsync();
		string tags = $"ssh.kex.algorithm={TestRegistry.KEY_EXCHANGE};ssh.role={role}";

		(double value, string reported) = Assert.Single(telemetry.Of(HANDSHAKE));
		Assert.InRange(value, 0, 60);
		Assert.Equal(tags, reported);
		Assert.Empty(telemetry.Of(REKEY));

		await session.RekeyAsync(sutIsServer);

		// Delivered only after the exchange is over, so the rekey has been measured.
		await session.SendAsync([SshMessageNumbers.GLOBAL_REQUEST]);
		await transport.ReceiveAsync(session.Token);

		Assert.Equal(tags, Assert.Single(telemetry.Of(REKEY)).Tags);
		Assert.Single(telemetry.Of(HANDSHAKE));
	}

	[Fact]
	[Trait("Case", "TC-SRVTEL-006")]
	public async Task FailedHandshake_IsTimedWithWhyItEnded()
	{
		using TelemetryRecorder telemetry = new();
		await using PeerSession session = new();
		Task<SshTransport> transport = session.StartServer();
		await session.Peer.DisposeAsync();

		await Assert.ThrowsAnyAsync<SshException>(() => transport);

		string tags = Assert.Single(telemetry.Of(HANDSHAKE)).Tags;
		Assert.Contains($"error.type={typeof(SshDisconnectedException).FullName}", tags, StringComparison.Ordinal);
		Assert.EndsWith("ssh.role=server", tags, StringComparison.Ordinal);
		Assert.DoesNotContain("ssh.kex.algorithm", tags, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData((uint)SshDisconnectReason.ByApplication, "ByApplication")]
	[InlineData(4_242_424_242U, "other")]
	[Trait("Case", "TC-SRVTEL-004")]
	public async Task ReasonThePeerGave_IsAKnownNameOrOther_OnSpanAndMetric(uint sent, string reported)
	{
		using TelemetryRecorder telemetry = new();
		await using PeerSession session = new();
		Task<SshTransport> transport = session.StartServer();
		await session.ExchangeIdentificationAsync();
		await session.SendAsync(new PeerDataWriter().WriteByte(SshMessageNumbers.DISCONNECT).WriteUInt32(sent).WriteString("bye").WriteString("").ToArray());

		await Assert.ThrowsAnyAsync<SshException>(() => transport);

		Activity span = Assert.Single(telemetry.Stopped);
		Assert.Equal(reported, span.GetTagItem("ssh.disconnect.reason"));
		Assert.Contains($"ssh.disconnect.reason={reported};", Assert.Single(telemetry.Of(HANDSHAKE)).Tags, StringComparison.Ordinal);
	}

	[Fact]
	[Trait("Case", "TC-SRVTEL-006")]
	public async Task RekeyCutShort_IsTimedAsFailed()
	{
		using TelemetryRecorder telemetry = new();
		await using PeerSession session = new();
		await using SshTransport transport = await session.ConnectServerAsync();
		Task rekey = transport.RequestKeyExchangeAsync(session.Token).AsTask();
		await session.ReadKexInitAsync();

		await session.Peer.DisposeAsync();

		await Assert.ThrowsAnyAsync<SshException>(() => rekey);
		await transport.Closed.WaitAsync(session.Token);
		string tags = Assert.Single(telemetry.Of(REKEY)).Tags;
		Assert.Contains("error.type=", tags, StringComparison.Ordinal);
		Assert.DoesNotContain("ssh.kex.algorithm", tags, StringComparison.Ordinal);
	}

	[Fact]
	[Trait("Case", "TC-SRVTEL-006")]
	public async Task Channels_AreCountedWhileTheyAreOpen()
	{
		using TelemetryRecorder telemetry = new();
		(double, string) opened = (1, "ssh.channel.type=session;ssh.role=server");
		(double, string) closed = (-1, "ssh.channel.type=session;ssh.role=server");

		await using (ConnectionPeer peer = await ConnectionPeer.StartAsync(options: new() { ChannelHandlers = [new AcceptingChannelHandler()] }))
		{
			uint number = await peer.OpenFromPeerAsync();
			Assert.Equal([opened], telemetry.Of(CHANNELS));

			await peer.SendAsync(ConnectionWire.Close(number));
			await peer.ExpectAsync(SshMessageNumbers.CHANNEL_CLOSE, ConnectionPeer.PEER_CHANNEL);
			await peer.ExpectSilenceAsync();
			Assert.Equal([opened, closed], telemetry.Of(CHANNELS));

			// One this side opened, which the end of the connection closes.
			await peer.OpenFromSutAsync();
			Assert.Equal([opened, closed, opened], telemetry.Of(CHANNELS));
		}

		Assert.Equal([opened, closed, opened, closed], telemetry.Of(CHANNELS));
		Assert.Empty(telemetry.Of(REFUSED));
	}

	[Fact]
	[Trait("Case", "TC-SRVTEL-006")]
	public async Task RefusedChannels_AreCounted_AndAMadeUpTypeIsOther()
	{
		using TelemetryRecorder telemetry = new();
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync(
			options: new() { ChannelHandlers = [new RefusingChannelHandler(SshChannelTypes.SESSION, new SshChannelOpenException("no") { FailureReason = SshChannelOpenFailureReason.ResourceShortage })] });

		await peer.OpenRefusedAsync(SshChannelOpenFailureReason.UnknownChannelType, channelType: "canary-channel@contoso.example");
		await peer.OpenRefusedAsync(SshChannelOpenFailureReason.ResourceShortage);

		Assert.Equal(
			[
				(1, "ssh.channel.failure_reason=UnknownChannelType;ssh.channel.type=other;ssh.role=server"),
				(1, "ssh.channel.failure_reason=ResourceShortage;ssh.channel.type=session;ssh.role=server"),
			],
			telemetry.Of(REFUSED));
		Assert.Empty(telemetry.Of(CHANNELS));
	}
}
