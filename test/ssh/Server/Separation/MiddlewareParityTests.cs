// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

// Specification: none (GoldBull design).

using System.Security.Cryptography;

using GoldBull.Ssh.Forwarding;
using GoldBull.Ssh.Protocol.Connection;
using GoldBull.Ssh.Resume;
using GoldBull.Ssh.Resume.Server;
using GoldBull.Ssh.Server.Accounts;
using GoldBull.Ssh.Server.Authority;
using GoldBull.Ssh.Server.Doubles;
using GoldBull.Ssh.Server.Features;
using GoldBull.Ssh.Server.Hosting;
using GoldBull.Ssh.Server.Middleware;
using GoldBull.Ssh.Server.Separation.Protocol;
using GoldBull.Ssh.Server.TestKit;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Server.Separation;

/// <summary>That a server with a network process runs its middleware as one that runs in one process does.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Doubles live as long as the server of the test.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class MiddlewareParityTests : IDisposable
{
	private const string AGENT = "auth-agent-req@openssh.com";
	private const string X11 = "x11-req";
	private const string PING = "ping@tests.invalid";
	private const string NOTE = "note@tests.invalid";
	private const string SUBSYSTEM = "echo@tests.invalid";
	private const int REPLAY = 1024 * 1024;

	private static readonly string[] _compared = ["asked ", "policy-decision", "channel", "command", "subsystem", "forwarding/", "session-"];

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public MiddlewareParityTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(60));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	[Fact]
	[Trait("Case", "TC-MWREQ-036")]
	public async Task SeparatedServer_RunsMiddlewareOncePerRequest_InTheMonitor()
	{
		Assert.SkipWhen(SeparatedTestServers.Asked, "The test runs both modes itself.");

		(IReadOnlyList<string> oneAsked, IReadOnlyList<string> oneEvents) = await RunAsync(separated: false, refused: null, cancellationToken: Token);
		(IReadOnlyList<string> twoAsked, IReadOnlyList<string> twoEvents) = await RunAsync(separated: true, refused: null, cancellationToken: Token);

		Assert.Equal(oneAsked, twoAsked);
		Assert.Equal(oneEvents, twoEvents);
		Assert.Equal(
			[
				"Connection ",
				"Login ",
				"Request session", "Command exec",
				"Request session", "Request " + NOTE,
				"Request " + PING,
				"Request session", "Subsystem subsystem",
				"Forwarding direct-tcpip",
				"Forwarding tcpip-forward",
				"Connection ",
				"Login ",
				"Request session", "Command exec",
				"Connection ",
				"Login ",
				"Resume session",
			],
			oneAsked);
	}

	[Theory]
	[InlineData("exec")]
	[InlineData(NOTE)]
	[InlineData(PING)]
	[InlineData("subsystem")]
	[InlineData("direct-tcpip")]
	[InlineData("tcpip-forward")]
	[Trait("Case", "TC-MWREQ-037")]
	public async Task SeparatedServer_RefusesAndRecordsOnce(string refused)
	{
		(IReadOnlyList<string> asked, IReadOnlyList<string> events) = await RunAsync(separated: true, refused, cancellationToken: Token);

		_ = Assert.Single(asked, entry => entry.EndsWith(" " + refused, StringComparison.Ordinal) && (refused != "exec" || entry == "Command exec"));
		_ = Assert.Single(events, static text => text.EndsWith("Denied", StringComparison.Ordinal) && !text.Contains(" rm ", StringComparison.Ordinal));
	}

	// Accounts need root to serve a connection, so the monitor is driven by hand. What is let pass has no account process to
	// go on in, which the middleware does not see.
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-MWREQ-038")]
	[Trait("Case", "TC-MWREQ-026")]
	public async Task AccountsMode_RunsMiddlewareOncePerRequest_AndRecordsARefusalOnce(bool refuse)
	{
		Probe<SshServerContext> probe = new() { Refuses = context => refuse && IsRefusable(context) };
		await using AccountsMonitor monitor = await AccountsMonitor.StartAsync(probe, extra: null, Token);
		(ResumeMonitor.Link link, Trail trail, uint session) = (monitor.Link, monitor.Trail, monitor.Session);
		probe.Seen.Clear();

		SshMonitorMessage[] asked =
		[
			new SshMonitorSessionRequest { SessionId = session, RequestName = "exec", WantReply = true, Data = SshSessionRequests.Command("date").Data.ToArray() },
			new SshMonitorOpenConnect { ChannelType = "direct-tcpip", Host = "192.0.2.80", Port = 8080, OriginatorAddress = "127.0.0.1", OriginatorPort = 1 },
			new SshMonitorListen { ProtocolName = "tcpip", Address = "192.0.2.80", Port = 8022 },
			new SshMonitorAuthorize { Kind = SshMonitorAuthorizeKind.ChannelRequest, SessionId = session, ChannelType = "session", RequestName = AGENT },
			new SshMonitorAuthorize { Kind = SshMonitorAuthorizeKind.ChannelRequest, SessionId = session, ChannelType = "session", RequestName = X11 },
		];

		foreach (SshMonitorMessage request in asked)
		{
			await link.SendAsync(request);
			SshMonitorMessage reply = Assert.IsType<SshMonitorMessage>(await link.ReadAsync(), exactMatch: false);

			if (refuse)
			{
				_ = Assert.IsType<SshMonitorRefused>(reply);
			}
		}

		Assert.Equal(
			["Command exec", "Forwarding direct-tcpip", "Forwarding tcpip-forward", "Forwarding " + AGENT, "Forwarding " + X11],
			probe.Seen.Select(static context => Described(context)));
		Assert.Equal(refuse ? 5 : 0, trail.Refusals().Count);

		if (refuse)
		{
			// An account process that had been asked for an endpoint would leave a forwarding event, as none answers.
			Assert.DoesNotContain(trail.Events, static text => text.StartsWith("forwarding", StringComparison.Ordinal));
		}
	}

	// A drain or a termination waits for a request that is still being judged.
	[Theory]
	[InlineData(AGENT)]
	[InlineData(X11)]
	[Trait("Case", "TC-MWREQ-038")]
	public async Task AccountsMode_AForwardingRequestBeingJudged_IsWorkOfTheConnection(string request)
	{
		Held held = new(request);
		Probe<SshServerContext> probe = new();
		await using AccountsMonitor monitor = await AccountsMonitor.StartAsync(
			probe,
			builder => builder.AddAuthorizationPolicy(ServerHost.OWNER, "held", held),
			Token);
		await monitor.Host.Work.Idle.WaitAsync(Token);

		await monitor.Link.SendAsync(new SshMonitorAuthorize
		{
			Kind = SshMonitorAuthorizeKind.ChannelRequest,
			SessionId = monitor.Session,
			ChannelType = "session",
			RequestName = request,
		});
		await held.Asked.Task.WaitAsync(Token);
		Task idle = monitor.Host.Work.Idle;
		Assert.False(idle.IsCompleted);
		held.Release.SetResult();

		_ = Assert.IsType<SshMonitorMessage>(await monitor.Link.ReadAsync(), exactMatch: false);
		await idle.WaitAsync(Token);
	}

	// Each ask the monitor answers is judged, so that no answer to one leaves a later one unjudged.
	[Fact]
	[Trait("Case", "TC-MWREQ-037")]
	public async Task AHandlerOfItsOwnForSession_IsJudgedAtEveryAsk()
	{
		int allowed = 1;
		Probe<SshRequestMiddlewareContext> probe = new() { Refuses = context => context.Name == "session" && Interlocked.Decrement(ref allowed) < 0 };
		using SshEcdsaPrivateKey hostKey = new(ECDsa.Create(ECCurve.NamedCurves.nistP256));
		using TestKey key = TestKey.Ecdsa();
		ServiceCollection services = new();
		ISshServerBuilder builder = services.AddSshServer();
		builder.AddHostKey(ServerHost.OWNER, "test", hostKey);
		builder.UsePublicKeyVerifier(ServerHost.OWNER, new Anyone());
		builder.AddAuthorizationPolicy(ServerHost.OWNER, "trail", new Trail());
		builder.Services.AddSingleton<ISshChannelHandler>(new OwnSession());
		builder.AddProbe(probe);
		await using ServiceProvider provider = services.BuildServiceProvider();
		SshServerSettings settings = SshServerSettings.Resolve(provider, name: null);
		settings.Registry.KeyExchanges.Add(new DispatcherTests.PlainExchange(settings.Registry.KeyExchanges[0].Hash));
		SshServerConnection host = new(settings, remoteEndPoint: null, new SshRefusalRecords(settings.Audit, settings.TimeProvider, settings.Logger))
		{
			Detached = new SshServerDetachedSessions(static () => true),
			Retain = static () => new Kept(),
		};
		ISshServerAuthority authority = await new SshInProcessAuthorityFactory().CreateAsync(host, null, static () => ValueTask.CompletedTask, Token);
		await using ResumeMonitor.Link link = new(host, authority, settings, Token);
		await link.LoginAsync(key, ClientPeer.USER, withKey: true);
		probe.Seen.Clear();

		SshMonitorAuthorize ask = new() { Kind = SshMonitorAuthorizeKind.ChannelOpen, ChannelType = "session" };

		await link.SendAsync(ask);
		_ = Assert.IsType<SshMonitorDone>(await link.ReadAsync());
		await link.SendAsync(ask);
		_ = Assert.IsType<SshMonitorRefused>(await link.ReadAsync());
		Assert.Equal(2, probe.Seen.Count);
	}

	[Fact]
	[Trait("Case", "TC-MWREQ-036")]
	public async Task AHandlerOfItsOwnForSession_PassesMiddlewareOncePerOpen()
	{
		Probe<SshRequestMiddlewareContext> probe = new();
		await using PinnedServer server = await PinnedServer.StartAsync(builder =>
		{
			builder.AddProbe(probe);
			builder.Services.AddSingleton<ISshChannelHandler>(new OwnSession());
			SeparatedTestServers.Separate(builder.Services);
		}, cancellationToken: Token);
		ClientPeer client = await server.LoginAsync(Token);
		probe.Seen.Clear();
		server.Trail.Clear();

		for (int open = 1; open <= 2; open++)
		{
			await using ISshChannel session = await client.Connection.OpenChannelAsync("session", cancellationToken: Token);
			Assert.Equal(open, probe.Seen.Count);
		}

		Assert.Equal(2, server.Trail.All.Count(static text => text == "asked open session"));
	}

	private static bool IsRefusable(SshServerContext context) => context is SshCommandMiddlewareContext or SshForwardingMiddlewareContext;

	// One of each request; the refused one is asked for and fails, and with none refused the sessions resume too.
	private static async Task<(IReadOnlyList<string> Asked, IReadOnlyList<string> Events)> RunAsync(bool separated, string? refused, CancellationToken cancellationToken = default)
	{
		Probe<SshServerContext> probe = new()
		{
			Refuses = context => (refused is not null && context is SshRequestMiddlewareContext request && request.Name == refused)
				|| (refused == "exec" && context is SshCommandMiddlewareContext),
		};
		await using PinnedServer server = await PinnedServer.StartAsync(builder =>
		{
			builder.AddProbe(probe);
			builder.AddSessionResumeServer(ServerHost.OWNER);
			builder.Services.AddSingleton<ISshGlobalRequestHandler>(new Granting());
			builder.Services.AddSingleton<ISshChannelRequestHandler>(new NotedRequest("session", NOTE, static () => { }));
			builder.Services.AddSingleton<ISshSubsystem>(new Accepting());

			if (separated)
			{
				SeparatedTestServers.Separate(builder.Services);
			}
		}, cancellationToken: cancellationToken);
		(ISshConnection connection, InMemoryCarrier _) = await server.ResumingAsync(cancellationToken: cancellationToken);
		bool Passes(string name) => name != refused;

		await using ISshChannel session = await connection.OpenChannelAsync("session", cancellationToken: cancellationToken);
		Assert.Equal(Passes("exec"), await session.SendRequestAsync(SshSessionRequests.Command("date"), cancellationToken));
		await using ISshChannel noted = await connection.OpenChannelAsync("session", cancellationToken: cancellationToken);
		Assert.Equal(Passes(NOTE), await noted.SendRequestAsync(new SshRequest(NOTE, default, WantReply: true), cancellationToken));
		Assert.Equal(Passes(PING), (await connection.SendGlobalRequestAsync(new SshRequest(PING, default, WantReply: true), cancellationToken)).Succeeded);
		await using ISshChannel subsystem = await connection.OpenChannelAsync("session", cancellationToken: cancellationToken);
		Assert.Equal(Passes("subsystem"), await subsystem.SendRequestAsync(SshSessionRequests.Subsystem(SUBSYSTEM), cancellationToken));

		if (Passes("direct-tcpip"))
		{
			await using ISshChannel forwarded = await Forward.ConnectAsync(connection, cancellationToken: cancellationToken);
		}
		else
		{
			_ = await Assert.ThrowsAsync<SshChannelOpenException>(() => Forward.ConnectAsync(connection, cancellationToken: cancellationToken));
			Assert.Empty(server.Network.Dialled);
		}

		Assert.Equal(Passes("tcpip-forward"), await Forward.ListenAsync(connection, cancellationToken: cancellationToken));

		if (refused is null)
		{
			await ResumeAsync(server, cancellationToken);
		}

		return (
			[.. probe.Seen.Select(static context => Described(context))],
			[.. server.Trail.All.Where(static text => _compared.Any(prefix => text.StartsWith(prefix, StringComparison.Ordinal)))]);
	}

	private static string Described(SshServerContext context) =>
		context.GetType().Name["Ssh".Length..^"MiddlewareContext".Length] + " " + (context as SshRequestMiddlewareContext)?.Name;

	private static async Task ResumeAsync(PinnedServer server, CancellationToken cancellationToken = default)
	{
		(ISshConnection held, InMemoryCarrier carrier) = await server.ResumingAsync(cancellationToken: cancellationToken);
		ISshChannel resumable = await OpenResumedAsync(held, new PeerDataWriter().WriteByte(0).WriteUInt32(REPLAY).ToArray(), cancellationToken);
		byte[] secret = new PeerDataReader(resumable.PeerData).ReadString().ToArray();
		Assert.True(await resumable.SendRequestAsync(SshSessionRequests.Command("sleep"), cancellationToken));
		carrier.Abort();
		await Waiting.UntilAsync(() => server.Trail.Events.Contains("session-held"), cancellationToken);

		(ISshConnection attaching, InMemoryCarrier _) = await server.ResumingAsync(cancellationToken: cancellationToken);
		await using ISshChannel attached = await OpenResumedAsync(
			attaching,
			new PeerDataWriter().WriteByte(1).WriteUInt32(1).WriteString(secret).WriteString(RandomNumberGenerator.GetBytes(32)).WriteUInt64(0).ToArray(), cancellationToken);
		await Waiting.UntilAsync(() => server.Trail.Events.Contains("session-attached"), cancellationToken);
	}

	private static async Task<ISshChannel> OpenResumedAsync(ISshConnection connection, byte[] data, CancellationToken cancellationToken = default) => await connection.OpenChannelAsync(
		SshResumeNames.EXTENSION,
		new SshChannelOptions { Data = data, WindowSize = REPLAY, IsSession = true },
		cancellationToken);

	private sealed class OwnSession : ISshServerSessionChannelHandler
	{
		public string ChannelType => "session";

		public async ValueTask HandleAsync(ISshChannelOpenRequest request, CancellationToken cancellationToken = default)
		{
			await using ISshChannel channel = await request.AcceptAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
		}
	}

	private sealed class Anyone : ISshPublicKeyVerifier
	{
		public ValueTask<SshPublicKeyVerification> VerifyAsync(SshPublicKeyAttempt attempt, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshPublicKeyVerification { Accepted = true });
	}

	// Accounts need root to serve a connection, so the monitor is driven by hand, up to an open session.
	private sealed class AccountsMonitor : IAsyncDisposable
	{
		private readonly IAsyncDisposable[] _owned;
		private readonly IDisposable[] _keys;

		private AccountsMonitor(SshServerConnection host, ResumeMonitor.Link link, Trail trail, uint session, IAsyncDisposable[] owned, IDisposable[] keys)
		{
			(Host, Link, Trail, Session, _owned, _keys) = (host, link, trail, session, owned, keys);
		}

		public SshServerConnection Host { get; }

		public ResumeMonitor.Link Link { get; }

		public Trail Trail { get; }

		public uint Session { get; }

		public static async Task<AccountsMonitor> StartAsync(Probe<SshServerContext> probe, Action<ISshServerBuilder>? extra, CancellationToken cancellationToken = default)
		{
			Trail trail = new();
			SshEcdsaPrivateKey hostKey = new(ECDsa.Create(ECCurve.NamedCurves.nistP256));
			TestKey key = TestKey.Ecdsa();
			Accounts accounts = new();
			ServiceCollection services = new();
			ISshServerBuilder builder = services.AddSshServer("accounts");
			builder.AddHostKey(ServerHost.OWNER, "test", hostKey);
			builder.UseCommandHandler(ServerHost.OWNER, new TestCommands());
			builder.AddAuthorizationPolicy(ServerHost.OWNER, "trail", trail);
			builder.ConfigureGovernance(governance => governance.AddAuditSink(ServerHost.OWNER, "trail", trail));
			builder.ConfigureForwarding(forwarding =>
			{
				_ = forwarding.AddTcpForwarding(ServerHost.OWNER);
				_ = forwarding.AddForwardingPolicy(ServerHost.OWNER, "trail", trail);
			});
			builder.AddProbe(probe);
			extra?.Invoke(builder);

			foreach ((string request, string protocol) in new[] { (AGENT, "agent"), (X11, "x11") })
			{
				builder.Services.AddKeyedSingleton<ISshChannelRequestHandler>("accounts", new NotedRequest("session", request, static () => { }));
				builder.Services.AddKeyedSingleton<ISshAccountForwarding>("accounts", new Endpoint(request, protocol));
			}

			builder.Services.AddKeyedSingleton<ISshAccountProvider>("accounts", accounts);
			builder.Services.AddKeyedSingleton<ISshAccountPolicy>("accounts", accounts);
			ServiceProvider provider = services.BuildServiceProvider();
			SshServerSettings settings = SshServerSettings.Resolve(provider, "accounts");
			settings.Registry.KeyExchanges.Add(new DispatcherTests.PlainExchange(settings.Registry.KeyExchanges[0].Hash));
			SshServerConnection host = new(settings, remoteEndPoint: null, new SshRefusalRecords(settings.Audit, settings.TimeProvider, settings.Logger))
			{
				Detached = new SshServerDetachedSessions(static () => true),
				Retain = static () => new Kept(),
			};
			ISshServerAuthority authority = await new SshInProcessAuthorityFactory().CreateAsync(host, null, static () => ValueTask.CompletedTask, cancellationToken);
			ResumeMonitor.Link link = new(host, authority, settings, cancellationToken);
			await link.LoginAsync(key, ClientPeer.USER, withKey: false);
			await link.SendAsync(new SshMonitorOpenSession());
			uint session = Assert.IsType<SshMonitorOpened>(await link.ReadAsync()).Id;

			return new AccountsMonitor(host, link, trail, session, [link, provider], [key, hostKey]);
		}

		public async ValueTask DisposeAsync()
		{
			foreach (IAsyncDisposable owned in _owned)
			{
				await owned.DisposeAsync();
			}

			foreach (IDisposable key in _keys)
			{
				key.Dispose();
			}
		}
	}

	private sealed class Held(string request) : ISshAuthorizationPolicy
	{
		public TaskCompletionSource Asked { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public async ValueTask<SshAuthorizationDecision> AuthorizeAsync(SshAuthorizationRequest asked, CancellationToken cancellationToken = default)
		{
			if (asked.RequestName == request)
			{
				Asked.SetResult();
				await Release.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
			}

			return SshAuthorizationDecision.Allow;
		}
	}

	private sealed class Kept : IAsyncDisposable
	{
		public ValueTask DisposeAsync() => ValueTask.CompletedTask;
	}

	private sealed class Endpoint(string request, string protocol) : ISshAccountForwarding
	{
		public string RequestName => request;

		public string ProtocolName => protocol;

		public bool TryRead(ReadOnlyMemory<byte> data, [NotNullWhen(true)] out SshAccountForwardingRequest? request)
		{
			request = new SshAccountForwardingRequest
			{
				Binding = new SshForwardingEndpoint(string.Empty, 0),
				ChannelType = protocol,
				IsAnswer = static _ => false,
				Variables = static _ => new Dictionary<string, string>(StringComparer.Ordinal),
				OpenData = static _ => [],
			};

			return true;
		}
	}

	private sealed class Accounts : ISshAccountProvider, ISshAccountPolicy, ISshAccountLogin
	{
		public TimeSpan MinimumRefusalTime => TimeSpan.Zero;

		public ValueTask<SshAccount?> FindAsync(string userName, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<SshAccount?>(new SshAccount { Name = userName, Id = "1000", HomeDirectory = "/", Shell = "/bin/sh", Groups = [] });

		public ISshAccountLogin BeginLogin() => this;

		public ValueTask<SshPasswordVerification> VerifyAsync(SshPasswordAttempt attempt, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshPasswordVerification { Status = SshPasswordStatus.Accepted });

		public ValueTask<SshPasswordVerification> ChangeAsync(SshPasswordAttempt attempt, ReadOnlyMemory<char> newPassword, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshPasswordVerification { Status = SshPasswordStatus.Rejected });

		public ValueTask<string?> FindRefusalAsync(SshAuthenticatedUser user, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<string?>(null);

		public ValueTask DisposeAsync() => ValueTask.CompletedTask;
	}

	private sealed class Granting : ISshGlobalRequestHandler
	{
		public string RequestName => PING;

		public ValueTask<SshRequestReply> HandleAsync(ISshConnection connection, SshRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshRequestReply(Succeeded: true, Data: default));
	}

	private sealed class Accepting : ISshSubsystem
	{
		public string Name => SUBSYSTEM;

		public async ValueTask RunAsync(ISshSubsystemRequest request, CancellationToken cancellationToken = default)
		{
			await using ISshChannel channel = await request.AcceptAsync(cancellationToken).ConfigureAwait(false);
			await channel.Closed.ConfigureAwait(false);
		}
	}
}
