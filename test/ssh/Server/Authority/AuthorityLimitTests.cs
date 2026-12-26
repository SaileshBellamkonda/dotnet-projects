// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Net;

using GoldBull.Ssh.Protocol.Connection;
using GoldBull.Ssh.Server.Doubles;
using GoldBull.Ssh.Server.Hosting;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Server.Authority;

/// <summary>
/// What an authority holds is bounded, and a session moves only from a connection that is gone, without being lost where
/// the move fails.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AuthorityLimitTests : IDisposable
{
	private const string PROTOCOL = "held";
	private const string CHANNEL_TYPE = "held@goldbull.test";

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private readonly Capturing _factory = new();

	public AuthorityLimitTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	// A session still under a live connection is not taken from it, whatever allowed the attach.
	[Fact]
	[Trait("Case", "TC-SRVAUTH-033")]
	public async Task Attach_OfASessionStillHosted_IsRefused()
	{
		await using ServerHost host = await StartAsync();
		await using ClientPeer first = await LoginAsync(host);
		await using ClientPeer second = await LoginAsync(host);
		SshInProcessAuthority holder = _factory.Made[0].Authority;
		SshInProcessAuthority attaching = _factory.Made[1].Authority;
		SshAuthorityProgramId session = await StartProgramAsync(holder, first.Connection);
		Assert.Equal(SshSessionAttachDecision.Allowed, await attaching.AuthorizeAttachAsync(holder, session, second.Connection, Token));

		_ = Assert.Throws<InvalidOperationException>(() => attaching.Attach(holder, session));

		Assert.True(holder.HasProgram(session));
	}

	// The program and its recording would otherwise belong to nobody, and nothing would ever end them.
	[Fact]
	[Trait("Case", "TC-SRVAUTH-034")]
	public async Task Attach_ThatFails_LeavesTheSessionWithItsHolder()
	{
		await using ServerHost host = await StartAsync();
		await using ClientPeer first = await LoginAsync(host);
		await using ClientPeer second = await LoginAsync(host);
		SshInProcessAuthority holder = _factory.Made[0].Authority;
		SshInProcessAuthority attaching = _factory.Made[1].Authority;
		SshAuthorityProgramId session = await StartProgramAsync(holder, first.Connection);
		await EndAsync(first, _factory.Made[0].Connection);
		Assert.Equal(SshSessionAttachDecision.Allowed, await attaching.AuthorizeAttachAsync(holder, session, second.Connection, Token));
		attaching.Close();

		_ = Assert.Throws<InvalidOperationException>(() => attaching.Attach(holder, session));

		Assert.True(holder.HasProgram(session));
	}

	// One session, one holder: an allowance given to two is used once.
	[Fact]
	[Trait("Case", "TC-SRVAUTH-035")]
	public async Task Attach_OfADroppedConnectionsSession_MovesItOnce()
	{
		await using ServerHost host = await StartAsync();
		await using ClientPeer first = await LoginAsync(host);
		await using ClientPeer second = await LoginAsync(host);
		await using ClientPeer third = await LoginAsync(host);
		SshInProcessAuthority holder = _factory.Made[0].Authority;
		SshInProcessAuthority winner = _factory.Made[1].Authority;
		SshInProcessAuthority loser = _factory.Made[2].Authority;
		SshAuthorityProgramId session = await StartProgramAsync(holder, first.Connection);
		await EndAsync(first, _factory.Made[0].Connection);
		Assert.Equal(SshSessionAttachDecision.Allowed, await winner.AuthorizeAttachAsync(holder, session, second.Connection, Token));
		Assert.Equal(SshSessionAttachDecision.Allowed, await loser.AuthorizeAttachAsync(holder, session, third.Connection, Token));

		SshAuthorityProgramId moved = winner.Attach(holder, session);
		_ = Assert.Throws<InvalidOperationException>(() => loser.Attach(holder, session));

		Assert.True(winner.HasProgram(moved));
		Assert.False(holder.HasProgram(session));
	}

	[Fact]
	[Trait("Case", "TC-SRVAUTH-036")]
	public async Task Sessions_AreBoundedByTheChannelLimit()
	{
		await using ServerHost host = await StartAsync(limits => limits.MaximumChannels = 2);
		await using ClientPeer client = await LoginAsync(host);
		SshInProcessAuthority authority = _factory.Made[0].Authority;
		_ = authority.OpenSession(io: null);
		_ = authority.OpenSession(io: null);

		SshChannelOpenException refused = Assert.Throws<SshChannelOpenException>(() => authority.OpenSession(io: null));

		Assert.Equal(SshChannelOpenFailureReason.ResourceShortage, refused.FailureReason);
	}

	// The protocol side cannot make the authority hold more sockets than the connection may forward.
	[Fact]
	[Trait("Case", "TC-SRVAUTH-037")]
	public async Task OutboundConnections_AreBoundedByTheForwardingLimit()
	{
		await using ServerHost host = await ServerHost.StartAsync(Token, builder =>
		{
			_ = builder.Services.AddSingleton<ISshServerAuthorityFactory>(_factory);
			_ = builder.ConfigureTransport(transport => transport.UpdateLimits(ServerHost.OWNER, limits => limits.MaximumForwardingChannels = 1));
			_ = builder.ConfigureForwarding(static forwarding =>
			{
				_ = forwarding.AddForwardingProtocol(ServerHost.OWNER, new Protocol());
				_ = forwarding.AddForwardingConnector(ServerHost.OWNER, new Connecting());
				_ = forwarding.AddForwardingPolicy(ServerHost.OWNER, "test", new AllowForwarding());
			});
		});
		await using ClientPeer client = await LoginAsync(host);
		SshInProcessAuthority authority = _factory.Made[0].Authority;
		SshForwardingOpen open = new(new SshForwardingEndpoint("127.0.0.1", 80), new SshForwardingEndpoint("127.0.0.1", 1024));
		SshAuthorityStreamId held = await authority.ConnectAsync(client.Connection, CHANNEL_TYPE, open, Token);

		SshChannelOpenException refused = await Assert.ThrowsAsync<SshChannelOpenException>(
			async () => await authority.ConnectAsync(client.Connection, CHANNEL_TYPE, open, Token));
		await authority.CloseAsync(held);
		_ = await authority.ConnectAsync(client.Connection, CHANNEL_TYPE, open, Token);

		Assert.Equal(SshChannelOpenFailureReason.ResourceShortage, refused.FailureReason);
	}

	private Task<ServerHost> StartAsync(Action<SshLimits>? limits = null) =>
		ServerHost.StartAsync(Token, builder =>
		{
			_ = builder.Services.AddSingleton<ISshServerAuthorityFactory>(_factory);

			if (limits is not null)
			{
				_ = builder.ConfigureTransport(transport => transport.UpdateLimits(ServerHost.OWNER, limits));
			}
		});

	private Task<ClientPeer> LoginAsync(ServerHost host) => ClientPeer.LoginAsync(host.Listener.Connect(), Token);

	// A session opened here and not by a channel stays with its authority when the connection goes, as a hosted one does.
	private async Task<SshAuthorityProgramId> StartProgramAsync(SshInProcessAuthority authority, ISshConnection connection)
	{
		SshAuthorityProgramId session = authority.OpenSession(io: null);
		await using Channel channel = new(connection);
		Assert.True(await authority.RequestAsync(session, channel, SshSessionRequests.Command(TestCommands.WAIT), Token));

		return session;
	}

	private async Task EndAsync(ClientPeer client, SshServerConnection connection)
	{
		await client.DisposeAsync();
		await connection.Completed.WaitAsync(Token);
	}

	private sealed class Capturing : ISshServerAuthorityFactory
	{
		private readonly SshInProcessAuthorityFactory _inner = new();

		public ConcurrentQueue<(SshInProcessAuthority Authority, SshServerConnection Connection)> Queue { get; } = new();

		public (SshInProcessAuthority Authority, SshServerConnection Connection)[] Made => [.. Queue];

		public async ValueTask<ISshServerAuthority> CreateAsync(
			SshServerConnection connection,
			EndPoint? reportedRemoteEndPoint,
			Func<ValueTask> unusableKeys,
			CancellationToken cancellationToken = default)
		{
			ISshServerAuthority authority = await _inner.CreateAsync(connection, reportedRemoteEndPoint, unusableKeys, cancellationToken);
			Queue.Enqueue(((SshInProcessAuthority)authority, connection));

			return authority;
		}
	}

	// A session channel that stays open and takes everything.
	private sealed class Channel(ISshConnection connection) : ISshChannel
	{
		public ISshConnection Connection => connection;

		public string ChannelType => SshChannelTypes.SESSION;

		public ReadOnlyMemory<byte> PeerData => default;

		public Task Closed { get; } = new TaskCompletionSource().Task;

		public Stream Stream => Stream.Null;

		public Stream GetExtendedDataStream(uint dataType) => Stream.Null;

		public ValueTask<bool> SendRequestAsync(SshRequest request, CancellationToken cancellationToken = default) => ValueTask.FromResult(true);

		public ValueTask CompleteWritesAsync(CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

		public ValueTask DisposeAsync() => ValueTask.CompletedTask;
	}

	private sealed class AllowForwarding : ISshForwardingPolicy
	{
		public ValueTask<SshForwardingDecision> AuthorizeAsync(SshForwardingContext context, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(SshForwardingDecision.Allow);
	}

	// Names the channel type the authority is asked about; no packet of it is encoded here.
	private sealed class Protocol : ISshForwardingProtocol
	{
		public string Name => PROTOCOL;

		public string DirectChannelType => CHANNEL_TYPE;

		public string ForwardedChannelType => "forwarded-held@goldbull.test";

		public string ListenRequestName => "held-forward@goldbull.test";

		public string CancelRequestName => "cancel-held-forward@goldbull.test";

		public ReadOnlyMemory<byte> EncodeChannelOpen(SshForwardingOpen open) => default;

		public SshForwardingOpen DecodeChannelOpen(ReadOnlySpan<byte> data) => default;

		public ReadOnlyMemory<byte> EncodeBinding(SshForwardingEndpoint binding) => default;

		public SshForwardingEndpoint DecodeBinding(ReadOnlySpan<byte> data) => default;

		public ReadOnlyMemory<byte> EncodeListenReply(SshForwardingEndpoint requested, SshForwardingEndpoint bound) => default;

		public SshForwardingEndpoint DecodeListenReply(SshForwardingEndpoint requested, ReadOnlySpan<byte> data) => default;
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The authority disposes the target it is given.")]
	private sealed class Connecting : ISshForwardingConnector
	{
		public string ProtocolName => PROTOCOL;

		public ValueTask<ISshForwardedConnection> ConnectAsync(SshForwardingEndpoint target, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<ISshForwardedConnection>(new Target());
	}

	private sealed class Target : ISshForwardedConnection
	{
		public SshForwardingEndpoint? Originator => null;

		public Stream Stream => Stream.Null;

		public ValueTask CompleteWritesAsync(CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

		public ValueTask DisposeAsync() => ValueTask.CompletedTask;
	}
}
