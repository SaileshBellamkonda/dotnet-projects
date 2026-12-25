// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Protocol.Doubles;
using GoldBull.Ssh.TestKit.Logging;

using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Protocol.Connection;

/// <summary>Telling a request handler that its request has been answered.</summary>
/// <remarks>Specification: RFC 4254 sections 5.3 and 5.4.</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ReplyNotificationTests
{
	private const string KNOWN = "known@goldbull.test";

	// The handler closes the channel when it is told: the close follows the answer, never takes its place.
	[Theory]
	[InlineData(true, true)]
	[InlineData(true, false)]
	[InlineData(false, true)]
	[InlineData(false, false)]
	[Trait("Case", "TC-CONN-030")]
	public async Task Replied_FollowsTheReply_WithTheResult(bool wantReply, bool result)
	{
		NotedHandler handler = new(() => Task.FromResult(result), static channel => _ = channel.DisposeAsync().AsTask());
		await using ConnectionPeer peer = await StartAsync(handler);
		uint number = await peer.OpenFromPeerAsync();

		await peer.SendAsync(ConnectionWire.Request(number, KNOWN, wantReply));

		if (wantReply)
		{
			await peer.ExpectAsync(result ? SshMessageNumbers.CHANNEL_SUCCESS : SshMessageNumbers.CHANNEL_FAILURE, ConnectionPeer.PEER_CHANNEL);
		}

		await peer.ExpectAsync(SshMessageNumbers.CHANNEL_CLOSE, ConnectionPeer.PEER_CHANNEL);
		Assert.Equal([result], handler.Told);
	}

	[Fact]
	[Trait("Case", "TC-CONN-030")]
	public async Task Replied_AfterAHandlerThatThrows_SaysItFailed()
	{
		NotedHandler handler = new(static () => throw new InvalidOperationException("no"), static channel => _ = channel.DisposeAsync().AsTask());
		await using ConnectionPeer peer = await StartAsync(handler);
		uint number = await peer.OpenFromPeerAsync();

		await peer.SendAsync(ConnectionWire.Request(number, KNOWN, wantReply: true));

		await peer.ExpectAsync(SshMessageNumbers.CHANNEL_FAILURE, ConnectionPeer.PEER_CHANNEL);
		await peer.ExpectAsync(SshMessageNumbers.CHANNEL_CLOSE, ConnectionPeer.PEER_CHANNEL);
		Assert.Equal([false], handler.Told);
	}

	// The second start of a channel is refused by the rules of a session, without the handler.
	[Fact]
	[Trait("Case", "TC-CONN-030")]
	public async Task Replied_IsForHandledRequestsOnly()
	{
		NotedHandler handler = new(static () => Task.FromResult(true), static _ => { }, SshSessionRequestNames.SHELL);
		await using ConnectionPeer peer = await StartAsync(handler);
		uint number = await peer.OpenFromPeerAsync();

		await peer.SendAsync(ConnectionWire.Request(number, SshSessionRequestNames.SHELL, wantReply: true));
		await peer.ExpectAsync(SshMessageNumbers.CHANNEL_SUCCESS, ConnectionPeer.PEER_CHANNEL);
		await peer.SendAsync(ConnectionWire.Request(number, SshSessionRequestNames.SHELL, wantReply: true));
		await peer.ExpectAsync(SshMessageNumbers.CHANNEL_FAILURE, ConnectionPeer.PEER_CHANNEL);
		await handler.ToldAsync(peer.Token);
		await peer.ExpectSilenceAsync();

		Assert.Equal([true], handler.Told);
	}

	// Four times the limit in requests: each call is counted off again, whether it returns or throws. A call is counted
	// off a moment after it has run, so the limit leaves room for some that are about to be.
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-CONN-030")]
	public async Task Replied_IsCountedOffAndItsFailureLogged(bool throws)
	{
		using SemaphoreSlim told = new(0);
		RecordingLogger log = new();
		NotedHandler handler = new(static () => Task.FromResult(true), _ =>
		{
			told.Release();

			if (throws)
			{
				throw new InvalidOperationException("after-the-reply");
			}
		});
		await using ConnectionPeer peer = await StartAsync(handler, new() { MaximumPendingChannelRequests = 10 }, log);
		uint number = await peer.OpenFromPeerAsync();

		for (int i = 0; i < 40; i++)
		{
			await peer.SendAsync(ConnectionWire.Request(number, KNOWN, wantReply: true));
			await peer.ExpectAsync(SshMessageNumbers.CHANNEL_SUCCESS, ConnectionPeer.PEER_CHANNEL);
			Assert.True(await told.WaitAsync(TimeSpan.FromSeconds(10), peer.Token));

			// The first failure takes a while to reach the log, much longer than a request takes here.
			while (throws && log.Text.Split("System.InvalidOperationException").Length <= i + 1)
			{
				await Task.Delay(1, peer.Token);
			}
		}

		// The failure is named by its type: its message is whatever the handler put there.
		Assert.DoesNotContain("after-the-reply", log.Text, StringComparison.Ordinal);
	}

	[Fact]
	[Trait("Case", "TC-CONN-032")]
	public async Task Replied_ThatDoesNotReturn_HoldsUpNeitherTheNextRequestNorTheConnection()
	{
		using ManualResetEventSlim release = new();
		NotedHandler handler = new(static () => Task.FromResult(true), _ => release.Wait(TimeSpan.FromSeconds(30)));

		try
		{
			await using ConnectionPeer peer = await StartAsync(handler);
			uint number = await peer.OpenFromPeerAsync();

			await peer.SendAsync(ConnectionWire.Request(number, KNOWN, wantReply: true));
			await peer.ExpectAsync(SshMessageNumbers.CHANNEL_SUCCESS, ConnectionPeer.PEER_CHANNEL);
			await peer.SendAsync(ConnectionWire.Request(number, KNOWN, wantReply: true));
			await peer.ExpectAsync(SshMessageNumbers.CHANNEL_SUCCESS, ConnectionPeer.PEER_CHANNEL);
			await peer.ExpectSilenceAsync();
		}
		finally
		{
			release.Set();
		}
	}

	// Calls that do not return are bounded as the requests that wait are.
	[Fact]
	[Trait("Case", "TC-CONN-032")]
	public async Task Replied_CallsThatDoNotReturn_CountAsUnansweredRequests()
	{
		using ManualResetEventSlim release = new();
		NotedHandler handler = new(static () => Task.FromResult(true), _ => release.Wait(TimeSpan.FromSeconds(30)));

		try
		{
			await using ConnectionPeer peer = await StartAsync(handler, new() { MaximumPendingChannelRequests = 2 });
			uint number = await peer.OpenFromPeerAsync();

			for (int i = 0; i < 2; i++)
			{
				await peer.SendAsync(ConnectionWire.Request(number, KNOWN, wantReply: true));
				await peer.ExpectAsync(SshMessageNumbers.CHANNEL_SUCCESS, ConnectionPeer.PEER_CHANNEL);
			}

			await peer.SendAsync(ConnectionWire.Request(number, KNOWN, wantReply: true));

			await peer.ExpectDisconnectAsync(SshDisconnectReason.ProtocolError);
		}
		finally
		{
			release.Set();
		}
	}

	private static Task<ConnectionPeer> StartAsync(ISshChannelRequestHandler handler, SshLimits? limits = null, ILogger? log = null) => ConnectionPeer.StartAsync(
		options: new()
		{
			ChannelHandlers = [new AcceptingChannelHandler()],
			ChannelRequestHandlers = [handler],
			Limits = limits ?? new(),
		},
		log: log);

	private sealed class NotedHandler(Func<Task<bool>> handle, Action<ISshChannel> replied, string name = KNOWN) : ISshChannelRequestReplyHandler
	{
		private readonly TaskCompletionSource _first = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public ConcurrentQueue<bool> Told { get; } = new();

		public string ChannelType => SshChannelTypes.SESSION;

		public string RequestName => name;

		public Task ToldAsync(CancellationToken cancellationToken) => _first.Task.WaitAsync(cancellationToken);

		public async ValueTask<bool> HandleAsync(ISshChannel channel, SshRequest request, CancellationToken cancellationToken = default) =>
			await handle();

		public void Replied(ISshChannel channel, SshRequest request, bool succeeded)
		{
			Told.Enqueue(succeeded);
			_first.TrySetResult();
			replied(channel);
		}
	}
}
