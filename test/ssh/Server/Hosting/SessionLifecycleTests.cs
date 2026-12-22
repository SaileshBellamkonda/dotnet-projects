// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;

using GoldBull.Ssh.Server.Doubles;

namespace GoldBull.Ssh.Server.Hosting;

[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Trait("Category", "Pending")]
public sealed class SessionLifecycleTests : IDisposable
{
	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public SessionLifecycleTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(20));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	[Fact]
	[Trait("Case", "TC-SERVER-004")]
	public async Task Stop_ActiveSession_DrainsThenDisconnectsByApplication()
	{
		await using ServerHost host = await ServerHost.StartAsync(Token);
		await using ClientPeer client = await ClientPeer.LoginAsync(host.Listener.Connect(), Token);
		await using ISshChannel channel = await client.StartCommandAsync(TestCommands.WAIT, Token);
		using CancellationTokenSource drain = new();

		Task stop = host.StopServicesAsync(drain.Token);
		await host.Listener.Disposed.WaitAsync(Token);
		await client.Connection.SendGlobalRequestAsync(new SshRequest("ping@tests.invalid", default, WantReply: true), Token);
		Assert.False(stop.IsCompleted);

		await drain.CancelAsync();
		await stop.WaitAsync(Token);
		await client.Connection.Closed.WaitAsync(Token);

		SshDisconnectedException ended = await Assert.ThrowsAsync<SshDisconnectedException>(
			async () => await client.Connection.OpenChannelAsync("session", cancellationToken: Token));
		Assert.Equal(SshDisconnectReason.ByApplication, ended.Disconnect?.Reason);
		await Assert.Single(host.Commands.Started).Disposed.WaitAsync(Token);
	}

	[Fact]
	[Trait("Case", "TC-SERVER-020")]
	public async Task Connection_PastTheDefaultLimits_RefusesTheChannelAndEndsOnTheRequest()
	{
		PendingRequest pending = new();
		await using ServerHost host = await ServerHost.StartAsync(Token, configure: builder =>
			builder.ConfigureChannels(channels => channels.AddGlobalRequestHandler(ServerHost.OWNER, pending)));
		SshLimits generous = new() { MaximumChannels = 200, MaximumPendingGlobalRequests = 200 };
		await using ClientPeer client = await ClientPeer.LoginAsync(host.Listener.Connect(), Token, limits: generous);
		List<ISshChannel> open = [];

		for (int i = 0; i < 100; i++)
		{
			open.Add(await client.Connection.OpenChannelAsync("session", cancellationToken: Token));
		}

		SshChannelOpenException refused = await Assert.ThrowsAsync<SshChannelOpenException>(
			async () => await client.Connection.OpenChannelAsync("session", cancellationToken: Token));
		Assert.Equal(SshChannelOpenFailureReason.ResourceShortage, refused.FailureReason);

		Task<SshRequestReply>[] requests =
		[
			.. Enumerable.Range(0, 65).Select(_ => client.Connection.SendGlobalRequestAsync(new SshRequest(pending.RequestName, default, WantReply: true), Token).AsTask()),
		];
		await client.Connection.Closed.WaitAsync(Token);

		SshDisconnectedException ended = await Assert.ThrowsAsync<SshDisconnectedException>(() => requests[^1]);
		Assert.Equal(SshDisconnectReason.ProtocolError, ended.Disconnect?.Reason);
	}

	[Fact]
	[Trait("Case", "TC-SERVER-029")]
	public async Task Connections_TwoUsers_AreListedAndOneIsDisconnected()
	{
		ManualTimeProvider time = new();
		await using ServerHost host = await ServerHost.StartAsync(Token, timeProvider: time);
		IPEndPoint first = new(IPAddress.Parse("192.0.2.1"), 50001);
		IPEndPoint second = new(IPAddress.Parse("192.0.2.2"), 50002);
		await using ClientPeer alice = await ClientPeer.LoginAsync(host.Listener.Connect(first), Token, user: "alice");
		await using ClientPeer bob = await ClientPeer.LoginAsync(host.Listener.Connect(second), Token, user: "bob");
		await using ISshChannel channel = await alice.StartCommandAsync(TestCommands.WAIT, Token);

		IReadOnlyList<SshServerConnectionInfo> listed = host.Connections.List();

		Assert.Equal(2, listed.Count);
		SshServerConnectionInfo ofAlice = Assert.Single(listed, entry => entry.User?.UserName == "alice");
		SshServerConnectionInfo ofBob = Assert.Single(listed, entry => entry.User?.UserName == "bob");
		Assert.NotEqual(ofAlice.ConnectionId, ofBob.ConnectionId);
		Assert.Equal(first, ofAlice.RemoteEndPoint);
		Assert.Equal(second, ofBob.RemoteEndPoint);
		Assert.Equal(time.GetUtcNow(), ofAlice.Started);
		Assert.Equal("session", Assert.Single(ofAlice.Channels));
		Assert.Empty(ofBob.Channels);

		Assert.True(await host.Connections.DisconnectAsync(ofAlice.ConnectionId, cancellationToken: Token));
		await alice.Connection.Closed.WaitAsync(Token);

		SshDisconnectedException ended = await Assert.ThrowsAsync<SshDisconnectedException>(
			async () => await alice.Connection.OpenChannelAsync("session", cancellationToken: Token));
		Assert.Equal(SshDisconnectReason.ByApplication, ended.Disconnect?.Reason);
		Assert.Equal(ofBob.ConnectionId, Assert.Single(host.Connections.List()).ConnectionId);
		Assert.Equal("still", await bob.RunAsync("still", Token));
		Assert.False(await host.Connections.DisconnectAsync("no-such-connection", cancellationToken: Token));
	}

	private sealed class PendingRequest : ISshGlobalRequestHandler
	{
		public string RequestName => "pending@tests.invalid";

		public async ValueTask<SshRequestReply> HandleAsync(ISshConnection connection, SshRequest request, CancellationToken cancellationToken = default)
		{
			await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);

			return new SshRequestReply(Succeeded: false, Data: default);
		}
	}
}
