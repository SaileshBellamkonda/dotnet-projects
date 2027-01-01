// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

// Specification: none (GoldBull design).

using System.Security.Cryptography;

using GoldBull.Ssh.Resume.Server;
using GoldBull.Ssh.Server.Accounts;
using GoldBull.Ssh.Server.Authentication;
using GoldBull.Ssh.Server.Authority;
using GoldBull.Ssh.Server.Doubles;
using GoldBull.Ssh.Server.Features;
using GoldBull.Ssh.Server.Hosting;
using GoldBull.Ssh.Server.Separation;
using GoldBull.Ssh.Server.Separation.Protocol;
using GoldBull.Ssh.Server.TestKit;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Server.Middleware;

/// <summary>
/// Which check of a server with no middleware refuses first, which later checks are then not asked and what the refusal
/// leaves in the audit trail.
/// </summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Keys and doubles live as long as the server of the test.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RefusalOrderTests : IDisposable
{
	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public RefusalOrderTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	[Fact]
	[Trait("Case", "TC-MWPIN-001")]
	public async Task Draining_RefusesANewSession_BeforeThePolicyAndTheApprover()
	{
		await using PinnedServer server = await PinnedServer.StartAsync(cancellationToken: Token);
		ClientPeer client = await server.LoginAsync(Token);
		server.Trail.Decides = static _ => SshAuthorizationDecision.RequireApproval;
		await server.DrainAsync(Token);

		SshChannelOpenException refused = await Assert.ThrowsAsync<SshChannelOpenException>(
			async () => await client.Connection.OpenChannelAsync("session", cancellationToken: Token));

		Assert.Equal(SshChannelOpenFailureReason.AdministrativelyProhibited, refused.FailureReason);
		Assert.Empty(server.Trail.All);
	}

	// A drain through the server's control ends what is held, so the monitor is driven by hand and only its connection drains.
	[Fact]
	[Trait("Case", "TC-MWPIN-002")]
	public async Task Draining_MakesAnAttachToBeTriedLater_AndKeepsTheSessionHeld()
	{
		Trail trail = new();
		using SshEcdsaPrivateKey hostKey = new(ECDsa.Create(ECCurve.NamedCurves.nistP256));
		using TestKey key = TestKey.Ecdsa();
		ServiceCollection services = new();
		ISshServerBuilder builder = services.AddSshServer("monitor");
		builder.AddHostKey(ServerHost.OWNER, "test", hostKey);
		builder.UsePasswordVerifier(ServerHost.OWNER, new ServerHost.AnyUserPassword());
		builder.UseCommandHandler(ServerHost.OWNER, new TestCommands());
		builder.AddAuthorizationPolicy(ServerHost.OWNER, "trail", trail);
		builder.ConfigureGovernance(governance => governance.AddAuditSink(ServerHost.OWNER, "trail", trail));
		builder.AddSessionResumeServer(ServerHost.OWNER);
		await using ServiceProvider provider = services.BuildServiceProvider();
		SshServerSettings settings = SshServerSettings.Resolve(provider, "monitor");
		settings.Registry.KeyExchanges.Add(new DispatcherTests.PlainExchange(settings.Registry.KeyExchanges[0].Hash));
		SshServerDetachedSessions detached = new(static () => true);

		(SshServerConnection _, ResumeMonitor.Link first) = await ConnectMonitorAsync(settings, detached, key, Token);
		await using ResumeMonitor.Link firstLink = first;
		(uint _, byte[] secret) = await first.StartAsync();
		await first.SendAsync(new SshMonitorTransportLost());
		_ = Assert.IsType<SshMonitorDone>(await first.ReadAsync());
		await first.StopAsync();
		await Waiting.UntilAsync(() => detached.Held().Count == 1, Token);
		(SshServerConnection attaching, ResumeMonitor.Link second) = await ConnectMonitorAsync(settings, detached, key, Token);
		await using ResumeMonitor.Link secondLink = second;
		attaching.Drain();
		trail.Clear();

		SshMonitorRefused refused = Assert.IsType<SshMonitorRefused>(await second.AttachAsync(secret));

		Assert.Equal(SshMonitorRefusal.Shortage, refused.Reason);
		Assert.Single(detached.Held());
		Assert.Empty(trail.All);
		await detached.EndAsync(connectionId: null);
	}

	[Fact]
	[Trait("Case", "TC-MWPIN-003")]
	public async Task Draining_LeavesAnOpenSessionAndNewForwardingConnectsAlone()
	{
		await using PinnedServer server = await PinnedServer.StartAsync(cancellationToken: Token);
		ClientPeer client = await server.LoginAsync(Token);
		await using ISshChannel session = await client.Connection.OpenChannelAsync("session", cancellationToken: Token);
		await using ISshChannel before = await Forward.ConnectAsync(client.Connection, cancellationToken: Token);
		await server.DrainAsync(Token);

		Assert.True(await session.SendRequestAsync(SshSessionRequests.Command("date"), Token));
		await using ISshChannel after = await Forward.ConnectAsync(client.Connection, cancellationToken: Token);

		Assert.Equal("date", Assert.Single(server.Handlers.Started).Command);
		Assert.Equal(2, server.Network.Dialled.Count);
	}

	[Fact]
	[Trait("Case", "TC-MWPIN-004")]
	public async Task KeyRestriction_RefusesACommand_BeforeThePolicyAndTheApprover()
	{
		await using PinnedServer server = await PinnedServer.StartAsync(cancellationToken: Token);
		ClientPeer client = await server.LoginWithKeyAsync([("exec", "")], Token);
		server.Trail.Decides = static request => request.RequestName == "exec"
			? SshAuthorizationDecision.RequireApproval
			: SshAuthorizationDecision.Allow;
		await using ISshChannel session = await client.Connection.OpenChannelAsync("session", cancellationToken: Token);
		server.Trail.Clear();

		Assert.False(await session.SendRequestAsync(SshSessionRequests.Command("date"), Token));

		Assert.Equal(["policy-decision/exec date Denied"], server.Trail.All);
	}

	[Fact]
	[Trait("Case", "TC-MWPIN-005")]
	public async Task LimitingKey_RefusesAConsumerSessionHandler_BeforeThePolicyAndTheHandler()
	{
		Trail? trail = null;
		NotedChannels handler = new("session", () => trail!.Note("handled"));
		await using PinnedServer server = await PinnedServer.StartAsync(builder => builder.Services.AddSingleton<ISshChannelHandler>(handler), cancellationToken: Token);
		trail = server.Trail;
		ClientPeer client = await server.LoginWithKeyAsync([("exec", "")], Token);

		_ = await Assert.ThrowsAsync<SshChannelOpenException>(
			async () => await client.Connection.OpenChannelAsync("session", cancellationToken: Token));

		Assert.Equal(["policy-decision/channel-open session Denied"], server.Trail.All);
	}

	[Fact]
	[Trait("Case", "TC-MWPIN-006")]
	public async Task ForcedCommand_RefusesAConsumerExecHandler_BeforeThePolicyAndTheHandler()
	{
		Trail? trail = null;
		NotedRequest handler = new("session", "exec", () => trail!.Note("handled"));
		await using PinnedServer server = await PinnedServer.StartAsync(
			builder => builder.Services.AddSingleton<ISshChannelRequestHandler>(handler),
			programs: false,
			cancellationToken: Token);
		trail = server.Trail;
		ClientPeer client = await server.LoginWithKeyAsync([("command-override", "backup")], Token);
		await using ISshChannel session = await client.Connection.OpenChannelAsync("session", cancellationToken: Token);
		server.Trail.Clear();

		Assert.False(await session.SendRequestAsync(SshSessionRequests.Command("date"), Token));

		Assert.Equal(["policy-decision/exec date Denied"], server.Trail.All);
	}

	[Fact]
	[Trait("Case", "TC-MWPIN-007")]
	public async Task UnknownRequests_AreNeitherJudgedNorRecorded()
	{
		await using PinnedServer server = await PinnedServer.StartAsync(cancellationToken: Token);
		ClientPeer client = await server.LoginAsync(Token);
		await using ISshChannel session = await client.Connection.OpenChannelAsync("session", cancellationToken: Token);
		server.Trail.Clear();

		Assert.False(await session.SendRequestAsync(new SshRequest("made-up@tests.invalid", default, WantReply: true), Token));
		Assert.False((await client.Connection.SendGlobalRequestAsync(new SshRequest("made-up@tests.invalid", default, WantReply: true), Token)).Succeeded);

		Assert.Empty(server.Trail.All);
	}

	[Fact]
	[Trait("Case", "TC-MWPIN-008")]
	public async Task Approval_IsNotAskedWhereALaterPolicyDenies()
	{
		Trail? trail = null;
		SelectivePolicy denying = new(static _ => true);
		await using PinnedServer server = await PinnedServer.StartAsync(
			builder => builder.AddAuthorizationPolicy(ServerHost.OWNER, "second", new Noted(
				() => trail!.Note("second policy"),
				static request => request.RequestName == "exec" ? SshAuthorizationDecision.Deny : SshAuthorizationDecision.Abstain)),
			cancellationToken: Token);
		trail = server.Trail;
		ClientPeer client = await server.LoginAsync(Token);
		server.Trail.Decides = static request => request.RequestName == "exec"
			? SshAuthorizationDecision.RequireApproval
			: SshAuthorizationDecision.Allow;
		await using ISshChannel session = await client.Connection.OpenChannelAsync("session", cancellationToken: Token);
		server.Trail.Clear();

		Assert.False(await session.SendRequestAsync(SshSessionRequests.Command("date"), Token));

		Assert.Equal(["asked exec date", "second policy", "policy-decision/exec date Denied"], server.Trail.All);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[Trait("Case", "TC-MWPIN-010")]
	public async Task PolicyThatFailsOrAnswersNonsense_Denies(bool throws)
	{
		await using PinnedServer server = await PinnedServer.StartAsync(cancellationToken: Token);
		ClientPeer client = await server.LoginAsync(Token);
		await using ISshChannel session = await client.Connection.OpenChannelAsync("session", cancellationToken: Token);
		server.Trail.Clear();
		server.Trail.Decides = _ => throws ? throw new InvalidOperationException("The policy fails.") : (SshAuthorizationDecision)99;

		Assert.False(await session.SendRequestAsync(SshSessionRequests.Command("date"), Token));

		Assert.Equal(["asked exec date", "policy-decision/exec date Denied"], server.Trail.All);
		Assert.Empty(server.Handlers.Started);
	}

	// Accounts need a separated server with root to serve, so the authentication of the settings is run by itself.
	[Fact]
	[Trait("Case", "TC-MWPIN-011")]
	public async Task LoginThePolicyRefuses_IsRefusedBeforeTheAccountPolicy()
	{
		Trail trail = new() { Decides = static _ => SshAuthorizationDecision.Deny };
		using SshEcdsaPrivateKey hostKey = new(ECDsa.Create(ECCurve.NamedCurves.nistP256));
		ServiceCollection services = new();
		ISshServerBuilder builder = services.AddSshServer("accounts");
		builder.AddHostKey(ServerHost.OWNER, "test", hostKey);
		builder.AddAuthorizationPolicy(ServerHost.OWNER, "trail", trail);
		builder.ConfigureGovernance(governance => governance.AddAuditSink(ServerHost.OWNER, "trail", trail));
		builder.Services.AddKeyedSingleton<ISshAccountProvider>("accounts", new NotedAccounts(trail));
		builder.Services.AddKeyedSingleton<ISshAccountPolicy>("accounts", new NotedAccounts(trail));
		await using ServiceProvider provider = services.BuildServiceProvider();
		SshServerSettings settings = SshServerSettings.Resolve(provider, "accounts");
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
					new SshAuthenticationBinding(PinnedServer.Source, transport.Registry, () => transport.Protection, transport.SessionId, transport.KeyExchangeState, login),
					accepted: null,
					settings.Audit,
					over.Token);
			},
			over.Token);
		await using ClientPeer client = await ClientPeer.HandshakeAsync(near, Token);

		SshMessage answer = await client.PasswordAsync(ClientPeer.USER, ServerHost.PASSWORD, Token);

		Assert.Equal(SshMessageNumbers.USERAUTH_FAILURE, answer.Number);
		Assert.Equal(["password checked", "asked login", "policy-decision/login Denied", "authentication Failure"], trail.All);
		await over.CancelAsync();
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => authenticating);
	}

	[Fact]
	[Trait("Case", "TC-MWPIN-013")]
	public async Task AddressList_RefusesBeforeTheAddressPolicy()
	{
		Trail? trail = null;
		await using PinnedServer server = await PinnedServer.StartAsync(builder =>
		{
			builder.UpdateDefenceOptions(ServerHost.OWNER, static options => options.DeniedNetworks.Add("192.0.2.1/32"));
			builder.AddAddressPolicy(ServerHost.OWNER, "noted", new NotedAddresses(() => trail!.Note("asked address")));
		}, cancellationToken: Token);
		trail = server.Trail;

		await using InMemoryCarrier carrier = server.Host.Listener.Connect(PinnedServer.Source);
		// The server closes without a word; then the record, which is made apart, is waited for.
		await carrier.Stream.CopyToAsync(Stream.Null, Token);
		await Waiting.UntilAsync(() => server.Trail.Events.Count > 0, Token);

		Assert.Equal(["connection Denied"], server.Trail.All);
	}

	[Fact]
	[Trait("Case", "TC-MWPIN-026")]
	public async Task ForwardingTargetTheKeyDoesNotAllow_IsNeitherResolvedNorAskedAbout()
	{
		await using PinnedServer server = await PinnedServer.StartAsync(cancellationToken: Token);
		ClientPeer client = await server.LoginWithKeyAsync([(SshAuthorizedKeyOption.PERMIT_OPEN, "db.example:5432")], Token);

		_ = await Assert.ThrowsAsync<SshChannelOpenException>(
			async () => await Forward.ConnectAsync(client.Connection, "other.example", 5432, cancellationToken: Token));

		Assert.Equal(["policy-decision/forward-connect other.example:5432 Denied"], server.Trail.All);
	}

	[Fact]
	[Trait("Case", "TC-MWPIN-028")]
	public async Task DeniedForwarding_DialsAndListensOnNothing_AndAsksNoAuthorizationPolicy()
	{
		await using PinnedServer server = await PinnedServer.StartAsync(cancellationToken: Token);
		ClientPeer client = await server.LoginAsync(Token);
		server.Trail.Forwards = static _ => SshForwardingDecision.Deny;

		_ = await Assert.ThrowsAsync<SshChannelOpenException>(async () => await Forward.ConnectAsync(client.Connection, cancellationToken: Token));
		Assert.False(await Forward.ListenAsync(client.Connection, cancellationToken: Token));

		Assert.Equal(
			[
				"asked forwarding connect 192.0.2.80:8080",
				"policy-decision/forward-connect 192.0.2.80:8080 Denied",
				"asked forwarding listen 192.0.2.80:8022",
				"policy-decision/forward-listen 192.0.2.80:8022 Denied",
			],
			server.Trail.All);
	}

	private static async Task<(SshServerConnection Connection, ResumeMonitor.Link Link)> ConnectMonitorAsync(
		SshServerSettings settings,
		SshServerDetachedSessions detached,
		TestKey key, CancellationToken cancellationToken = default)
	{
		SshServerConnection connection = new(settings, remoteEndPoint: null, new SshRefusalRecords(settings.Audit, settings.TimeProvider, settings.Logger))
		{
			Detached = detached,
			Retain = static () => new Kept(),
		};
		ISshServerAuthority authority = await new SshInProcessAuthorityFactory().CreateAsync(connection, null, static () => ValueTask.CompletedTask, cancellationToken);
		ResumeMonitor.Link link = new(connection, authority, settings, cancellationToken);
		await link.LoginAsync(key, ClientPeer.USER, withKey: false);

		return (connection, link);
	}

	private sealed class Kept : IAsyncDisposable
	{
		public ValueTask DisposeAsync() => ValueTask.CompletedTask;
	}

	private sealed class Noted(Action asked, Func<SshAuthorizationRequest, SshAuthorizationDecision> decides) : ISshAuthorizationPolicy
	{
		public ValueTask<SshAuthorizationDecision> AuthorizeAsync(SshAuthorizationRequest request, CancellationToken cancellationToken = default)
		{
			SshAuthorizationDecision decision = decides(request);

			if (request.RequestName == "exec")
			{
				asked();
			}

			return ValueTask.FromResult(decision);
		}
	}

	private sealed class NotedAddresses(Action asked) : ISshAddressPolicy
	{
		public ValueTask<SshAuthorizationDecision> AuthorizeAsync(EndPoint? remoteEndPoint, CancellationToken cancellationToken = default)
		{
			asked();

			return ValueTask.FromResult(SshAuthorizationDecision.Allow);
		}
	}

	private sealed class NotedAccounts(Trail trail) : ISshAccountProvider, ISshAccountPolicy, ISshAccountLogin
	{
		public TimeSpan MinimumRefusalTime => TimeSpan.Zero;

		public ValueTask<SshAccount?> FindAsync(string userName, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<SshAccount?>(new SshAccount { Name = userName, Id = "1000", HomeDirectory = "/", Shell = "/bin/sh", Groups = [] });

		public ISshAccountLogin BeginLogin() => this;

		public ValueTask<SshPasswordVerification> VerifyAsync(SshPasswordAttempt attempt, CancellationToken cancellationToken = default)
		{
			trail.Note("password checked");

			return ValueTask.FromResult(new SshPasswordVerification { Status = SshPasswordStatus.Accepted });
		}

		public ValueTask<SshPasswordVerification> ChangeAsync(SshPasswordAttempt attempt, ReadOnlyMemory<char> newPassword, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshPasswordVerification { Status = SshPasswordStatus.Rejected });

		public ValueTask<string?> FindRefusalAsync(SshAuthenticatedUser user, CancellationToken cancellationToken = default)
		{
			trail.Note("account session opened");

			return ValueTask.FromResult<string?>(null);
		}

		public ValueTask DisposeAsync() => ValueTask.CompletedTask;
	}
}

/// <summary>A channel handler of a consumer, which tells of each open and keeps the channel until it closes.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal sealed class NotedChannels(string type, Action opened) : ISshChannelHandler
{
	public string ChannelType => type;

	public async ValueTask HandleAsync(ISshChannelOpenRequest request, CancellationToken cancellationToken = default)
	{
		opened();
		await using ISshChannel channel = await request.AcceptAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
		await channel.Closed.ConfigureAwait(false);
	}
}

/// <summary>A channel request handler of a consumer, which tells of each request and grants it.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal sealed class NotedRequest(string channelType, string requestName, Action handled) : ISshChannelRequestHandler
{
	public string ChannelType => channelType;

	public string RequestName => requestName;

	public ValueTask<bool> HandleAsync(ISshChannel channel, SshRequest request, CancellationToken cancellationToken = default)
	{
		handled();

		return ValueTask.FromResult(true);
	}
}
