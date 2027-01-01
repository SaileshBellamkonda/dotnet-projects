// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

// Specification: none (GoldBull design).

using GoldBull.Ssh.Audit;
using GoldBull.Ssh.Carriers.ProxyProtocol;
using GoldBull.Ssh.Middleware;
using GoldBull.Ssh.Server.Defence;
using GoldBull.Ssh.Server.Doubles;
using GoldBull.Ssh.Server.Features;
using GoldBull.Ssh.Server.TestKit;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Server.Middleware;

/// <summary>The middleware of a connection that passed admission.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Doubles live as long as the server of the test.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConnectionMiddlewareTests : IDisposable
{
	private const string CONNECTION_DENIED = "connection Denied";

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private readonly Probe<SshConnectionMiddlewareContext> _probe = new();

	public ConnectionMiddlewareTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(60));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	[Fact]
	[Trait("Case", "TC-MWCON-001")]
	public async Task RunsOnce_BeforeTheConnectionIsRecorded()
	{
		await using PinnedServer server = await StartAsync(_probe, cancellationToken: Token);
		IReadOnlyList<string>? before = null;
		IReadOnlyList<string>? after = null;
		_probe.Behaves = async (context, next, cancellationToken) =>
		{
			before = server.Trail.Events;
			await next(context, cancellationToken);
			after = server.Trail.Events;
		};

		await using ClientPeer client = await ClientPeer.LoginAsync(server.Host.Listener.Connect(PinnedServer.Source), Token);
		await using ISshChannel first = await client.Connection.OpenChannelAsync("session", cancellationToken: Token);
		await using ISshChannel second = await client.Connection.OpenChannelAsync("session", cancellationToken: Token);

		SshConnectionMiddlewareContext seen = Assert.Single(_probe.Seen);
		Assert.Null(seen.ServerName);
		Assert.Equal(PinnedServer.Source, seen.RemoteEndPoint);
		Assert.Equal(server.Host.Listener.LocalEndPoint, seen.LocalEndPoint);
		Assert.Empty(Assert.IsType<IReadOnlyList<string>>(before, exactMatch: false));
		Assert.Equal(["connection"], Assert.IsType<IReadOnlyList<string>>(after, exactMatch: false));
	}

	[Theory]
	[InlineData("address")]
	[InlineData("slots")]
	[InlineData("policy")]
	[InlineData("guard")]
	[Trait("Case", "TC-MWCON-002")]
	public async Task IsNotAskedAboutAClientThatIsRefused(string refusedBy)
	{
		await using PinnedServer server = await StartAsync(_probe, builder =>
		{
			switch (refusedBy)
			{
				case "address":
					builder.Services.Configure<SshServerDefenceOptions>(static defence => defence.DeniedNetworks.Add("192.0.2.1/32"));
					break;
				case "slots":
					builder.Services.Configure<SshServerDefenceOptions>(static defence => defence.MaximumUnauthenticatedConnections = 1);
					break;
				case "policy":
					builder.AddAddressPolicy(ServerHost.OWNER, "deny", new DenyingPolicy());
					break;
				default:
					builder.UseAttemptGuard(ServerHost.OWNER, new NotingGuard { Allows = false });
					break;
			}
		}, cancellationToken: Token);

		// The one place is taken by a client that has not authenticated, which the middleware is asked about.
		ClientPeer? holder = refusedBy == "slots"
			? await ClientPeer.HandshakeAsync(server.Host.Listener.Connect(PinnedServer.Source), Token)
			: null;
		await using ClientPeer? held = holder;
		int asked = _probe.Seen.Count;

		await using InMemoryCarrier refused = server.Host.Listener.Connect(PinnedServer.Source);
		await ReadToEndAsync(refused, Token);

		Assert.Equal(refusedBy == "slots" ? 1 : 0, asked);
		Assert.Equal(asked, _probe.Seen.Count);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-MWCON-003")]
	public async Task ARefusedConnection_IsRecordedOnce_AndClosed(bool throws)
	{
		await using PinnedServer server = await StartAsync(_probe, cancellationToken: Token);

		if (throws)
		{
			_probe.Behaves = static (_, _, _) => throw new InvalidOperationException("The middleware failed.");
		}
		else
		{
			_probe.Refuses = static _ => true;
		}

		await Assert.ThrowsAnyAsync<SshException>(
			async () => await ClientPeer.LoginAsync(server.Host.Listener.Connect(PinnedServer.Source), Token));
		await GoneAsync(server, Token);

		Assert.Equal([CONNECTION_DENIED], server.Trail.Events);
		Assert.Equal(Probes.Named(), Assert.Single(server.Trail.Written).Properties["middleware"]);
	}

	[Fact]
	[Trait("Case", "TC-MWCON-004")]
	public async Task ARefusal_DoesNotCountAgainstTheClient()
	{
		NotingGuard guard = new() { Allows = true };
		await using PinnedServer server = await StartAsync(_probe, builder => builder.UseAttemptGuard(ServerHost.OWNER, guard), cancellationToken: Token);
		_probe.Refuses = static _ => true;

		for (int attempt = 0; attempt < 5; attempt++)
		{
			await using InMemoryCarrier carrier = server.Host.Listener.Connect(PinnedServer.Source);
			await ReadToEndAsync(carrier, Token);
		}

		await GoneAsync(server, Token);

		Assert.Equal(5, _probe.Seen.Count);
		Assert.Empty(guard.Recorded);
	}

	[Fact]
	[Trait("Case", "TC-MWCON-005")]
	public async Task AHangingMiddleware_IsRefusedAtTheHandshakeTimeout_AndFreesItsPlace()
	{
		TaskCompletionSource entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
		TaskCompletionSource never = new(TaskCreationOptions.RunContinuationsAsynchronously);
		await using PinnedServer server = await StartAsync(
			_probe,
			builder => builder.Services.Configure<SshServerDefenceOptions>(static defence => defence.MaximumUnauthenticatedConnections = 1), cancellationToken: Token);
		_probe.Behaves = async (_, _, _) =>
		{
			entered.SetResult();
			await never.Task;
		};

		await using (InMemoryCarrier hung = server.Host.Listener.Connect(PinnedServer.Source))
		{
			Task refused = ReadToEndAsync(hung, Token);
			await entered.Task.WaitAsync(Token);
			server.Time.Advance(HandshakeTimeout - TimeSpan.FromTicks(1));
			Assert.Empty(server.Trail.Events);

			server.Time.Advance(TimeSpan.FromTicks(1));

			await refused;
			Assert.Equal([CONNECTION_DENIED], server.Trail.Events);
			Assert.Equal(Probes.Named(), Assert.Single(server.Trail.Written).Properties["middleware"]);
		}

		await GoneAsync(server, Token);
		_probe.Behaves = null;

		await using ClientPeer client = await ClientPeer.LoginAsync(server.Host.Listener.Connect(PinnedServer.Source), Token);
		Assert.Single(server.Host.Connections.List());
	}

	[Fact]
	[Trait("Case", "TC-MWCON-006")]
	public async Task HasATimeLimitOfItsOwn_AfterTheCarrierLayers()
	{
		HeldLayer layer = new();
		TaskCompletionSource entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
		TaskCompletionSource released = new(TaskCreationOptions.RunContinuationsAsynchronously);
		await using PinnedServer server = await StartAsync(
			_probe,
			builder => builder.ConfigureTransport(transport => transport.AddCarrierLayer(ServerHost.OWNER, "held", layer)), cancellationToken: Token);
		_probe.Behaves = async (context, next, cancellationToken) =>
		{
			entered.SetResult();
			await released.Task.WaitAsync(cancellationToken);
			await next(context, cancellationToken);
		};
		TimeSpan most = HandshakeTimeout * 0.75;

		Task<ClientPeer> login = ClientPeer.LoginAsync(server.Host.Listener.Connect(PinnedServer.Source), Token);
		await layer.Entered.WaitAsync(Token);
		server.Time.Advance(most);
		layer.Release();
		await entered.Task.WaitAsync(Token);
		server.Time.Advance(most);
		released.SetResult();

		await using ClientPeer client = await login;
		Assert.Single(server.Host.Connections.List());
		Assert.DoesNotContain(CONNECTION_DENIED, server.Trail.Events);
	}

	[Fact]
	[Trait("Case", "TC-MWCON-007")]
	public async Task RunsAfterTheCarrierLayers_AndSeesTheClientTheyName()
	{
		IPEndPoint named = new(IPAddress.Parse("203.0.113.9"), 51000);
		SshProxyProtocolOptions options = new();
		options.TrustedRelays.Add(new IPNetwork(PinnedServer.Source.Address, 32));
		await using PinnedServer server = await StartAsync(
			_probe,
			builder => builder.ConfigureTransport(transport =>
				transport.AddCarrierLayer(ServerHost.OWNER, SshProxyProtocolCarrierLayer.LAYER_NAME, new SshProxyProtocolCarrierLayer(options))), cancellationToken: Token);

		InMemoryCarrier carrier = server.Host.Listener.Connect(PinnedServer.Source);
		await carrier.Stream.WriteAsync("PROXY TCP4 203.0.113.9 10.0.0.9 51000 22\r\n"u8.ToArray(), Token);
		await using ClientPeer client = await ClientPeer.LoginAsync(carrier, Token);

		Assert.Equal(named, Assert.Single(_probe.Seen).RemoteEndPoint);
	}

	[Fact]
	[Trait("Case", "TC-MWCON-008")]
	public async Task ADrain_CancelsIt_AndTheConnectionIsNotAccepted()
	{
		TaskCompletionSource entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
		TaskCompletionSource cancelled = new(TaskCreationOptions.RunContinuationsAsynchronously);
		await using PinnedServer server = await StartAsync(_probe, cancellationToken: Token);
		_probe.Behaves = async (context, next, cancellationToken) =>
		{
			await using CancellationTokenRegistration registration = cancellationToken.Register(() => cancelled.TrySetResult());
			entered.SetResult();
			await Task.Delay(Timeout.Infinite, cancellationToken);
			await next(context, cancellationToken);
		};

		await using InMemoryCarrier carrier = server.Host.Listener.Connect(PinnedServer.Source);
		Task closed = ReadToEndAsync(carrier, Token);
		await entered.Task.WaitAsync(Token);
		await server.DrainAsync(Token);

		await cancelled.Task.WaitAsync(Token);
		await closed;
		await GoneAsync(server, Token);
		Assert.Empty(server.Trail.Events);
	}

	[Fact]
	[Trait("Case", "TC-MWCON-009")]
	public async Task AMiddlewareOverTheBaseContext_SeesConnections_AndOneOverRequestsDoesNot()
	{
		Probe<SshServerContext> any = new();
		Probe<SshRequestMiddlewareContext> requests = new();
		await using PinnedServer server = await PinnedServer.StartAsync(
			builder => builder.AddProbe(any, "any").AddProbe(requests, "requests"),
			cancellationToken: Token);

		await using ClientPeer client = await ClientPeer.HandshakeAsync(server.Host.Listener.Connect(PinnedServer.Source), Token);

		_ = Assert.IsType<SshConnectionMiddlewareContext>(Assert.Single(any.Seen));
		Assert.Empty(requests.Seen);

		Assert.True(await client.TryPasswordAsync(ClientPeer.USER, ServerHost.PASSWORD, Token));
		Assert.All(requests.Seen, static seen => Assert.IsType<SshLoginMiddlewareContext>(seen));
		Assert.Single(any.Seen.OfType<SshConnectionMiddlewareContext>());
	}

	[Fact]
	[Trait("Case", "TC-MWCON-010")]
	public async Task ItemsOfAConnection_ReachItsRequests()
	{
		object key = new();
		ConcurrentQueue<(EndPoint? Own, object? Item)> read = new();
		Probe<SshCommandMiddlewareContext> commands = new()
		{
			Behaves = async (context, next, cancellationToken) =>
			{
				_ = context.Items.TryGetValue(key, out object? item);
				read.Enqueue((context.RemoteEndPoint, item));
				await next(context, cancellationToken);
			},
		};
		await using PinnedServer server = await StartAsync(_probe, builder => builder.AddProbe(commands, "commands"), cancellationToken: Token);
		_probe.Behaves = (context, next, cancellationToken) =>
		{
			context.Items.Set(key, context.RemoteEndPoint);

			return next(context, cancellationToken);
		};
		IPEndPoint other = new(IPAddress.Parse("192.0.2.2"), 50001);

		await using ClientPeer first = await ClientPeer.LoginAsync(server.Host.Listener.Connect(PinnedServer.Source), Token);
		await using ClientPeer second = await ClientPeer.LoginAsync(server.Host.Listener.Connect(other), Token);

		foreach (ClientPeer client in (ClientPeer[])[first, second])
		{
			await using ISshChannel session = await client.Connection.OpenChannelAsync("session", cancellationToken: Token);
			Assert.True(await session.SendRequestAsync(SshSessionRequests.Command("date"), Token));
		}

		Assert.Equal([(PinnedServer.Source, (object?)PinnedServer.Source), (other, other)], read);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-MWCON-011")]
	public async Task WithANetworkProcess_OnlyTheMonitorMakesAndAsksIt(bool refuse)
	{
		int made = 0;
		_probe.Refuses = _ => refuse;
		// The network process of the tests registers a middleware that fails the connection when it is made there.
		await using PinnedServer server = await PinnedServer.StartAsync(
			builder =>
			{
				SeparatedTestServers.Separate(builder.Services);
				builder.AddMiddleware(ServerHost.OWNER, Probes.NAME, _ =>
				{
					Interlocked.Increment(ref made);

					return _probe;
				});
			},
			cancellationToken: Token);

		if (refuse)
		{
			await Assert.ThrowsAnyAsync<SshException>(
				async () => await ClientPeer.LoginAsync(server.Host.Listener.Connect(PinnedServer.Source), Token));
			await GoneAsync(server, Token);

			Assert.Equal([CONNECTION_DENIED], server.Trail.Events);
		}
		else
		{
			await using ClientPeer client = await ClientPeer.LoginAsync(server.Host.Listener.Connect(PinnedServer.Source), Token);

			Assert.Single(server.Trail.Events, static text => text == "connection");
		}

		Assert.NotEqual(0, made);
		_ = Assert.Single(_probe.Seen);
	}

	private static TimeSpan HandshakeTimeout => new SshLimits().HandshakeTimeout;

	private static Task<PinnedServer> StartAsync(ISshServerMiddleware probe, Action<ISshServerBuilder>? configure = null, CancellationToken cancellationToken = default) =>
		PinnedServer.StartAsync(
			builder =>
			{
				builder.AddProbe(probe);
				configure?.Invoke(builder);
			},
			cancellationToken: cancellationToken);

	private static async Task ReadToEndAsync(InMemoryCarrier carrier, CancellationToken cancellationToken = default)
	{
		byte[] buffer = new byte[256];

		while (await carrier.Stream.ReadAsync(buffer, cancellationToken) > 0)
		{
		}
	}

	// A connection leaves the list once everything of it is over, its place among the unauthenticated included.
	private static Task GoneAsync(PinnedServer server, CancellationToken cancellationToken = default) => Waiting.UntilAsync(() => server.Host.Connections.List().Count == 0, cancellationToken);

	private sealed class DenyingPolicy : ISshAddressPolicy
	{
		public ValueTask<SshAuthorizationDecision> AuthorizeAsync(EndPoint? remoteEndPoint, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(SshAuthorizationDecision.Deny);
	}

	private sealed class NotingGuard : ISshAttemptGuard
	{
		public required bool Allows { get; init; }

		public ConcurrentQueue<SshAuthenticationAttempt> Recorded { get; } = new();

		public ValueTask<SshAttemptVerdict> CheckAsync(SshAuthenticationAttempt attempt, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshAttemptVerdict(Allows, TimeSpan.Zero));

		public ValueTask RecordAsync(SshAuthenticationAttempt attempt, SshServerAuthenticationDecision outcome, CancellationToken cancellationToken = default)
		{
			Recorded.Enqueue(attempt);

			return ValueTask.CompletedTask;
		}
	}

	private sealed class HeldLayer : ISshCarrierLayer
	{
		private readonly TaskCompletionSource _entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
		private readonly TaskCompletionSource _released = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public Task Entered => _entered.Task;

		public void Release() => _released.TrySetResult();

		public async ValueTask<ISshCarrier> AcceptAsync(ISshCarrier inner, CancellationToken cancellationToken = default)
		{
			_entered.TrySetResult();
			await _released.Task.WaitAsync(cancellationToken);

			return inner;
		}
	}
}
