// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Text;

using GoldBull.Ssh.Protocol.Doubles;

namespace GoldBull.Ssh.Protocol.Connection;

/// <summary>Data packets and their sizes (RFC 4254 section 5.2).</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Trait("Category", "Pending")]
public sealed class ChannelDataTests
{
	[Fact]
	[Trait("Case", "TC-CONN-015")]
	public async Task DataOverTheMaximumPacket_Disconnects()
	{
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync();
		(_, uint number) = await peer.OpenFromSutAsync(options: new() { MaximumPacketSize = 1024 });

		await peer.SendAsync(ConnectionWire.Data(number, new byte[4096]));

		await peer.ExpectDisconnectAsync(SshDisconnectReason.ProtocolError);
	}

	[Fact]
	[Trait("Case", "TC-CONN-016")]
	public async Task AdvertisedMaximumPacket_FitsTheTransportLimit()
	{
		const int LIMIT = 35000;
		SshConnectionOptions options = new() { Limits = new() { DefaultMaximumChannelPacketSize = 1024 * 1024 } };
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync(options: options, limits: new() { MaximumPacketLength = LIMIT });
		Task<ISshChannel> open = peer.Connection.OpenChannelAsync(SshChannelTypes.SESSION, cancellationToken: peer.Token).AsTask();

		PeerDataReader request = await peer.ExpectAsync(SshMessageNumbers.CHANNEL_OPEN);
		request.ReadText();
		uint number = request.ReadUInt32();
		request.ReadUInt32();
		uint advertised = request.ReadUInt32();

		Assert.InRange(advertised, 1u, (uint)LIMIT - 1);
		await peer.SendAsync(ConnectionWire.Confirmation(number, ConnectionPeer.PEER_CHANNEL, ConnectionPeer.WINDOW, ConnectionPeer.PACKET));
		await open;
	}

	[Fact]
	[Trait("Case", "TC-CONN-017")]
	public async Task LargePeerMaximum_KeepsPacketsWithinTheTransportLimit()
	{
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync();
		(ISshChannel channel, _) = await peer.OpenFromSutAsync(maximumPacket: uint.MaxValue);

		Task write = channel.Stream.WriteAsync(new byte[100_000], peer.Token).AsTask();

		// The scripted peer refuses a packet of more than 35000 bytes, the size every implementation accepts.
		List<int> lengths = await peer.ReadDataAsync(100_000);
		await write;
		Assert.Equal(100_000, lengths.Sum());
	}

	[Fact]
	[Trait("Case", "TC-CONN-034")]
	public async Task PrivateExtendedData_IsCountedAndDiscarded()
	{
		const uint PRIVATE_TYPE = 0xFE000001;
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync();
		(ISshChannel channel, uint number) = await peer.OpenFromSutAsync(options: new() { WindowSize = 100 });

		await peer.SendAsync(ConnectionWire.ExtendedData(number, PRIVATE_TYPE, new byte[100]));

		uint granted = (await peer.ExpectAsync(SshMessageNumbers.CHANNEL_WINDOW_ADJUST, ConnectionPeer.PEER_CHANNEL)).ReadUInt32();
		Assert.InRange(granted, 1u, 100u);
		await peer.SendAsync(ConnectionWire.Data(number, "x"u8));
		byte[] received = new byte[1];
		await channel.Stream.ReadExactlyAsync(received, peer.Token);
		Assert.Equal("x", Encoding.UTF8.GetString(received));
	}
}
