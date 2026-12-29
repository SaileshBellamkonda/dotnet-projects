// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Protocol.Doubles;

namespace GoldBull.Ssh.Protocol.Connection;

/// <summary>How a program ended: the report is kept when the channel closes at once, and only the first counts.</summary>
/// <remarks>Specification: RFC 4254 section 6.10.</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ExitStatusTests
{
	[Fact]
	[Trait("Case", "TC-SESSION-029")]
	public async Task ExitStatusAfterTheEndOfFile_IsHandledBeforeTheChannelCountsAsClosed()
	{
		TaskCompletionSource<bool> handled = new(TaskCreationOptions.RunContinuationsAsynchronously);
		DelegateChannelRequestHandler exit = new(SshSessionRequestNames.EXIT_STATUS, () => handled.Task);
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync(sutIsServer: false);
		(ISshChannel channel, uint number) = await peer.OpenFromSutAsync(options: new() { RequestHandlers = [exit] });

		await peer.SendTogetherAsync(
			ConnectionWire.Eof(number),
			ConnectionWire.Request(number, SshSessionRequestNames.EXIT_STATUS, wantReply: false, [0, 0, 0, 3]),
			ConnectionWire.Close(number));
		await peer.ExpectAsync(SshMessageNumbers.CHANNEL_CLOSE, ConnectionPeer.PEER_CHANNEL);
		await peer.ExpectSilenceAsync();
		Assert.False(channel.Closed.IsCompleted);

		handled.SetResult(true);

		await channel.Closed.WaitAsync(peer.Token);
		Assert.Equal(1, exit.Calls);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-SESSION-030")]
	public async Task SecondExitReport_IsNotDelivered(bool wantReply)
	{
		DelegateChannelRequestHandler status = new(SshSessionRequestNames.EXIT_STATUS);
		DelegateChannelRequestHandler signal = new(SshSessionRequestNames.EXIT_SIGNAL);
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync(sutIsServer: false);
		(ISshChannel channel, uint number) = await peer.OpenFromSutAsync(options: new() { RequestHandlers = [status, signal] });

		await peer.SendTogetherAsync(
			ConnectionWire.Request(number, SshSessionRequestNames.EXIT_STATUS, wantReply: false, [0, 0, 0, 3]),
			ConnectionWire.Request(number, SshSessionRequestNames.EXIT_SIGNAL, wantReply),
			ConnectionWire.Request(number, SshSessionRequestNames.EXIT_STATUS, wantReply: false, [0, 0, 0, 4]),
			ConnectionWire.Close(number));
		await channel.Closed.WaitAsync(peer.Token);

		Assert.Equal(1, status.Calls);
		Assert.Equal(0, signal.Calls);
	}
}
