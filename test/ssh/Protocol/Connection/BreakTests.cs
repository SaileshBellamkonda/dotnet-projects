// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Protocol.Doubles;

namespace GoldBull.Ssh.Protocol.Connection;

/// <summary>The break request (RFC 4335 section 3).</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Trait("Category", "Pending")]
public sealed class BreakTests
{
	[Theory]
	[InlineData(1, 500)]
	[InlineData(100_000, 3000)]
	[InlineData(0, 0)]
	[Trait("Case", "TC-SESSREQ-011")]
	public void Length_IsBroughtIntoRange(uint sent, int read)
	{
		SshRequest request = new(SshSessionRequestNames.BREAK, new PeerDataWriter().WriteUInt32(sent).ToArray(), WantReply: true);

		TimeSpan length = SshSessionRequests.ParseBreak(request);

		Assert.Equal(TimeSpan.FromMilliseconds(read), length);
	}

	[Fact]
	[Trait("Case", "TC-SESSREQ-012")]
	public async Task BreakBeforeAProgram_Fails()
	{
		DelegateChannelRequestHandler handler = new(SshSessionRequestNames.BREAK);
		SshConnectionOptions options = new() { ChannelHandlers = [new AcceptingChannelHandler()], ChannelRequestHandlers = [handler] };
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync(options: options);
		uint number = await peer.OpenFromPeerAsync();

		await peer.SendAsync(ConnectionWire.Request(number, SshSessionRequestNames.BREAK, wantReply: true, new PeerDataWriter().WriteUInt32(500).ToArray()));

		await peer.ExpectAsync(SshMessageNumbers.CHANNEL_FAILURE, ConnectionPeer.PEER_CHANNEL);
		Assert.Equal(0, handler.Calls);
	}
}
