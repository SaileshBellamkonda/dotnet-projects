// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Protocol.Doubles;

namespace GoldBull.Ssh.Protocol.Connection;

/// <summary>What the channels of forwarded connections may use of a connection.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ForwardingLimitTests
{
	private const string CARRIED = "carried@tests.invalid";

	private static SshChannelOptions Forwarding => new() { IsForwarding = true };

	[Fact]
	[Trait("Case", "TC-CONN-019")]
	public async Task OpenBeyondTheForwardingLimit_FailsAndLeavesRoomForOtherChannels()
	{
		SshConnectionOptions options = new() { Limits = new() { MaximumForwardingChannels = 1 } };
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync(options: options);
		(ISshChannel first, uint number) = await peer.OpenFromSutAsync(options: Forwarding, peerChannel: 1);

		SshChannelOpenException refused = await Assert.ThrowsAsync<SshChannelOpenException>(
			() => peer.Connection.OpenChannelAsync(SshChannelTypes.SESSION, Forwarding, peer.Token).AsTask());

		Assert.Equal(SshChannelOpenFailureReason.ResourceShortage, refused.FailureReason);
		await peer.OpenFromSutAsync(peerChannel: 2);

		// A channel that closed gives its place back.
		await peer.SendAsync(ConnectionWire.Close(number));
		await peer.ExpectAsync(SshMessageNumbers.CHANNEL_CLOSE, 1);
		await first.DisposeAsync();
		await peer.OpenFromSutAsync(options: Forwarding, peerChannel: 3);
	}

	[Fact]
	[Trait("Case", "TC-CONN-019")]
	public async Task AcceptBeyondTheForwardingLimit_IsRefused()
	{
		AcceptingChannelHandler carried = new(CARRIED, Forwarding);
		AcceptingChannelHandler sessions = new();
		SshConnectionOptions options = new()
		{
			ChannelHandlers = [carried, sessions],
			Limits = new() { MaximumForwardingChannels = 2 },
		};
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync(options: options);
		await peer.OpenFromPeerAsync(channelType: CARRIED, peerChannel: 1);

		// What this side opened counts with what the peer opened.
		await peer.OpenFromSutAsync(options: Forwarding, peerChannel: 2);
		await peer.OpenRefusedAsync(SshChannelOpenFailureReason.ResourceShortage, channelType: CARRIED, peerChannel: 3);

		await peer.OpenFromPeerAsync(peerChannel: 4);
	}

	[Fact]
	[Trait("Case", "TC-POLICY-026")]
	public async Task ForwardingIdleLimit_EndsForwardedChannelsOnly()
	{
		ManualTimeProvider time = new();
		SshConnectionOptions options = new()
		{
			TimeProvider = time,
			Limits = new() { ForwardingIdleTimeout = TimeSpan.FromMinutes(1) },
		};
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync(options: options);
		(ISshChannel plain, _) = await peer.OpenFromSutAsync(peerChannel: 1);
		(ISshChannel carried, uint number) = await peer.OpenFromSutAsync(options: Forwarding, peerChannel: 2);

		time.Advance(TimeSpan.FromSeconds(59));
		await peer.ExpectSilenceAsync();
		time.Advance(TimeSpan.FromSeconds(1));

		await peer.ExpectAsync(SshMessageNumbers.CHANNEL_CLOSE, 2);
		await peer.SendAsync(ConnectionWire.Close(number));
		await carried.Closed.WaitAsync(peer.Token);
		time.Advance(TimeSpan.FromHours(1));
		await peer.ExpectSilenceAsync();
		Assert.False(plain.Closed.IsCompleted);
	}
}
