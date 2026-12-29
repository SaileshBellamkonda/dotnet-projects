// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Protocol.Doubles;

namespace GoldBull.Ssh.Protocol.Connection;

/// <summary>Serving the peer's requests: what bounds them, what is refused and what arrives around a close.</summary>
/// <remarks>Specification: RFC 4254 sections 4, 5.4 and 6; RFC 8308 section 3.4.</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RequestServingTests
{
	private const string KNOWN = "known@goldbull.test";

	// A handler that wants no reply runs on a task too: the pending bound is what counts them.
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-CONN-003")]
	public async Task GlobalHandlersRunning_AreBoundedByThePendingLimit(bool wantReply)
	{
		DelegateGlobalRequestHandler held = new(KNOWN, static _ => new TaskCompletionSource<SshRequestReply>().Task);
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync(
			options: new() { GlobalRequestHandlers = [held], Limits = new() { MaximumPendingGlobalRequests = 2 } });

		await peer.SendTogetherAsync(
			ConnectionWire.GlobalRequest(KNOWN, wantReply),
			ConnectionWire.GlobalRequest(KNOWN, wantReply),
			ConnectionWire.GlobalRequest(KNOWN, wantReply));

		await peer.ExpectDisconnectAsync(SshDisconnectReason.ProtocolError);
	}

	[Fact]
	[Trait("Case", "TC-CONN-032")]
	public async Task SubsystemThatIgnoresItsToken_DoesNotHoldUpWhatFollowsTheClose()
	{
		DelegateChannelRequestHandler signal = new(SshSessionRequestNames.SIGNAL);
		SshConnectionOptions options = new()
		{
			ChannelHandlers = [new AcceptingChannelHandler()],
			ChannelRequestHandlers = [signal],
			Subsystems = [new DeafSubsystem(KNOWN)],
		};
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync(options: options);
		uint number = await peer.OpenFromPeerAsync();

		await peer.SendTogetherAsync(
			ConnectionWire.Request(number, SshSessionRequestNames.SUBSYSTEM, wantReply: true, ConnectionWire.Text(KNOWN)),
			ConnectionWire.Request(number, SshSessionRequestNames.SIGNAL, wantReply: false, ConnectionWire.Text(SshSignalNames.KILL)),
			ConnectionWire.Close(number));
		await peer.ExpectAsync(SshMessageNumbers.CHANNEL_CLOSE, ConnectionPeer.PEER_CHANNEL);

		while (signal.Calls == 0)
		{
			await Task.Delay(10, peer.Token);
		}
	}

	[Fact]
	[Trait("Case", "TC-CONN-030")]
	public async Task PlugInThatThrowsOutsideItsCall_FailsThatRequest_AndTheNextIsServed()
	{
		AcceptingChannelHandler handler = new(options: new() { RequestHandlers = [new FickleHandler(KNOWN)] });
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync(options: new() { ChannelHandlers = [handler] });
		uint number = await peer.OpenFromPeerAsync();

		await peer.SendAsync(ConnectionWire.Request(number, KNOWN, wantReply: true));
		await peer.ExpectAsync(SshMessageNumbers.CHANNEL_FAILURE, ConnectionPeer.PEER_CHANNEL);
		await peer.SendAsync(ConnectionWire.Request(number, KNOWN, wantReply: true));

		await peer.ExpectAsync(SshMessageNumbers.CHANNEL_SUCCESS, ConnectionPeer.PEER_CHANNEL);
	}

	// What a handler registers on its token runs when the channel ends, and must not run under the connection's lock.
	[Theory]
	[InlineData("the peer closes")]
	[InlineData("this side closes")]
	[InlineData("the connection ends")]
	[Trait("Case", "TC-CONN-037")]
	public async Task CallbackThatBlocksOnAHandlersToken_DoesNotHoldUpTheConnection(string ending)
	{
		using ManualResetEventSlim release = new();
		BlockingCancellationHandler blocking = new(KNOWN, release);
		AcceptingChannelHandler handler = new(options: new() { RequestHandlers = [blocking] });
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync(options: new() { ChannelHandlers = [handler] });
		uint number = await peer.OpenFromPeerAsync();
		ISshChannel channel = await handler.NextAsync(peer.Token);
		await peer.SendAsync(ConnectionWire.Request(number, KNOWN, wantReply: true));
		await peer.ExpectAsync(SshMessageNumbers.CHANNEL_SUCCESS, ConnectionPeer.PEER_CHANNEL);

		try
		{
			Task ended = Task.Run(
				async () =>
				{
					if (ending == "the peer closes")
					{
						await peer.SendAsync(ConnectionWire.Close(number));
						await peer.ExpectAsync(SshMessageNumbers.CHANNEL_CLOSE, ConnectionPeer.PEER_CHANNEL);
						await peer.ExpectSilenceAsync();
					}
					else if (ending == "this side closes")
					{
						await channel.DisposeAsync();
						await peer.ExpectAsync(SshMessageNumbers.CHANNEL_CLOSE, ConnectionPeer.PEER_CHANNEL);
						await peer.ExpectSilenceAsync();
					}
					else
					{
						await peer.Connection.DisconnectAsync(cancellationToken: peer.Token);
						await peer.ExpectDisconnectAsync(SshDisconnectReason.ByApplication);
					}
				},
				peer.Token);

			await ended.WaitAsync(TimeSpan.FromSeconds(10), peer.Token);
			Assert.True(blocking.Entered.Wait(TimeSpan.FromSeconds(10), peer.Token));
		}
		finally
		{
			release.Set();
		}
	}

	[Fact]
	[Trait("Case", "TC-CONN-003")]
	public async Task GlobalRequestsOverThePendingLimit_Disconnect()
	{
		SshConnectionOptions options = new()
		{
			GlobalRequestHandlers = [new DelegateGlobalRequestHandler(KNOWN, static _ => new TaskCompletionSource<SshRequestReply>().Task)],
			Limits = new() { MaximumPendingGlobalRequests = 2 },
		};
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync(options: options);

		await peer.SendTogetherAsync(
			ConnectionWire.GlobalRequest(KNOWN, wantReply: true),
			ConnectionWire.GlobalRequest("unknown@goldbull.test", wantReply: true),
			ConnectionWire.GlobalRequest(KNOWN, wantReply: true));

		await peer.ExpectDisconnectAsync(SshDisconnectReason.ProtocolError);
	}

	[Fact]
	[Trait("Case", "TC-CONN-001")]
	public async Task GlobalRequestThatWantsNoReply_ReachesItsHandler()
	{
		TaskCompletionSource<byte[]> received = new(TaskCreationOptions.RunContinuationsAsynchronously);
		SshConnectionOptions options = new()
		{
			GlobalRequestHandlers =
			[
				new DelegateGlobalRequestHandler(KNOWN, request =>
				{
					received.SetResult(request.Data.ToArray());

					return Task.FromResult(new SshRequestReply(true, default));
				}),
			],
		};
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync(options: options);

		await peer.SendAsync(ConnectionWire.GlobalRequest(KNOWN, wantReply: false, "data"u8));

		Assert.Equal("data"u8.ToArray(), await received.Task.WaitAsync(peer.Token));
		await peer.ExpectSilenceAsync();
	}

	[Fact]
	[Trait("Case", "TC-CONN-001")]
	public async Task ReplyDataThatNoPacketCarries_IsAFailure()
	{
		SshConnectionOptions options = new()
		{
			GlobalRequestHandlers = [new DelegateGlobalRequestHandler(KNOWN, static _ => Task.FromResult(new SshRequestReply(true, new byte[1024 * 1024])))],
		};
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync(options: options);

		await peer.SendAsync(ConnectionWire.GlobalRequest(KNOWN, wantReply: true));

		await peer.ExpectAsync(SshMessageNumbers.REQUEST_FAILURE);
	}

	[Fact]
	[Trait("Case", "TC-CONN-032")]
	public async Task RequestsPiledUpOnOneChannel_Disconnect()
	{
		SshConnectionOptions options = new()
		{
			ChannelHandlers = [new AcceptingChannelHandler()],
			ChannelRequestHandlers = [new DelegateChannelRequestHandler(KNOWN, static () => new TaskCompletionSource<bool>().Task)],
		};
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync(options: options);
		uint number = await peer.OpenFromPeerAsync();

		// One is being served, and more than may wait behind it follow.
		await peer.SendTogetherAsync([.. Enumerable.Repeat(ConnectionWire.Request(number, KNOWN, wantReply: true), 140)]);

		await peer.ExpectDisconnectAsync(SshDisconnectReason.ProtocolError);
	}

	[Fact]
	[Trait("Case", "TC-SESSION-026")]
	public async Task SignalSentRightBeforeTheClose_IsDelivered()
	{
		DelegateChannelRequestHandler signal = new(SshSessionRequestNames.SIGNAL);
		AcceptingChannelHandler handler = new();
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync(options: new() { ChannelHandlers = [handler], ChannelRequestHandlers = [signal] });
		uint number = await peer.OpenFromPeerAsync();
		ISshChannel channel = await handler.NextAsync(peer.Token);

		await peer.SendTogetherAsync(
			ConnectionWire.Request(number, SshSessionRequestNames.SIGNAL, wantReply: false, ConnectionWire.Text(SshSignalNames.KILL)),
			ConnectionWire.Close(number));
		await peer.ExpectAsync(SshMessageNumbers.CHANNEL_CLOSE, ConnectionPeer.PEER_CHANNEL);
		await channel.Closed.WaitAsync(peer.Token);

		while (signal.Calls == 0)
		{
			await Task.Delay(10, peer.Token);
		}
	}

	[Theory]
	[InlineData(SshSessionRequestNames.SIGNAL, "NOPE")]
	[InlineData(SshSessionRequestNames.EXEC, "true\0false")]
	[InlineData(SshSessionRequestNames.ENVIRONMENT, "A=B")]
	[Trait("Case", "TC-SESSION-027")]
	public async Task RequestThatBreaksARuleOfItsData_FailsWithoutAHandler(string name, string text)
	{
		DelegateChannelRequestHandler handler = new(name);
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync(options: new() { ChannelHandlers = [new AcceptingChannelHandler()], ChannelRequestHandlers = [handler] });
		uint number = await peer.OpenFromPeerAsync();
		PeerDataWriter data = new PeerDataWriter().WriteString(text);

		if (name == SshSessionRequestNames.ENVIRONMENT)
		{
			data.WriteString("value");
		}

		await peer.SendAsync(ConnectionWire.Request(number, name, wantReply: true, data.ToArray()));

		await peer.ExpectAsync(SshMessageNumbers.CHANNEL_FAILURE, ConnectionPeer.PEER_CHANNEL);
		Assert.Equal(0, handler.Calls);
	}

	[Fact]
	[Trait("Case", "TC-SESSION-008")]
	public async Task HandlerThatThrows_FailsItsRequestOnly()
	{
		SshConnectionOptions options = new()
		{
			ChannelHandlers = [new AcceptingChannelHandler()],
			ChannelRequestHandlers = [new DelegateChannelRequestHandler(SshSessionRequestNames.SHELL, static () => throw new InvalidOperationException("no shell"))],
		};
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync(options: options);
		uint number = await peer.OpenFromPeerAsync();

		await peer.SendAsync(ConnectionWire.Request(number, SshSessionRequestNames.SHELL, wantReply: true));

		await peer.ExpectAsync(SshMessageNumbers.CHANNEL_FAILURE, ConnectionPeer.PEER_CHANNEL);
		await peer.ExpectSilenceAsync();
	}

	[Fact]
	[Trait("Case", "TC-SESSREQ-002")]
	public async Task SubsystemThatDoesNotAccept_FailsTheRequest_AndLeavesTheChannel()
	{
		ConcurrentQueue<ISshSubsystemRequest> requests = new();
		AcceptingChannelHandler handler = new();
		SshConnectionOptions options = new() { ChannelHandlers = [handler], Subsystems = [new DecliningSubsystem(KNOWN, requests)] };
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync(options: options);
		uint number = await peer.OpenFromPeerAsync();

		await peer.SendAsync(ConnectionWire.Request(number, SshSessionRequestNames.SUBSYSTEM, wantReply: true, ConnectionWire.Text(KNOWN)));

		await peer.ExpectAsync(SshMessageNumbers.CHANNEL_FAILURE, ConnectionPeer.PEER_CHANNEL);
		await peer.ExpectSilenceAsync();
		Assert.True(requests.TryDequeue(out ISshSubsystemRequest? request));
		await Assert.ThrowsAsync<InvalidOperationException>(() => request.AcceptAsync(peer.Token).AsTask());
	}

	[Fact]
	[Trait("Case", "TC-CONN-038")]
	public async Task Elevation_IsReportedWhenTheExtensionArrivesAfterTheStart()
	{
		await using PeerSession session = new();
		await using SshTransport transport = await session.ConnectServerAsync(init: PeerKexInit.With("ext-info-c"));
		await using SshConnection connection = SshConnection.Start(transport, new SshConnectionOptions { ElevationPerformed = false });

		await session.SendAsync(ConnectionWire.ExtensionInfo("elevation", "y"));

		byte[] payload = await session.ReadAsync();

		while (payload[0] == SshMessageNumbers.EXT_INFO)
		{
			payload = await session.ReadAsync();
		}

		PeerDataReader report = new(payload);
		Assert.Equal(SshMessageNumbers.GLOBAL_REQUEST, report.ReadByte());
		Assert.Equal("elevation", report.ReadText());
		Assert.False(report.ReadBoolean());
		Assert.False(report.ReadBoolean());
	}

	[Fact]
	[Trait("Case", "TC-CONN-038")]
	public async Task Elevation_IsNotReportedToAClientWithOtherExtensionsOnly()
	{
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync(
			options: new() { ElevationPerformed = true },
			peerExtension: ("other@goldbull.test", "1"));

		// The extension information is in by the time the answer to this comes.
		await peer.ExpectSilenceAsync();
		await peer.ExpectSilenceAsync();
	}

	[Fact]
	[Trait("Case", "TC-CONN-003")]
	public async Task DataOfRequestsThatWait_IsBounded()
	{
		SshConnectionOptions options = new()
		{
			GlobalRequestHandlers = [new DelegateGlobalRequestHandler(KNOWN, static _ => new TaskCompletionSource<SshRequestReply>().Task)],
		};
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync(options: options);

		// Fewer than may wait by number, and more than a mebibyte of data between them.
		for (int index = 0; index < 33; index++)
		{
			await peer.SendAsync(ConnectionWire.GlobalRequest(KNOWN, wantReply: true, new byte[32 * 1024]));
		}

		await peer.ExpectDisconnectAsync(SshDisconnectReason.ProtocolError);
	}

	[Fact]
	[Trait("Case", "TC-SESSION-024")]
	public async Task EnvironmentVariables_HaveACeilingOnEveryChannel()
	{
		const int CEILING = 256;
		DelegateChannelRequestHandler handler = new(SshSessionRequestNames.ENVIRONMENT);
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync(options: new() { ChannelHandlers = [new AcceptingChannelHandler()], ChannelRequestHandlers = [handler] });
		uint number = await peer.OpenFromPeerAsync();
		byte[] data = new PeerDataWriter().WriteString("A").WriteString("b").ToArray();

		for (int index = 0; index <= CEILING; index++)
		{
			await peer.SendAsync(ConnectionWire.Request(number, SshSessionRequestNames.ENVIRONMENT, wantReply: true, data));
			await peer.ExpectAsync(index < CEILING ? SshMessageNumbers.CHANNEL_SUCCESS : SshMessageNumbers.CHANNEL_FAILURE, ConnectionPeer.PEER_CHANNEL);
		}

		Assert.Equal(CEILING, handler.Calls);
	}

	// Never accepts, never returns, and does not look at its token.
	private sealed class DeafSubsystem(string name) : ISshSubsystem
	{
		public string Name => name;

		public ValueTask RunAsync(ISshSubsystemRequest request, CancellationToken cancellationToken = default) =>
			new(new TaskCompletionSource().Task);
	}

	// Its name fails to be read the second time, which is when the serving of a request looks for it.
	private sealed class FickleHandler(string name) : ISshChannelRequestHandler
	{
		private int _reads;

		public string ChannelType => SshChannelTypes.SESSION;

		public string RequestName => Interlocked.Increment(ref _reads) == 2 ? throw new InvalidOperationException("no name") : name;

		public ValueTask<bool> HandleAsync(ISshChannel channel, SshRequest request, CancellationToken cancellationToken = default) => new(true);
	}

	private sealed class BlockingCancellationHandler(string name, ManualResetEventSlim release) : ISshChannelRequestHandler
	{
		public string ChannelType => SshChannelTypes.SESSION;

		public string RequestName => name;

		public ManualResetEventSlim Entered { get; } = new();

		public ValueTask<bool> HandleAsync(ISshChannel channel, SshRequest request, CancellationToken cancellationToken = default)
		{
			cancellationToken.Register(() =>
			{
				Entered.Set();
				release.Wait(TimeSpan.FromSeconds(30));
			});

			return new ValueTask<bool>(true);
		}
	}

	private sealed class DecliningSubsystem(string name, ConcurrentQueue<ISshSubsystemRequest> requests) : ISshSubsystem
	{
		public string Name => name;

		public ValueTask RunAsync(ISshSubsystemRequest request, CancellationToken cancellationToken = default)
		{
			requests.Enqueue(request);

			return ValueTask.CompletedTask;
		}
	}
}
