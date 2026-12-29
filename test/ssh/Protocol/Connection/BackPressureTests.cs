// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Protocol.Doubles;

namespace GoldBull.Ssh.Protocol.Connection;

/// <summary>
/// Without flow control the peer is held back by this side no longer reading. That must not hold back an answer this
/// side waits for, which lies behind the unread data.
/// </summary>
/// <remarks>Specification: RFC 8308 section 3.3; RFC 4254 sections 4 and 5.4.</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class BackPressureTests
{
	// Unread data beyond this stops the reading; each of the two parts is below it and both are above.
	private const int BUFFER = 10_000;
	private const int PART = 6_000;
	private const string ASKED = "asked@goldbull.test";

	private static readonly TimeSpan s_hang = TimeSpan.FromSeconds(10);

	[Theory]
	[InlineData(true, true)]
	[InlineData(true, false)]
	[InlineData(false, true)]
	[InlineData(false, false)]
	[Trait("Case", "TC-CONN-039")]
	public async Task AnswerBehindUnreadData_IsStillReached(bool global, bool askedFirst)
	{
		await using ConnectionPeer peer = await StartAsync();
		(ISshChannel channel, uint number) = await peer.OpenFromSutAsync(window: 0);
		Task<bool>? asked = null;

		// The request is made before the reading stops, or once it has: either way the answer must be read.
		if (askedFirst)
		{
			asked = await AskAsync(peer, channel, global);
		}

		await peer.SendAsync(ConnectionWire.Data(number, new byte[PART]));
		await peer.SendAsync(ConnectionWire.Data(number, new byte[PART]));
		asked ??= await AskAsync(peer, channel, global);
		await peer.SendAsync(global ? ConnectionWire.RequestSuccess() : ConnectionWire.ChannelSuccess(number));

		Assert.True(await asked.WaitAsync(s_hang, peer.Token));
		await channel.Stream.ReadExactlyAsync(new byte[2 * PART], peer.Token);
	}

	[Fact]
	[Trait("Case", "TC-LIMITS-017")]
	public async Task DataOfTwiceTheBufferBeforeTheAnswer_EndsTheConnection_AndNamesTheLimit()
	{
		await using ConnectionPeer peer = await StartAsync();
		(ISshChannel channel, uint number) = await peer.OpenFromSutAsync(window: 0);
		Task<bool> asked = await AskAsync(peer, channel, global: true);

		// Three parts are within twice the buffer and the fourth is not.
		for (int part = 0; part < 4; part++)
		{
			await peer.SendAsync(ConnectionWire.Data(number, new byte[PART]));
		}

		string description = await peer.ExpectDisconnectAsync(SshDisconnectReason.ProtocolError);
		Assert.Contains(nameof(SshLimits.MaximumBufferedBytes), description, StringComparison.Ordinal);
		await Assert.ThrowsAsync<SshDisconnectedException>(() => asked.WaitAsync(s_hang, peer.Token));
	}

	[Fact]
	[Trait("Case", "TC-CONN-039")]
	public async Task WithNothingAwaited_TheReadingStopsUntilTheDataIsTaken()
	{
		await using ConnectionPeer peer = await StartAsync();
		(ISshChannel channel, uint number) = await peer.OpenFromSutAsync(window: 0);
		await peer.SendAsync(ConnectionWire.Data(number, new byte[PART]));
		await peer.SendAsync(ConnectionWire.Data(number, new byte[PART]));
		await peer.SendAsync(ConnectionWire.GlobalRequest(ASKED, wantReply: true));
		Task<byte[]> reply = peer.ReadAsync();

		// Too short a wait only lets a fault pass.
		await Task.Delay(TimeSpan.FromMilliseconds(200), peer.Token);
		Assert.False(reply.IsCompleted);
		await channel.Stream.ReadExactlyAsync(new byte[2 * PART], peer.Token);

		Assert.Equal(SshMessageNumbers.REQUEST_FAILURE, (await reply)[0]);
	}

	// A key exchange waits for the peer's messages too, and this side's writes wait for it.
	[Fact]
	[Trait("Case", "TC-CONN-039")]
	public async Task KeyExchangeBehindUnreadData_Completes()
	{
		await using ConnectionPeer peer = await StartAsync(transport: new() { MaximumQueuedBytes = 1_000 });
		(ISshChannel channel, uint number) = await peer.OpenFromSutAsync(window: 0);

		// Two parts stop the connection's reading, and what follows fills the transport's queue, which stops its own.
		foreach (int length in new[] { PART, PART, 600, 600 })
		{
			await peer.SendAsync(ConnectionWire.Data(number, new byte[length]));
		}

		Task exchange = peer.Connection.RequestKeyExchangeAsync(peer.Token).AsTask();
		await peer.AnswerKeyExchangeAsync(sutIsServer: false).WaitAsync(s_hang, peer.Token);

		await exchange.WaitAsync(s_hang, peer.Token);
		await channel.Stream.ReadExactlyAsync(new byte[(2 * PART) + 1_200], peer.Token);
	}

	private static Task<ConnectionPeer> StartAsync(SshLimits? transport = null) => ConnectionPeer.StartAsync(
		sutIsServer: false,
		options: new() { Limits = new() { MaximumBufferedBytes = BUFFER } },
		ownExtensions: [new AnnouncingExtension("no-flow-control", "p")],
		peerExtension: ("no-flow-control", "s"),
		limits: transport);

	// Sends a request that wants a reply, and waits until the peer has it.
	private static async Task<Task<bool>> AskAsync(ConnectionPeer peer, ISshChannel channel, bool global)
	{
		SshRequest request = new(ASKED, default, WantReply: true);
		Task<bool> asked = global ? AskGloballyAsync() : channel.SendRequestAsync(request, peer.Token).AsTask();
		await peer.ExpectAsync(global ? SshMessageNumbers.GLOBAL_REQUEST : SshMessageNumbers.CHANNEL_REQUEST);

		return asked;

		async Task<bool> AskGloballyAsync() => (await peer.Connection.SendGlobalRequestAsync(request, peer.Token)).Succeeded;
	}
}
