// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Text;

using GoldBull.Ssh.Protocol.Doubles;

namespace GoldBull.Ssh.Protocol.Connection;

/// <summary>A subsystem over a session channel (RFC 4254 section 6.5).</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Trait("Category", "Pending")]
public sealed class SubsystemStreamTests
{
	private const string NAME = "echo@goldbull.test";

	[Fact]
	[Trait("Case", "TC-SESSREQ-001")]
	public async Task Subsystem_GetsAByteStreamInBothDirections()
	{
		SshConnectionOptions options = new() { ChannelHandlers = [new AcceptingChannelHandler()], Subsystems = [new EchoSubsystem(NAME)] };
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync(options: options);
		uint number = await peer.OpenFromPeerAsync();

		await peer.SendAsync(ConnectionWire.Request(number, SshSessionRequestNames.SUBSYSTEM, wantReply: true, ConnectionWire.Text(NAME)));
		await peer.ExpectAsync(SshMessageNumbers.CHANNEL_SUCCESS, ConnectionPeer.PEER_CHANNEL);
		await peer.SendAsync(ConnectionWire.Data(number, "ping"u8));

		PeerDataReader data = await peer.ExpectAsync(SshMessageNumbers.CHANNEL_DATA, ConnectionPeer.PEER_CHANNEL);
		Assert.Equal("ping", Encoding.UTF8.GetString(data.ReadString().Span));
	}

	[Fact]
	[Trait("Case", "TC-SESSREQ-002")]
	public async Task UnknownSubsystem_Fails()
	{
		SshConnectionOptions options = new() { ChannelHandlers = [new AcceptingChannelHandler()], Subsystems = [new EchoSubsystem(NAME)] };
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync(options: options);
		uint number = await peer.OpenFromPeerAsync();

		await peer.SendAsync(ConnectionWire.Request(number, SshSessionRequestNames.SUBSYSTEM, wantReply: true, ConnectionWire.Text("made-up@example.com")));

		await peer.ExpectAsync(SshMessageNumbers.CHANNEL_FAILURE, ConnectionPeer.PEER_CHANNEL);
	}
}
