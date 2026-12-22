// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Protocol.Doubles;

namespace GoldBull.Ssh.Protocol.Connection;

/// <summary>Channel requests and the start rules of a session (RFC 4254 sections 5.4 and 6).</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Trait("Category", "Pending")]
public sealed class SessionRequestTests
{
	private const string KNOWN = "known@goldbull.test";

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-CONN-030")]
	public async Task Request_GetsAReplyOnlyWhenWanted(bool wantReply)
	{
		SshConnectionOptions options = new() { ChannelHandlers = [new AcceptingChannelHandler()], ChannelRequestHandlers = [new DelegateChannelRequestHandler(KNOWN)] };
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync(options: options);
		uint number = await peer.OpenFromPeerAsync();

		await peer.SendAsync(ConnectionWire.Request(number, KNOWN, wantReply));

		if (wantReply)
		{
			await peer.ExpectAsync(SshMessageNumbers.CHANNEL_SUCCESS, ConnectionPeer.PEER_CHANNEL);
		}

		await peer.ExpectSilenceAsync();
	}

	[Fact]
	[Trait("Case", "TC-CONN-031")]
	public async Task UnknownRequest_Fails_AndTheChannelStays()
	{
		AcceptingChannelHandler handler = new();
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync(options: new() { ChannelHandlers = [handler] });
		uint number = await peer.OpenFromPeerAsync();
		ISshChannel channel = await handler.NextAsync(peer.Token);

		await peer.SendAsync(ConnectionWire.Request(number, "made-up@example.com", wantReply: true));

		await peer.ExpectAsync(SshMessageNumbers.CHANNEL_FAILURE, ConnectionPeer.PEER_CHANNEL);
		await peer.SendAsync(ConnectionWire.Data(number, "x"u8));
		await channel.Stream.ReadExactlyAsync(new byte[1], peer.Token);
	}

	[Fact]
	[Trait("Case", "TC-CONN-032")]
	public async Task Replies_KeepOrderPerChannel_AndASlowChannelDoesNotBlockTheOther()
	{
		const string SLOW = "slow@goldbull.test";
		TaskCompletionSource<bool> slow = new(TaskCreationOptions.RunContinuationsAsynchronously);
		SshConnectionOptions options = new()
		{
			ChannelHandlers = [new AcceptingChannelHandler()],
			ChannelRequestHandlers = [new DelegateChannelRequestHandler(SLOW, () => slow.Task), new DelegateChannelRequestHandler(KNOWN)],
		};
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync(options: options);
		uint held = await peer.OpenFromPeerAsync(peerChannel: 1);
		uint free = await peer.OpenFromPeerAsync(peerChannel: 2);

		await peer.SendAsync(ConnectionWire.Request(held, SLOW, wantReply: true));
		await peer.SendAsync(ConnectionWire.Request(free, KNOWN, wantReply: true));
		await peer.SendAsync(ConnectionWire.Request(held, KNOWN, wantReply: true));
		await peer.SendAsync(ConnectionWire.Request(free, "unknown@goldbull.test", wantReply: true));

		await peer.ExpectAsync(SshMessageNumbers.CHANNEL_SUCCESS, 2);
		await peer.ExpectAsync(SshMessageNumbers.CHANNEL_FAILURE, 2);
		slow.SetResult(false);
		await peer.ExpectAsync(SshMessageNumbers.CHANNEL_FAILURE, 1);
		await peer.ExpectAsync(SshMessageNumbers.CHANNEL_SUCCESS, 1);
	}

	[Theory]
	[InlineData(SshSessionRequestNames.SHELL)]
	[InlineData(SshSessionRequestNames.EXEC)]
	[InlineData(SshSessionRequestNames.SUBSYSTEM)]
	[Trait("Case", "TC-SESSREQ-003")]
	public async Task SecondStart_Fails(string second)
	{
		DelegateChannelRequestHandler shell = new(SshSessionRequestNames.SHELL);
		DelegateChannelRequestHandler exec = new(SshSessionRequestNames.EXEC);
		SshConnectionOptions options = new()
		{
			ChannelHandlers = [new AcceptingChannelHandler()],
			ChannelRequestHandlers = [shell, exec],
			Subsystems = [new EchoSubsystem(KNOWN)],
		};
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync(options: options);
		uint number = await peer.OpenFromPeerAsync();
		await peer.SendAsync(ConnectionWire.Request(number, SshSessionRequestNames.SHELL, wantReply: true));
		await peer.ExpectAsync(SshMessageNumbers.CHANNEL_SUCCESS, ConnectionPeer.PEER_CHANNEL);
		byte[] data = second == SshSessionRequestNames.SHELL ? [] : ConnectionWire.Text(second == SshSessionRequestNames.EXEC ? "uname" : KNOWN);

		await peer.SendAsync(ConnectionWire.Request(number, second, wantReply: true, data));

		await peer.ExpectAsync(SshMessageNumbers.CHANNEL_FAILURE, ConnectionPeer.PEER_CHANNEL);
		Assert.Equal(1, shell.Calls);
		Assert.Equal(0, exec.Calls);
	}

	[Fact]
	[Trait("Case", "TC-SESSREQ-004")]
	public async Task Client_RefusesSessionsOfTheServer()
	{
		string[] names = [SshSessionRequestNames.SHELL, SshSessionRequestNames.EXEC, SshSessionRequestNames.SUBSYSTEM, SshSessionRequestNames.PSEUDO_TERMINAL];
		DelegateChannelRequestHandler[] handlers = [.. names.Select(static name => new DelegateChannelRequestHandler(name))];
		SshConnectionOptions options = new() { ChannelHandlers = [new AcceptingChannelHandler()], ChannelRequestHandlers = handlers };
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync(sutIsServer: false, options: options);

		await peer.SendAsync(ConnectionWire.Open(SshChannelTypes.SESSION, 8, ConnectionPeer.WINDOW, ConnectionPeer.PACKET));
		await peer.ExpectAsync(SshMessageNumbers.CHANNEL_OPEN_FAILURE, 8);
		(_, uint number) = await peer.OpenFromSutAsync();

		foreach (string name in names)
		{
			await peer.SendAsync(ConnectionWire.Request(number, name, wantReply: true));
			await peer.ExpectAsync(SshMessageNumbers.CHANNEL_FAILURE, ConnectionPeer.PEER_CHANNEL);
		}

		Assert.All(handlers, static handler => Assert.Equal(0, handler.Calls));
	}

	[Fact]
	[Trait("Case", "TC-SESSREQ-005")]
	public async Task EnvironmentAfterTheStart_Fails()
	{
		DelegateChannelRequestHandler environment = new(SshSessionRequestNames.ENVIRONMENT);
		SshConnectionOptions options = new()
		{
			ChannelHandlers = [new AcceptingChannelHandler()],
			ChannelRequestHandlers = [new DelegateChannelRequestHandler(SshSessionRequestNames.SHELL), environment],
		};
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync(options: options);
		uint number = await peer.OpenFromPeerAsync();
		await peer.SendAsync(ConnectionWire.Request(number, SshSessionRequestNames.SHELL, wantReply: true));
		await peer.ExpectAsync(SshMessageNumbers.CHANNEL_SUCCESS, ConnectionPeer.PEER_CHANNEL);

		byte[] data = new PeerDataWriter().WriteString("LANG").WriteString("C").ToArray();
		await peer.SendAsync(ConnectionWire.Request(number, SshSessionRequestNames.ENVIRONMENT, wantReply: true, data));

		await peer.ExpectAsync(SshMessageNumbers.CHANNEL_FAILURE, ConnectionPeer.PEER_CHANNEL);
		Assert.Equal(0, environment.Calls);
	}
}
