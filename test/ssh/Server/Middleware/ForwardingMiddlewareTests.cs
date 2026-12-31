// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

// Specification: none (GoldBull design).

using GoldBull.Ssh.Channels;
using GoldBull.Ssh.Forwarding;
using GoldBull.Ssh.Middleware;
using GoldBull.Ssh.Protocol.Connection;
using GoldBull.Ssh.Server.Doubles;
using GoldBull.Ssh.Server.Features;
using GoldBull.Ssh.Server.Handlers;
using GoldBull.Ssh.Server.Policy;
using GoldBull.Ssh.Server.TestKit;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Server.Middleware;

/// <summary>The middleware of forwarding connects and listens, and of agent and X11 forwarding.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Doubles live as long as the server of the test.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ForwardingMiddlewareTests : IDisposable
{
	private const string NO_PROTOCOL = "The network process has no forwarding protocol of this test's.";
	private const string AGENT = "auth-agent-req@openssh.com";
	private const string X11 = "x11-req";
	private const string STREAM = "direct-streamlocal@openssh.com";
	private const string STREAM_LISTEN = "streamlocal-forward@openssh.com";

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private readonly Probe<SshForwardingMiddlewareContext> _probe = new();
	private readonly ConcurrentQueue<string> _made = new();

	public ForwardingMiddlewareTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	[Theory]
	[InlineData(false, false)]
	[InlineData(false, true)]
	[InlineData(true, false)]
	[InlineData(true, true)]
	[Trait("Case", "TC-MWREQ-023")]
	public async Task AConnect_IsAskedOnce_AndARefusalDialsNothing(bool streamLocal, bool refuse)
	{
		Assert.SkipWhen(SeparatedTestServers.Asked && streamLocal, NO_PROTOCOL);
		_probe.Refuses = _ => refuse;
		StreamLocal protocol = new();
		await using PinnedServer server = await StartAsync(builder => AddStreamLocal(builder, protocol), cancellationToken: Token);
		ClientPeer client = await server.LoginAsync(Token);
		string channelType = streamLocal ? STREAM : "direct-tcpip";

		Task<ISshChannel> Open(CancellationToken cancellationToken = default) => streamLocal
			? client.Connection.OpenChannelAsync(STREAM, new SshChannelOptions { Data = new PeerDataWriter().WriteString("/run/db.sock").ToArray() }, cancellationToken).AsTask()
			: Forward.ConnectAsync(client.Connection, cancellationToken: cancellationToken);

		if (refuse)
		{
			SshChannelOpenException refused = await Assert.ThrowsAsync<SshChannelOpenException>(() => Open(Token));
			Assert.Equal(SshChannelOpenFailureReason.AdministrativelyProhibited, refused.FailureReason);
		}
		else
		{
			await using ISshChannel channel = await Open(Token);
		}

		SshForwardingMiddlewareContext asked = Assert.Single(_probe.Seen);
		Assert.Equal(streamLocal ? SshForwardingKind.UnixSocket : SshForwardingKind.Tcp, asked.ForwardingKind);
		Assert.Equal(SshForwardingOperation.Connect, asked.Direction);
		Assert.Equal(streamLocal ? "/run/db.sock" : "192.0.2.80", asked.Target?.Address);
		Assert.Equal(channelType, asked.Name);
		Assert.Equal(refuse ? 0 : 1, server.Network.Dialled.Count + protocol.Dialled);
		Assert.Equal(refuse ? 1 : 0, server.Trail.Refusals().Count);
		Assert.Equal(!refuse, server.Trail.Events.Any(static text => text.StartsWith("forwarding", StringComparison.Ordinal)));
		Assert.DoesNotContain(server.Trail.Events, text => refuse && text.StartsWith("channel", StringComparison.Ordinal));
	}

	[Theory]
	[InlineData(false, false)]
	[InlineData(false, true)]
	[InlineData(true, false)]
	[InlineData(true, true)]
	[Trait("Case", "TC-MWREQ-024")]
	public async Task AListen_IsAskedOnce_AndARefusalListensOnNothing(bool streamLocal, bool refuse)
	{
		Assert.SkipWhen(SeparatedTestServers.Asked && streamLocal, NO_PROTOCOL);
		_probe.Refuses = _ => refuse;
		StreamLocal protocol = new();
		await using PinnedServer server = await StartAsync(builder => AddStreamLocal(builder, protocol), cancellationToken: Token);
		ClientPeer client = await server.LoginAsync(Token);

		bool listening = streamLocal
			? (await client.Connection.SendGlobalRequestAsync(
				new SshRequest(STREAM_LISTEN, new PeerDataWriter().WriteString("/run/db.sock").ToArray(), WantReply: true), Token)).Succeeded
			: await Forward.ListenAsync(client.Connection, cancellationToken: Token);

		Assert.Equal(!refuse, listening);
		SshForwardingMiddlewareContext asked = Assert.Single(_probe.Seen);
		Assert.Equal(SshForwardingOperation.Listen, asked.Direction);
		Assert.Equal(streamLocal ? SshForwardingKind.UnixSocket : SshForwardingKind.Tcp, asked.ForwardingKind);
		Assert.Equal(streamLocal ? STREAM_LISTEN : "tcpip-forward", asked.Name);
		Assert.Equal(refuse ? 0 : 1, server.Trail.All.Count(static text => text.StartsWith("listened", StringComparison.Ordinal)) + protocol.Listened);
		Assert.Equal(refuse ? 1 : 0, server.Trail.Refusals().Count);
		Assert.Equal(!refuse, server.Trail.Events.Any(static text => text.StartsWith("forwarding", StringComparison.Ordinal)));
	}

	[Theory]
	[InlineData(AGENT, false)]
	[InlineData(AGENT, true)]
	[InlineData(X11, false)]
	[InlineData(X11, true)]
	[Trait("Case", "TC-MWREQ-025")]
	public async Task AgentAndX11_AreAskedOnce_AsAForwarding(string request, bool refuse)
	{
		// Applications cannot select that mode: separated servers serve these with accounts, which TC-MWREQ-026 drives.
		Assert.SkipWhen(SeparatedTestServers.Asked, "A network process without accounts serves agent and X11 forwarding itself.");
		Probe<SshRequestMiddlewareContext> requests = new() { Refuses = context => refuse && context.Name == request };
		await using PinnedServer server = await PinnedServer.StartAsync(builder =>
		{
			builder.AddProbe(requests);
			_ = builder.Services.AddSingleton<ISshChannelRequestHandler>(new Endpoint(request, _made));
		}, cancellationToken: Token);
		ClientPeer client = await server.LoginAsync(Token);
		await using ISshChannel session = await client.Connection.OpenChannelAsync("session", cancellationToken: Token);
		requests.Seen.Clear();
		server.Trail.Clear();

		Assert.Equal(!refuse, await session.SendRequestAsync(new SshRequest(request, default, WantReply: true), Token));

		_ = Assert.IsType<SshForwardingMiddlewareContext>(Assert.Single(requests.Seen));
		Assert.Equal(refuse ? 0 : 1, _made.Count);
		Assert.Equal(refuse ? 1 : 0, server.Trail.Refusals().Count);
		Assert.Equal(!refuse, server.Trail.Events.Any(static text => text.StartsWith("forwarding", StringComparison.Ordinal)));
		// No event allows the request that was refused.
		Assert.Equal(refuse ? 0 : 1, server.Trail.Events.Count(text => text == "policy-decision/" + request));
	}

	[Theory]
	[InlineData("key")]
	[InlineData("policy")]
	[InlineData("approval")]
	[InlineData("drain")]
	[Trait("Case", "TC-MWREQ-027")]
	public async Task ABuiltInRefusal_DoesNotRunTheForwardingMiddleware(string check)
	{
		await using PinnedServer server = await StartAsync(cancellationToken: Token);
		ClientPeer client = check == "key"
			? await server.LoginWithKeyAsync([(SshAuthorizedKeyOption.PERMIT_OPEN, "db.example:5432")], Token)
			: await server.LoginAsync(Token);
		server.Trail.Forwards = _ => check switch
		{
			"policy" => SshForwardingDecision.Deny,
			"approval" => SshForwardingDecision.RequireApproval,
			_ => SshForwardingDecision.Allow,
		};
		server.Trail.Approves = false;

		if (check == "drain")
		{
			await server.DrainAsync(Token);
			Assert.False(await Forward.ListenAsync(client.Connection, cancellationToken: Token));
		}
		else
		{
			_ = await Assert.ThrowsAsync<SshChannelOpenException>(() => Forward.ConnectAsync(client.Connection, cancellationToken: Token));
		}

		Assert.Empty(_probe.Seen);
	}

	private Task<PinnedServer> StartAsync(Action<ISshServerBuilder>? configure = null, CancellationToken cancellationToken = default) => PinnedServer.StartAsync(
		builder =>
		{
			builder.AddProbe(_probe);
			configure?.Invoke(builder);
		},
		cancellationToken: cancellationToken);

	private static void AddStreamLocal(ISshServerBuilder builder, StreamLocal protocol) => _ = builder.ConfigureForwarding(forwarding => forwarding
		.AddForwardingProtocol(ServerHost.OWNER, protocol)
		.AddForwardingConnector(ServerHost.OWNER, protocol)
		.AddForwardingListenerFactory(ServerHost.OWNER, protocol));

	// A forwarding of a consumer to a socket in the file system.
	private sealed class StreamLocal : ISshForwardingProtocol, ISshForwardingConnector, ISshForwardingListenerFactory
	{
		public int Dialled;
		public int Listened;

		public string Name => "stream";

		public string ProtocolName => "stream";

		public string DirectChannelType => STREAM;

		public string ForwardedChannelType => "forwarded-streamlocal@openssh.com";

		public string ListenRequestName => STREAM_LISTEN;

		public string CancelRequestName => "cancel-streamlocal-forward@openssh.com";

		public SshForwardingOpen DecodeChannelOpen(ReadOnlySpan<byte> data)
		{
			SshForwardingEndpoint target = DecodeBinding(data);

			return new SshForwardingOpen(target, new SshForwardingEndpoint(string.Empty, 0));
		}

		public ReadOnlyMemory<byte> EncodeChannelOpen(SshForwardingOpen open) => default;

		public SshForwardingEndpoint DecodeBinding(ReadOnlySpan<byte> data) =>
			new(new SshDataReader(data.ToArray()).ReadText(), 0);

		public ReadOnlyMemory<byte> EncodeBinding(SshForwardingEndpoint binding) => default;

		public SshForwardingEndpoint DecodeListenReply(SshForwardingEndpoint requested, ReadOnlySpan<byte> data) => requested;

		public ReadOnlyMemory<byte> EncodeListenReply(SshForwardingEndpoint requested, SshForwardingEndpoint bound) => default;

		public ValueTask<ISshForwardedConnection> ConnectAsync(SshForwardingEndpoint target, CancellationToken cancellationToken = default)
		{
			_ = Interlocked.Increment(ref Dialled);

			return ValueTask.FromResult<ISshForwardedConnection>(new NotedConnection());
		}

		public ValueTask<ISshForwardingListener> ListenAsync(SshForwardingEndpoint binding, CancellationToken cancellationToken = default)
		{
			_ = Interlocked.Increment(ref Listened);

			return ValueTask.FromResult<ISshForwardingListener>(new Idle(binding));
		}

		private sealed class Idle(SshForwardingEndpoint binding) : ISshForwardingListener
		{
			public SshForwardingEndpoint Binding => binding;

			public async ValueTask<ISshForwardedConnection> AcceptAsync(CancellationToken cancellationToken = default)
			{
				await Task.Delay(Timeout.Infinite, cancellationToken).ConfigureAwait(false);

				throw new InvalidOperationException("Nothing connects.");
			}

			public ValueTask DisposeAsync() => ValueTask.CompletedTask;
		}
	}

	// What makes an endpoint for a session, as the handlers of agent and X11 forwarding do.
	private sealed class Endpoint(string request, ConcurrentQueue<string> made) : ISshServerForwardingRequestHandler
	{
		public string ChannelType => SshChannelTypes.SESSION;

		public string RequestName => request;

		public SshForwardingContext? DescribeForwarding(ISshChannel channel, SshRequest asked) => new()
		{
			Connection = channel.Connection,
			Operation = SshForwardingOperation.Listen,
			ProtocolName = request == AGENT ? "agent" : "x11",
			Endpoint = new SshForwardingEndpoint(string.Empty, 0),
		};

		public ValueTask<ISshServerPendingForwarding?> ForwardAsync(ISshChannel channel, SshRequest asked, CancellationToken cancellationToken = default)
		{
			made.Enqueue(request);

			return ValueTask.FromResult<ISshServerPendingForwarding?>(new Pending());
		}

		private sealed class Pending : ISshServerPendingForwarding
		{
			public SshForwardingEndpoint Binding => new(string.Empty, 0);

			public void Start()
			{
			}

			public ValueTask DisposeAsync() => ValueTask.CompletedTask;
		}
	}
}
