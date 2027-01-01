// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

// Specification: none (GoldBull design).

using System.Security.Cryptography;

using GoldBull.Ssh.Audit;
using GoldBull.Ssh.Middleware;
using GoldBull.Ssh.Protocol.Connection;
using GoldBull.Ssh.Server.Accounts;
using GoldBull.Ssh.Server.Authentication;
using GoldBull.Ssh.Server.Authority;
using GoldBull.Ssh.Server.Doubles;
using GoldBull.Ssh.Server.Features;
using GoldBull.Ssh.Server.Hosting;
using GoldBull.Ssh.Server.TestKit;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Server.Middleware;

/// <summary>The middleware of logins, commands, shells and subsystems.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Doubles live as long as the server of the test.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FeatureMiddlewareTests : IDisposable
{
	private const string SUBSYSTEM = "tool@tests.invalid";
	private static readonly SshTerminalRequest _terminal = new() { Type = "xterm", Size = new SshTerminalSize(80, 24, 0, 0), Modes = [] };

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private readonly Probe<SshLoginMiddlewareContext> _logins = new();
	private readonly Probe<SshCommandMiddlewareContext> _commands = new();
	private readonly Probe<SshShellMiddlewareContext> _shells = new();
	private readonly Probe<SshSubsystemMiddlewareContext> _subsystems = new();

	public FeatureMiddlewareTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	[Fact]
	[Trait("Case", "TC-MWREQ-010")]
	public async Task ALogin_IsAskedOnce_AfterEveryMethod_WithTheUserAndTheMethods()
	{
		await using PinnedServer server = await StartAsync(builder => builder.Requiring(Requirements.Sequence("publickey", "password")), cancellationToken: Token);
		using TestKey key = TestKey.Ecdsa();
		await using ClientPeer client = await ClientPeer.HandshakeAsync(server.Host.Listener.Connect(PinnedServer.Source), Token);

		Assert.Equal(SshMessageNumbers.USERAUTH_FAILURE, (await client.PublicKeyAsync(ClientPeer.USER, key, Token)).Number);
		Assert.Empty(_logins.Seen);
		Assert.True(await client.TryPasswordAsync(ClientPeer.USER, ServerHost.PASSWORD, Token));

		SshLoginMiddlewareContext login = Assert.Single(_logins.Seen);
		Assert.Equal(ClientPeer.USER, login.User.UserName);
		Assert.Equal(["publickey", "password"], login.Methods);
	}

	[Theory]
	[InlineData("wrong-password")]
	[InlineData("query")]
	[InlineData("partial")]
	[InlineData("policy")]
	[Trait("Case", "TC-MWREQ-011")]
	public async Task ALoginThatIsNotCompleteAndAllowed_IsNotAsked(string attempt)
	{
		await using PinnedServer server = await StartAsync(attempt == "partial"
			? builder => builder.Requiring(Requirements.Sequence("publickey", "password"))
			: null, cancellationToken: Token);
		server.Trail.Decides = static request => request.Kind == SshAuthorizationKind.Login && request.User.UserName == "denied"
			? SshAuthorizationDecision.Deny
			: SshAuthorizationDecision.Allow;
		using TestKey key = TestKey.Ecdsa();
		await using ClientPeer client = await ClientPeer.HandshakeAsync(server.Host.Listener.Connect(PinnedServer.Source), Token);

		switch (attempt)
		{
			case "wrong-password":
				Assert.False(await client.TryPasswordAsync(ClientPeer.USER, "nope", Token));
				break;
			case "query":
				// A query carries the key and no signature.
				byte[] query = new PeerDataWriter().WriteByte(0).WriteString(key.Algorithm).WriteString(key.Blob).ToArray();
				_ = await client.AuthenticateAsync(ClientPeer.USER, "publickey", query, Token);
				break;
			case "partial":
				_ = await client.PublicKeyAsync(ClientPeer.USER, key, Token);
				break;
			default:
				Assert.False(await client.TryPasswordAsync("denied", ServerHost.PASSWORD, Token));
				break;
		}

		Assert.Empty(_logins.Seen);
	}

	// Accounts need a separated server with root to serve, so the authentication of the settings is run by itself.
	[Fact]
	[Trait("Case", "TC-MWREQ-012")]
	public async Task ARefusedLogin_IsDeniedCountedAndOpensNoAccountSession()
	{
		Trail trail = new();
		Accounts accounts = new();
		Counting guard = new();
		_logins.Refuses = static _ => true;
		using SshEcdsaPrivateKey hostKey = new(ECDsa.Create(ECCurve.NamedCurves.nistP256));
		ServiceCollection services = new();
		ISshServerBuilder builder = services.AddSshServer("accounts");
		builder.AddHostKey(ServerHost.OWNER, "test", hostKey);
		builder.AddAuthorizationPolicy(ServerHost.OWNER, "trail", trail);
		builder.ConfigureGovernance(governance => governance.AddAuditSink(ServerHost.OWNER, "trail", trail));
		builder.UseAttemptGuard(ServerHost.OWNER, guard);
		builder.AddProbe(_logins);
		builder.Services.AddKeyedSingleton<ISshAccountProvider>("accounts", accounts);
		builder.Services.AddKeyedSingleton<ISshAccountPolicy>("accounts", accounts);
		await using ServiceProvider provider = services.BuildServiceProvider();
		SshServerSettings settings = SshServerSettings.Resolve(provider, "accounts");
		SshServerConnection connection = new(settings, PinnedServer.Source, new SshRefusalRecords(settings.Audit, settings.TimeProvider, settings.Logger))
		{
			Detached = new SshServerDetachedSessions(static () => true),
			Retain = static () => new Kept(),
		};
		(InMemoryCarrier near, InMemoryCarrier far) = InMemoryCarrier.CreatePair();
		using CancellationTokenSource over = CancellationTokenSource.CreateLinkedTokenSource(Token);
		await using ISshAccountLogin login = settings.Authentication.BeginAccountLogin()!;
		// Started before the client, whose handshake ends with the answer to its service request.
		Task authenticating = Task.Run(
			async () =>
			{
				await using SshTransport transport = await SshTransport.AcceptAsync(far, new SshServerTransportOptions { Registry = settings.Registry, HostKeys = [hostKey] }, over.Token);
				_ = await settings.Authentication.RunAsync(
					new SshTransportConversation(transport),
					new SshAuthenticationBinding(PinnedServer.Source, transport.Registry, () => transport.Protection, transport.SessionId, transport.KeyExchangeState, login)
					{
						PassLogin = (user, token) => SshServerRequestPipeline.PassLoginAsync(connection, user, token),
					},
					accepted: null,
					settings.Audit,
					over.Token);
			},
			over.Token);
		await using ClientPeer client = await ClientPeer.HandshakeAsync(near, Token);

		SshMessage answer = await client.PasswordAsync(ClientPeer.USER, ServerHost.PASSWORD, Token);

		Assert.Equal(SshMessageNumbers.USERAUTH_FAILURE, answer.Number);
		SshAuditEvent refusal = Assert.Single(trail.Refusals());
		Assert.Equal("login", refusal.Action);
		Assert.Contains("authentication Failure", trail.Events);
		Assert.Equal(SshServerAuthenticationDecision.Rejected, Assert.Single(guard.Decisions));
		Assert.Equal(0, accounts.Opened);
		await over.CancelAsync();
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => authenticating);
	}

	[Fact]
	[Trait("Case", "TC-MWREQ-013")]
	public async Task ALoginMiddlewareThatHangs_EndsWithTheTimeOfTheAuthentication()
	{
		TaskCompletionSource asked = new(TaskCreationOptions.RunContinuationsAsynchronously);
		TaskCompletionSource cancelled = new(TaskCreationOptions.RunContinuationsAsynchronously);
		_logins.Behaves = async (_, _, token) =>
		{
			await using CancellationTokenRegistration registration = token.Register(cancelled.SetResult);
			asked.SetResult();
			await cancelled.Task.ConfigureAwait(false);
		};
		await using PinnedServer server = await StartAsync(builder => builder.ConfigureTransport(static transport =>
			transport.UpdateLimits(ServerHost.OWNER, static limits => limits.AuthenticationTimeout = TimeSpan.FromSeconds(10))), cancellationToken: Token);
		await using ClientPeer client = await ClientPeer.HandshakeAsync(server.Host.Listener.Connect(PinnedServer.Source), Token);
		Task<bool> login = client.TryPasswordAsync(ClientPeer.USER, ServerHost.PASSWORD, Token);
		await asked.Task.WaitAsync(Token);

		server.Time.Advance(TimeSpan.FromSeconds(10));

		await cancelled.Task.WaitAsync(Token);
		_ = await Assert.ThrowsAnyAsync<Exception>(async () => Assert.False(await login));
		Assert.DoesNotContain("authentication", server.Trail.Events);
	}

	[Fact]
	[Trait("Case", "TC-MWREQ-014")]
	public async Task ACommand_IsSeenWithItsTerminal()
	{
		await using PinnedServer server = await StartAsync(cancellationToken: Token);
		ClientPeer client = await server.LoginAsync(Token);
		await using ISshChannel session = await client.Connection.OpenChannelAsync("session", cancellationToken: Token);

		Assert.True(await session.SendRequestAsync(SshSessionRequests.PseudoTerminal(_terminal), Token));
		Assert.True(await session.SendRequestAsync(SshSessionRequests.Command("date"), Token));

		SshCommandMiddlewareContext command = Assert.Single(_commands.Seen);
		Assert.Equal("date", command.Command);
		Assert.False(command.Forced);
		Assert.Equal("xterm", command.Terminal?.Type);
		Assert.Empty(_shells.Seen);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-MWREQ-015")]
	public async Task AForcedCommand_IsWhatIsSeen(bool refuse)
	{
		_commands.Refuses = _ => refuse;
		await using PinnedServer server = await StartAsync(cancellationToken: Token);
		ClientPeer client = await server.LoginWithKeyAsync([("command-override", "backup")], Token);
		await using ISshChannel exec = await client.Connection.OpenChannelAsync("session", cancellationToken: Token);
		await using ISshChannel shell = await client.Connection.OpenChannelAsync("session", cancellationToken: Token);

		Assert.Equal(!refuse, await exec.SendRequestAsync(SshSessionRequests.Command("date"), Token));
		Assert.Equal(!refuse, await shell.SendRequestAsync(SshSessionRequests.Shell(), Token));

		Assert.Equal(["backup True", "backup True"], _commands.Seen.Select(static seen => $"{seen.Command} {seen.Forced}"));
		Assert.Empty(_shells.Seen);
		Assert.Equal(refuse ? 0 : 2, server.Trail.Events.Count(static text => text.StartsWith("command/forced", StringComparison.Ordinal)));
		Assert.Equal(refuse ? 0 : 2, server.Handlers.Started.Count);
	}

	[Fact]
	[Trait("Case", "TC-MWREQ-016")]
	public async Task AShell_IsSeenWithItsTerminalAndEnvironment()
	{
		await using PinnedServer server = await StartAsync(cancellationToken: Token);
		ClientPeer client = await server.LoginAsync(Token);
		await using ISshChannel session = await client.Connection.OpenChannelAsync("session", cancellationToken: Token);

		Assert.True(await session.SendRequestAsync(SshSessionRequests.EnvironmentVariable("LANG", "C"), Token));
		Assert.True(await session.SendRequestAsync(SshSessionRequests.PseudoTerminal(_terminal), Token));
		Assert.True(await session.SendRequestAsync(SshSessionRequests.Shell(), Token));

		SshShellMiddlewareContext shell = Assert.Single(_shells.Seen);
		Assert.Equal("xterm", shell.Terminal?.Type);
		Assert.Equal("C", shell.Environment["LANG"]);
		Assert.Empty(_commands.Seen);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-MWREQ-017")]
	public async Task ASubsystem_IsSeenWithItsName(bool refuse)
	{
		ConcurrentQueue<string> ran = new();
		_subsystems.Refuses = _ => refuse;
		await using PinnedServer server = await StartAsync(builder => _ = builder.Services
			.AddSingleton<ISshSubsystem>(new Tool(SUBSYSTEM, ran))
			.AddSingleton<ISshSubsystem>(new Tool("sftp", ran)), cancellationToken: Token);
		ClientPeer client = await server.LoginAsync(Token);

		foreach (string name in new[] { SUBSYSTEM, "sftp" })
		{
			await using ISshChannel session = await client.Connection.OpenChannelAsync("session", cancellationToken: Token);
			Assert.Equal(!refuse, await session.SendRequestAsync(SshSessionRequests.Subsystem(name), Token));
		}

		Assert.Equal([SUBSYSTEM, "sftp"], _subsystems.Seen.Select(static seen => seen.SubsystemName));
		// A consumer's subsystem and handler run in the network process, where the test does not see them.
		Assert.Equal(refuse || SeparatedTestServers.Asked ? 0 : 2, ran.Count);
		Assert.Equal(refuse ? 0 : 2, server.Trail.Events.Count(static text => text.StartsWith("subsystem", StringComparison.Ordinal)));
	}

	[Fact]
	[Trait("Case", "TC-MWREQ-018")]
	public async Task FeatureMiddleware_SeesItsOwnFeature_AfterTheRequestMiddleware()
	{
		ConcurrentQueue<string> order = new();
		Probe<SshRequestMiddlewareContext> requests = new() { Behaves = Noting<SshRequestMiddlewareContext>("request", order) };
		_logins.Behaves = Noting<SshLoginMiddlewareContext>("login", order);
		_commands.Behaves = Noting<SshCommandMiddlewareContext>("command", order);
		_shells.Behaves = Noting<SshShellMiddlewareContext>("shell", order);
		_subsystems.Behaves = Noting<SshSubsystemMiddlewareContext>("subsystem", order);
		Probe<SshForwardingMiddlewareContext> forwardings = new() { Behaves = Noting<SshForwardingMiddlewareContext>("forwarding", order) };
		Probe<SshResumeMiddlewareContext> resumes = new() { Behaves = Noting<SshResumeMiddlewareContext>("resume", order) };
		await using PinnedServer server = await PinnedServer.StartAsync(
			builder =>
			{
				builder.AddProbe(requests, "request");
				AddFeatures(builder);
				builder.AddProbe(forwardings, "forwarding").AddProbe(resumes, "resume");
				_ = builder.Services.AddSingleton<ISshSubsystem>(new Tool(SUBSYSTEM, new ConcurrentQueue<string>()));
			},
			cancellationToken: Token);
		ClientPeer client = await server.LoginAsync(Token);
		await using ISshChannel exec = await client.Connection.OpenChannelAsync("session", cancellationToken: Token);
		await using ISshChannel shell = await client.Connection.OpenChannelAsync("session", cancellationToken: Token);
		await using ISshChannel subsystem = await client.Connection.OpenChannelAsync("session", cancellationToken: Token);
		order.Clear();

		Assert.True(await exec.SendRequestAsync(SshSessionRequests.Command("date"), Token));
		Assert.True(await shell.SendRequestAsync(SshSessionRequests.Shell(), Token));
		Assert.True(await subsystem.SendRequestAsync(SshSessionRequests.Subsystem(SUBSYSTEM), Token));
		await using ISshChannel forwarded = await Forward.ConnectAsync(client.Connection, cancellationToken: Token);

		Assert.Equal(
			["request", "command", "request", "shell", "request", "subsystem", "request", "forwarding"],
			order);
		Assert.Single(_logins.Seen);
		Assert.Single(_commands.Seen);
		Assert.Single(_shells.Seen);
		Assert.Single(_subsystems.Seen);
		Assert.Single(forwardings.Seen);
		Assert.Empty(resumes.Seen);
	}

	[Fact]
	[Trait("Case", "TC-MWREQ-019")]
	public async Task ItemsOfALogin_ReachTheCommandsOfItsOwnConnection()
	{
		int connections = 0;
		_logins.Behaves = (context, next, token) =>
		{
			context.Items.Set("connection", Interlocked.Increment(ref connections));

			return next(context, token);
		};
		ConcurrentQueue<object?> seen = new();
		_commands.Behaves = (context, next, token) =>
		{
			_ = context.Items.TryGetValue("connection", out object? value);
			seen.Enqueue(value);

			return next(context, token);
		};
		await using PinnedServer server = await StartAsync(cancellationToken: Token);

		foreach (ClientPeer client in new[] { await server.LoginAsync(Token), await server.LoginAsync(Token) })
		{
			await using ISshChannel session = await client.Connection.OpenChannelAsync("session", cancellationToken: Token);
			Assert.True(await session.SendRequestAsync(SshSessionRequests.Command("date"), Token));
		}

		Assert.Equal([1, 2], seen);
	}

	[Fact]
	[Trait("Case", "TC-MWREQ-020")]
	public async Task Items_DoNotChangeADecision()
	{
		_logins.Behaves = static (context, next, token) =>
		{
			context.Items.Set("allow", true);
			context.Items.Set("reboot", "allowed");

			return next(context, token);
		};
		await using PinnedServer server = await StartAsync(cancellationToken: Token);
		server.Trail.Decides = static request => request.Target == "reboot" ? SshAuthorizationDecision.Deny : SshAuthorizationDecision.Allow;
		ClientPeer client = await server.LoginAsync(Token);
		await using ISshChannel session = await client.Connection.OpenChannelAsync("session", cancellationToken: Token);

		Assert.False(await session.SendRequestAsync(SshSessionRequests.Command("reboot"), Token));
		Assert.Empty(server.Handlers.Started);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-MWREQ-021")]
	public async Task AConsumerCommandHandler_IsGuardedByTheCommandMiddleware(bool refuse)
	{
		int handled = 0;
		_commands.Refuses = _ => refuse;
		await using PinnedServer server = await PinnedServer.StartAsync(
			builder =>
			{
				AddFeatures(builder);
				_ = builder.Services.AddSingleton<ISshChannelRequestHandler>(new NotedRequest("session", "exec", () => handled++));
			},
			programs: false,
			cancellationToken: Token);
		ClientPeer client = await server.LoginAsync(Token);
		await using ISshChannel session = await client.Connection.OpenChannelAsync("session", cancellationToken: Token);

		Assert.Equal(!refuse, await session.SendRequestAsync(SshSessionRequests.Command("date"), Token));

		Assert.Equal("date", Assert.Single(_commands.Seen).Command);
		Assert.Equal(refuse || SeparatedTestServers.Asked ? 0 : 1, handled);
		Assert.Equal(refuse ? 0 : 1, server.Trail.Events.Count(static text => text.StartsWith("command", StringComparison.Ordinal)));
	}

	private static Func<TContext, SshMiddlewareNext<TContext>, CancellationToken, ValueTask> Noting<TContext>(string name, ConcurrentQueue<string> order)
		where TContext : SshServerContext =>
		(context, next, token) =>
		{
			order.Enqueue(name);

			return next(context, token);
		};

	private void AddFeatures(ISshServerBuilder builder) => builder
		.AddProbe(_logins, "login")
		.AddProbe(_commands)
		.AddProbe(_shells, "shell")
		.AddProbe(_subsystems, "subsystem");

	private Task<PinnedServer> StartAsync(Action<ISshServerBuilder>? configure = null, CancellationToken cancellationToken = default) => PinnedServer.StartAsync(
		builder =>
		{
			AddFeatures(builder);
			configure?.Invoke(builder);
		},
		cancellationToken: cancellationToken);

	private sealed class Kept : IAsyncDisposable
	{
		public ValueTask DisposeAsync() => ValueTask.CompletedTask;
	}

	private sealed class Counting : ISshAttemptGuard
	{
		public ConcurrentQueue<SshServerAuthenticationDecision> Decisions { get; } = new();

		public ValueTask<SshAttemptVerdict> CheckAsync(SshAuthenticationAttempt attempt, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshAttemptVerdict(true, TimeSpan.Zero));

		public ValueTask RecordAsync(SshAuthenticationAttempt attempt, SshServerAuthenticationDecision decision, CancellationToken cancellationToken = default)
		{
			Decisions.Enqueue(decision);

			return ValueTask.CompletedTask;
		}
	}

	private sealed class Accounts : ISshAccountProvider, ISshAccountPolicy, ISshAccountLogin
	{
		public int Opened;

		public TimeSpan MinimumRefusalTime => TimeSpan.Zero;

		public ValueTask<SshAccount?> FindAsync(string userName, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<SshAccount?>(new SshAccount { Name = userName, Id = "1000", HomeDirectory = "/", Shell = "/bin/sh", Groups = [] });

		public ISshAccountLogin BeginLogin() => this;

		public ValueTask<SshPasswordVerification> VerifyAsync(SshPasswordAttempt attempt, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshPasswordVerification { Status = SshPasswordStatus.Accepted });

		public ValueTask<SshPasswordVerification> ChangeAsync(SshPasswordAttempt attempt, ReadOnlyMemory<char> newPassword, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshPasswordVerification { Status = SshPasswordStatus.Rejected });

		public ValueTask<string?> FindRefusalAsync(SshAuthenticatedUser user, CancellationToken cancellationToken = default)
		{
			_ = Interlocked.Increment(ref Opened);

			return ValueTask.FromResult<string?>(null);
		}

		public ValueTask DisposeAsync() => ValueTask.CompletedTask;
	}

	private sealed class Tool(string name, ConcurrentQueue<string> ran) : ISshSubsystem
	{
		public string Name => name;

		public async ValueTask RunAsync(ISshSubsystemRequest request, CancellationToken cancellationToken = default)
		{
			ran.Enqueue(name);
			await using ISshChannel channel = await request.AcceptAsync(cancellationToken).ConfigureAwait(false);
			await channel.Closed.ConfigureAwait(false);
		}
	}
}
