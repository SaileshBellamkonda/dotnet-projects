// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Protocol.Doubles;
using GoldBull.Ssh.TestKit.Logging;

namespace GoldBull.Ssh.Protocol.Connection;

/// <summary>The bounds on what a peer can use up (RFC 4254 section 5).</summary>
/// <remarks>Specification: RFC 4254 sections 4, 5 and 6.4.</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class ConnectionLimitTests
{
	[Fact]
	[Trait("Case", "TC-CONN-019")]
	public async Task ChannelOverTheLimit_IsRefused()
	{
		AcceptingChannelHandler handler = new();
		SshConnectionOptions options = new() { ChannelHandlers = [handler], Limits = new() { MaximumChannels = 3 } };
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync(options: options);
		uint first = await peer.OpenFromPeerAsync(peerChannel: 1);
		ISshChannel channel = await handler.NextAsync(peer.Token);
		await peer.OpenFromPeerAsync(peerChannel: 2);
		await peer.OpenFromPeerAsync(peerChannel: 3);

		await peer.OpenRefusedAsync(SshChannelOpenFailureReason.ResourceShortage, peerChannel: 4);

		await peer.SendAsync(ConnectionWire.Data(first, "x"u8));
		await channel.Stream.ReadExactlyAsync(new byte[1], peer.Token);
	}

	[Fact]
	[Trait("Case", "TC-CONN-020")]
	public async Task OpenAndCloseChurn_LeavesNoState()
	{
		SshConnectionOptions options = new() { ChannelHandlers = [new AcceptingChannelHandler()], Limits = new() { MaximumChannels = 10 } };
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync(options: options);

		for (uint cycle = 0; cycle < 10_000; cycle++)
		{
			uint number = await peer.OpenFromPeerAsync(peerChannel: cycle);
			await peer.SendAsync(ConnectionWire.Close(number));
			await peer.ExpectAsync(SshMessageNumbers.CHANNEL_CLOSE, cycle);
		}
	}

	[Fact]
	[Trait("Case", "TC-CONN-035")]
	public async Task StalledReader_HoldsBackOnlyItsChannel()
	{
		const long LIMIT = 16 * 1024 * 1024;
		const int CHANNELS = 20;
		AcceptingChannelHandler handler = new();
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync(options: new() { ChannelHandlers = [handler] });
		List<(uint Number, uint Window, ISshChannel Channel)> channels = [];
		long granted = 0;

		for (uint index = 0; index < CHANNELS; index++)
		{
			await peer.SendAsync(ConnectionWire.Open(SshChannelTypes.SESSION, index, ConnectionPeer.WINDOW, ConnectionPeer.PACKET));
			PeerDataReader confirmation = await peer.ExpectAsync(SshMessageNumbers.CHANNEL_OPEN_CONFIRMATION, index);
			uint number = confirmation.ReadUInt32();
			uint window = confirmation.ReadUInt32();
			granted += window;
			channels.Add((number, window, await handler.NextAsync(peer.Token)));
		}

		Assert.InRange(granted, 1, LIMIT);

		for (uint sent = 0; sent < channels[0].Window; sent += Math.Min(ConnectionPeer.PACKET, channels[0].Window - sent))
		{
			await peer.SendAsync(ConnectionWire.Data(channels[0].Number, new byte[Math.Min(ConnectionPeer.PACKET, channels[0].Window - sent)]));
		}

		await peer.ExpectSilenceAsync();
		await peer.SendAsync(ConnectionWire.Data(channels[1].Number, "x"u8));
		await channels[1].Channel.Stream.ReadExactlyAsync(new byte[1], peer.Token);
	}

	[Fact]
	[Trait("Case", "TC-CONN-036")]
	public async Task OneByteAdjustments_StillMakeProgress()
	{
		const int LENGTH = 200;
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync();
		(ISshChannel channel, uint number) = await peer.OpenFromSutAsync(window: 0);

		Task write = channel.Stream.WriteAsync(new byte[LENGTH], peer.Token).AsTask();

		for (int index = 0; index < LENGTH; index++)
		{
			await peer.SendAsync(ConnectionWire.WindowAdjust(number, 1));
		}

		Assert.Equal(LENGTH, (await peer.ReadDataAsync(LENGTH)).Sum());
		await write;
	}
}
