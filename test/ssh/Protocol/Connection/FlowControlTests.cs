// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Protocol.Doubles;

namespace GoldBull.Ssh.Protocol.Connection;

/// <summary>Window flow control and its absence (RFC 4254 section 5.2, RFC 8308 section 3.3).</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Trait("Category", "Pending")]
public sealed class FlowControlTests
{
	[Fact]
	[Trait("Case", "TC-CONN-008")]
	public async Task Writer_WaitsForWindow()
	{
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync();
		(ISshChannel channel, uint number) = await peer.OpenFromSutAsync(window: 0);

		Task write = channel.Stream.WriteAsync(new byte[10], peer.Token).AsTask();
		await peer.ExpectSilenceAsync();
		Assert.False(write.IsCompleted);
		await peer.SendAsync(ConnectionWire.WindowAdjust(number, 10));

		await peer.ReadDataAsync(10);
		await write;
	}

	[Fact]
	[Trait("Case", "TC-CONN-010")]
	public async Task Window_CanReachItsMaximum()
	{
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync();
		(ISshChannel channel, uint number) = await peer.OpenFromSutAsync(window: 100);

		await peer.SendAsync(ConnectionWire.WindowAdjust(number, uint.MaxValue - 100));
		await peer.ExpectSilenceAsync();
		Task write = channel.Stream.WriteAsync(new byte[200], peer.Token).AsTask();

		await peer.ReadDataAsync(200);
		await write;
	}

	[Fact]
	[Trait("Case", "TC-CONN-011")]
	public async Task WindowOverItsMaximum_Disconnects()
	{
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync();
		(_, uint number) = await peer.OpenFromSutAsync(window: 100);

		await peer.SendAsync(ConnectionWire.WindowAdjust(number, uint.MaxValue - 99));

		await peer.ExpectDisconnectAsync(SshDisconnectReason.ProtocolError);
	}

	[Fact]
	[Trait("Case", "TC-CONN-012")]
	public async Task Data_RespectsThePeerLimits()
	{
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync();
		(ISshChannel channel, uint number) = await peer.OpenFromSutAsync(window: 100, maximumPacket: 32);

		Task write = channel.Stream.WriteAsync(new byte[1000], peer.Token).AsTask();

		List<int> first = await peer.ReadDataAsync(100);
		Assert.Equal(100, first.Sum());
		await peer.ExpectSilenceAsync();
		await peer.SendAsync(ConnectionWire.WindowAdjust(number, 900));
		List<int> rest = await peer.ReadDataAsync(900);
		Assert.Equal(900, rest.Sum());
		Assert.All(first.Concat(rest), static length => Assert.InRange(length, 1, 32));
		await write;
	}

	[Fact]
	[Trait("Case", "TC-CONN-013")]
	public async Task DataAndExtendedData_ShareTheWindow()
	{
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync();
		(ISshChannel channel, uint number) = await peer.OpenFromSutAsync(window: 100);
		Stream errors = channel.GetExtendedDataStream(SshExtendedDataTypes.STANDARD_ERROR);

		Task writes = Task.WhenAll(
			channel.Stream.WriteAsync(new byte[60], peer.Token).AsTask(),
			errors.WriteAsync(new byte[60], peer.Token).AsTask());

		Assert.Equal(100, (await peer.ReadDataAsync(100)).Sum());
		await peer.ExpectSilenceAsync();
		await peer.SendAsync(ConnectionWire.WindowAdjust(number, 20));
		await peer.ReadDataAsync(20);
		await writes;
	}

	[Fact]
	[Trait("Case", "TC-CONN-014")]
	public async Task PeerOverTheWindow_Disconnects()
	{
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync();
		(ISshChannel channel, uint number) = await peer.OpenFromSutAsync(options: new() { WindowSize = 10 });

		await peer.SendAsync(ConnectionWire.Data(number, new byte[11]));

		await peer.ExpectDisconnectAsync(SshDisconnectReason.ProtocolError);
		await Assert.ThrowsAsync<SshDisconnectedException>(() => channel.Stream.ReadExactlyAsync(new byte[1], peer.Token).AsTask());
	}

	[Fact]
	[Trait("Case", "TC-CONN-039")]
	public async Task WithoutFlowControl_WindowsAreIgnored()
	{
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync(
			ownExtensions: [new AnnouncingExtension("no-flow-control", "p")],
			peerExtension: ("no-flow-control", "s"));
		(ISshChannel channel, uint number) = await peer.OpenFromSutAsync(window: 0, options: new() { WindowSize = 10 });

		Task write = channel.Stream.WriteAsync(new byte[100], peer.Token).AsTask();
		await peer.ReadDataAsync(100);
		await write;
		await peer.SendAsync(ConnectionWire.Data(number, new byte[100]));

		await channel.Stream.ReadExactlyAsync(new byte[100], peer.Token);
	}

	[Theory]
	[InlineData("p", null)]
	[InlineData(null, "p")]
	[InlineData("s", "s")]
	[Trait("Case", "TC-CONN-040")]
	public async Task FlowControl_StaysUnlessBothAskAndOnePrefers(string? own, string? other)
	{
		IReadOnlyList<ISshExtension>? ownExtensions = own is null ? null : [new AnnouncingExtension("no-flow-control", own)];
		(string Name, string Value)? peerExtension = other is null ? null : ("no-flow-control", other);
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync(ownExtensions: ownExtensions, peerExtension: peerExtension);
		(_, uint number) = await peer.OpenFromSutAsync(options: new() { WindowSize = 10 });

		await peer.SendAsync(ConnectionWire.Data(number, new byte[11]));

		await peer.ExpectDisconnectAsync(SshDisconnectReason.ProtocolError);
	}
}
