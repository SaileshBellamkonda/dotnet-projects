// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Net;

using GoldBull.Ssh.Server.Doubles;

namespace GoldBull.Ssh.Server.Authentication;

[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AuthorizationTests : IDisposable
{
	private const string USER = AuthServer.USER;

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public AuthorizationTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(20));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	// Correct credentials are not enough: with nothing that allows the login, it fails and is audited.
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-SRVAUTH-006")]
	public async Task NoAllowForTheLogin_RefusesItAndAuditsIt(bool abstainingPolicy)
	{
		RecordingAudit audit = new();
		await using ServerHost host = await StartAsync(
			builder =>
			{
				builder.ConfigureGovernance(governance => governance.AddAuditSink(ServerHost.OWNER, "test", audit));

				if (abstainingPolicy)
				{
					builder.AddAuthorizationPolicy(ServerHost.OWNER, "abstaining", new PolicyDouble(static _ => false));
				}
			},
			allowAll: false);

		await Assert.ThrowsAnyAsync<Exception>(async () => await ClientPeer.LoginAsync(host.Listener.Connect(), Token, USER));

		await Waiting.UntilAsync(
			() => audit.Events.Any(static record => record.Type == SshAuditEventTypes.POLICY_DECISION && record.Action == "login" && record.Outcome == SshAuditOutcome.Denied),
			Token);
		Assert.DoesNotContain(audit.Events, static record => record.Type == SshAuditEventTypes.AUTHENTICATION && record.Outcome == SshAuditOutcome.Success);
	}

	[Fact]
	[Trait("Case", "TC-SRVAUTH-006")]
	public async Task LoginAllowedAlone_EveryRequestIsRefused()
	{
		SubsystemDouble echo = new("echo");
		SubsystemDouble files = new("sftp");
		GlobalRequestDouble forwarding = new("tcpip-forward");
		ShellDouble shell = new();
		await using ServerHost host = await StartAsync(
			builder => builder
				.UseShellHandler(ServerHost.OWNER, shell)
				.ConfigureChannels(channels => channels
					.AddSubsystem(ServerHost.OWNER, echo)
					.AddSubsystem(ServerHost.OWNER, files)
					.AddGlobalRequestHandler(ServerHost.OWNER, forwarding))
				.AddAuthorizationPolicy(ServerHost.OWNER, "login", new PolicyDouble(static request => request.Kind == SshAuthorizationKind.Login)),
			allowAll: false);
		await using ClientPeer client = await ClientPeer.LoginAsync(host.Listener.Connect(), Token, USER);

		Assert.False(await RequestAsync(client, SshSessionRequests.Shell()));
		Assert.False(await RequestAsync(client, SshSessionRequests.Command("uptime")));
		Assert.False(await RequestAsync(client, SshSessionRequests.Subsystem("echo")));
		Assert.False(await RequestAsync(client, SshSessionRequests.Subsystem("sftp")));
		byte[] bind = new PeerDataWriter().WriteString("localhost").WriteUInt32(0).ToArray();
		Assert.False((await client.Connection.SendGlobalRequestAsync(new SshRequest("tcpip-forward", bind, WantReply: true), Token)).Succeeded);
		byte[] target = new PeerDataWriter().WriteString("localhost").WriteUInt32(80).WriteString("localhost").WriteUInt32(1).ToArray();
		await Assert.ThrowsAsync<SshChannelOpenException>(async () => await client.Connection.OpenChannelAsync(
			"direct-tcpip",
			new SshChannelOptions { Data = target },
			Token));
		Assert.Empty(host.Commands.Started);
		Assert.False(shell.Started);
		Assert.False(echo.Ran);
		Assert.False(files.Ran);
		Assert.False(forwarding.Handled);
	}

	[Fact]
	[Trait("Case", "TC-SRVAUTH-007")]
	public async Task Policy_AllowingOneCommandAndOneSubsystem_RunsOnlyThose()
	{
		SubsystemDouble echo = new("echo");
		SubsystemDouble other = new("other");
		PolicyDouble policy = new(static request => request.Kind != SshAuthorizationKind.ChannelRequest
			|| (request.RequestName == "exec" && request.Target == "allowed-command")
			|| (request.RequestName == "subsystem" && request.Target == "echo"));
		await using ServerHost host = await StartAsync(
			builder => builder
				.AddAuthorizationPolicy(ServerHost.OWNER, "one", policy)
				.ConfigureChannels(channels => channels.AddSubsystem(ServerHost.OWNER, echo).AddSubsystem(ServerHost.OWNER, other)),
			allowAll: false);
		await using ClientPeer client = await ClientPeer.LoginAsync(host.Listener.Connect(), Token, USER);

		Assert.Equal("allowed-command", await client.RunAsync("allowed-command", Token));
		Assert.False(await RequestAsync(client, SshSessionRequests.Command("another-command")));
		Assert.True(await RequestAsync(client, SshSessionRequests.Subsystem("echo")));
		Assert.False(await RequestAsync(client, SshSessionRequests.Subsystem("other")));
		Assert.Equal("allowed-command", Assert.Single(host.Commands.Started).Command);
		Assert.False(other.Ran);
	}

	[Fact]
	[Trait("Case", "TC-SRVAUTH-008")]
	public async Task Policy_ThatThrows_Denies()
	{
		PolicyDouble throwing = new(static request => request.Kind == SshAuthorizationKind.ChannelRequest
			? throw new InvalidOperationException("policy-fault")
			: true);
		await using ServerHost host = await StartAsync(
			builder => builder.AddAuthorizationPolicy(ServerHost.OWNER, "faulty", throwing),
			allowAll: false);
		await using ClientPeer client = await ClientPeer.LoginAsync(host.Listener.Connect(), Token, USER);

		Assert.False(await RequestAsync(client, SshSessionRequests.Command("uptime")));

		Assert.Empty(host.Commands.Started);
	}

	[Fact]
	[Trait("Case", "TC-SRVAUTH-008")]
	public async Task Policy_ThatDoesNotAnswer_NeverLetsTheUserIn()
	{
		ManualTimeProvider time = new();
		await using ServerHost host = await StartAsync(
			builder => builder.AddAuthorizationPolicy(ServerHost.OWNER, "silent", new SilentPolicy()),
			allowAll: false,
			time);
		await using ClientPeer client = await ClientPeer.HandshakeAsync(host.Listener.Connect(), Token);
		await client.SendRequestAsync(USER, "password", Requests.Password(ServerHost.PASSWORD), Token);

		Task<SshDisconnectedException> ended = Replies.DisconnectedAsync(client, Token);
		await Waiting.AdvanceUntilAsync(time, ended, TimeSpan.FromMinutes(1), Token);
	}

	[Fact]
	[Trait("Case", "TC-SRVAUTH-009")]
	public async Task Policy_AfterTwoMethods_SeesWhoCameAndHow()
	{
		using TestKey key = TestKey.Ecdsa();
		PolicyDouble policy = new(static _ => true);
		IPEndPoint from = new(IPAddress.Parse("192.0.2.40"), 50000);
		await using ServerHost host = await StartAsync(
			builder => builder
				.WithKeys(new MemoryKeyStore().With(USER, key))
				.Requiring(Requirements.Sequence("publickey", "password"))
				.AddAuthorizationPolicy(ServerHost.OWNER, "watching", policy),
			allowAll: false);
		await using ClientPeer client = await ClientPeer.HandshakeAsync(host.Listener.Connect(from), Token);
		Replies.Failure(await client.PublicKeyAsync(USER, key, Token), partialSuccess: true);
		Replies.Success(await client.PasswordAsync(USER, ServerHost.PASSWORD, Token));
		client.StartConnection(USER);

		await client.RunAsync("uptime", Token);

		SshAuthorizationRequest seen = Assert.Single(policy.Requests, static request => request.RequestName == "exec");
		Assert.Equal(USER, seen.User.UserName);
		Assert.Equal(["publickey", "password"], seen.User.Methods);
		Assert.Equal(key.Fingerprint, Assert.Single(seen.User.KeyFingerprints));
		Assert.Equal(from, seen.User.RemoteEndPoint);
		Assert.Equal("uptime", seen.Target);
	}

	// A refusal of the session channel refuses the request as well.
	private async Task<bool> RequestAsync(ClientPeer client, SshRequest request)
	{
		try
		{
			await using ISshChannel channel = await client.Connection.OpenChannelAsync("session", cancellationToken: Token);

			return await channel.SendRequestAsync(request, Token);
		}
		catch (SshChannelOpenException)
		{
			return false;
		}
	}

	private Task<ServerHost> StartAsync(Action<ISshServerBuilder> configure, bool allowAll, TimeProvider? time = null) => AuthServer.StartAsync(
		Token,
		builder =>
		{
			builder.WithPasswords(new ServerHost.AnyUserPassword());
			configure(builder);
		},
		time,
		allowAll: allowAll);

	private sealed class PolicyDouble(Func<SshAuthorizationRequest, bool> allows) : ISshAuthorizationPolicy
	{
		public ConcurrentQueue<SshAuthorizationRequest> Requests { get; } = new();

		public ValueTask<SshAuthorizationDecision> AuthorizeAsync(SshAuthorizationRequest request, CancellationToken cancellationToken = default)
		{
			Requests.Enqueue(request);

			return ValueTask.FromResult(allows(request) ? SshAuthorizationDecision.Allow : SshAuthorizationDecision.Abstain);
		}
	}

	private sealed class RecordingAudit : ISshAuditSink
	{
		public ConcurrentQueue<SshAuditEvent> Events { get; } = new();

		public ValueTask WriteAsync(SshAuditEvent auditEvent, SshAuditChainLink? chain = null, CancellationToken cancellationToken = default)
		{
			Events.Enqueue(auditEvent);

			return ValueTask.CompletedTask;
		}
	}

	private sealed class SilentPolicy : ISshAuthorizationPolicy
	{
		public async ValueTask<SshAuthorizationDecision> AuthorizeAsync(SshAuthorizationRequest request, CancellationToken cancellationToken = default)
		{
			await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);

			return SshAuthorizationDecision.Allow;
		}
	}

	private sealed class ShellDouble : ISshShellHandler
	{
		public bool Started { get; private set; }

		public ValueTask<ISshSessionProgram> StartAsync(ISshServerSession session, CancellationToken cancellationToken = default)
		{
			Started = true;

			throw new NotSupportedException("No test starts a shell.");
		}
	}

	private sealed class SubsystemDouble(string name) : ISshSubsystem
	{
		public string Name => name;

		public bool Ran { get; private set; }

		// Returning without accepting would answer the request with failure.
		public async ValueTask RunAsync(ISshSubsystemRequest request, CancellationToken cancellationToken = default)
		{
			Ran = true;
			await using ISshChannel channel = await request.AcceptAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	private sealed class GlobalRequestDouble(string name) : ISshGlobalRequestHandler
	{
		public string RequestName => name;

		public bool Handled { get; private set; }

		public ValueTask<SshRequestReply> HandleAsync(ISshConnection connection, SshRequest request, CancellationToken cancellationToken = default)
		{
			Handled = true;

			return ValueTask.FromResult(new SshRequestReply(Succeeded: true, Data: default));
		}
	}
}
