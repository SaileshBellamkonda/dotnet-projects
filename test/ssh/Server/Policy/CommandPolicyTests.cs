// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Sockets;

using GoldBull.Ssh.Server.Policy.Doubles;

namespace GoldBull.Ssh.Server.Policy;

/// <summary>What a user may run and how the decisions are asked for.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class CommandPolicyTests : IDisposable
{
	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public CommandPolicyTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	[Fact]
	[Trait("Case", "TC-POLICY-001")]
	public async Task NoRule_DeniesEverythingAndRecordsEachDenial()
	{
		await using PolicyServer server = await PolicyServer.StartWithRulesAsync(
			Token,
			static _ => { },
			static builder => builder.AddAuthorizationPolicy(PolicyServer.OWNER, "login", new LoginAndSubsystem()));
		await using PolicyPeer peer = await PolicyPeer.LoginAsync(server.Listener.Connect(), Token);

		Assert.False((await peer.SessionAsync(SshSessionRequests.Shell(), Token)).Accepted);
		Assert.False((await peer.SessionAsync(SshSessionRequests.Command("date"), Token)).Accepted);
		Assert.False((await peer.SessionAsync(SshSessionRequests.Subsystem("sftp"), Token)).Accepted);
		SshChannelOpenException refused = await Assert.ThrowsAsync<SshChannelOpenException>(async () => await peer.DirectAsync("192.0.2.80", 80, Token));
		Assert.Equal(SshChannelOpenFailureReason.AdministrativelyProhibited, refused.FailureReason);
		Assert.False(await peer.ListenAsync("127.0.0.1", Token));
		Assert.Empty(server.Commands.Started);
		await Waiting.UntilAsync(() => Denials(server) >= 5, Token);

		// The empty list of commands above means something only because an allowed command does show up in it.
		await using PolicyServer control = await PolicyServer.StartWithRulesAsync(Token, static rules => rules.Sessions());
		await using PolicyPeer allowed = await PolicyPeer.LoginAsync(control.Listener.Connect(), Token);
		Assert.True((await allowed.SessionAsync(SshSessionRequests.Command("date"), Token)).Accepted);
		Assert.Equal(["date"], control.Commands.Started);
	}

	// A test of its own, since SFTP is not served over two processes.
	[Fact]
	[Trait("Case", "TC-POLICY-001")]
	public async Task NoPathRule_DeniesAnOpenAndRecordsTheDenial()
	{
		// The subsystem is allowed by another policy, so that the path rules, of which there is none, decide the open.
		await using PolicyServer files = await PolicyServer.StartWithRulesAsync(
			Token,
			static _ => { },
			static builder => builder.AddAuthorizationPolicy(PolicyServer.OWNER, "login", new LoginAndSubsystem("sftp")));
		await File.WriteAllTextAsync(Path.Combine(files.Root, "file.txt"), "content", Token);
		await using PolicyPeer reader = await PolicyPeer.LoginAsync(files.Listener.Connect(), Token);
		await using ISshSftpClient sftp = await reader.SftpAsync(Token);

		SshSftpTransferException failed = await Assert.ThrowsAsync<SshSftpTransferException>(async () => await sftp.DownloadAsync("/file.txt", Stream.Null, cancellationToken: Token));
		SshSftpException denied = Assert.IsType<SshSftpException>(failed.InnerException);
		Assert.Equal(SshSftpStatusCode.PermissionDenied, denied.Status);
		await Waiting.UntilAsync(() => Denials(files) >= 1, Token);
	}

	[Fact]
	[Trait("Case", "TC-POLICY-002")]
	public async Task DenyRule_WinsOverAllowRule()
	{
		await using PolicyServer server = await PolicyServer.StartWithRulesAsync(
			Token,
			static rules => rules.Sessions().Session(SshSessionAccessKind.Command, "reboot", SshAccessRuleEffect.Deny));
		await using PolicyPeer peer = await PolicyPeer.LoginAsync(server.Listener.Connect(), Token);

		Assert.False((await peer.SessionAsync(SshSessionRequests.Command("reboot"), Token)).Accepted);
		Assert.True((await peer.SessionAsync(SshSessionRequests.Command("date"), Token)).Accepted);
		Assert.Equal(["date"], server.Commands.Started);
	}

	[Fact]
	[Trait("Case", "TC-POLICY-003")]
	public async Task EveryDecisionPoint_AsksOnceWithUserAndValue()
	{
		SpyPolicy spy = new(SshAuthorizationDecision.Allow);
		using TcpListener target = new(IPAddress.Loopback, 0);
		target.Start();
		int port = ((IPEndPoint)target.LocalEndpoint).Port;

		await using PolicyServer server = await PolicyServer.StartAsync(Token, builder =>
		{
			builder.AddAuthorizationPolicy(PolicyServer.OWNER, "spy", spy);
			builder.ConfigureForwarding(forwarding => forwarding.AddForwardingPolicy(PolicyServer.OWNER, "spy", spy));
		});
		await using PolicyPeer peer = await PolicyPeer.LoginAsync(server.Listener.Connect(), Token);

		Assert.True((await peer.SessionAsync(SshSessionRequests.Shell(), Token)).Accepted);
		Assert.True((await peer.SessionAsync(SshSessionRequests.Command("date"), Token)).Accepted);
		await using (ISshChannel forwarded = await peer.DirectAsync("127.0.0.1", port, Token))
		{
			Assert.True(await peer.ListenAsync("127.0.0.1", Token));
		}

		Assert.All(spy.Requests, static request => Assert.Equal(PolicyServer.USER, request.User.UserName));
		Assert.Single(spy.Requests, static request => request.Kind == SshAuthorizationKind.Login);
		Assert.Single(spy.Requests, static request => request.RequestName == "shell");
		Assert.Single(spy.Requests, static request => request.RequestName == "exec" && request.Target == "date");
		Assert.Single(spy.Forwardings, context => context.Operation == SshForwardingOperation.Connect && context.Endpoint.Port == port);
		Assert.Single(spy.Forwardings, static context => context.Operation == SshForwardingOperation.Listen && context.Endpoint.Address == "127.0.0.1");
	}

	// A test of its own, since SFTP is not served over two processes.
	[Fact]
	[Trait("Case", "TC-POLICY-003")]
	public async Task SubsystemAndPath_AreAskedOnceWithUserAndValue()
	{
		SpyPolicy spy = new(SshAuthorizationDecision.Allow);
		await using PolicyServer server = await PolicyServer.StartAsync(Token, builder =>
		{
			builder.AddAuthorizationPolicy(PolicyServer.OWNER, "spy", spy);
			builder.AddPathPolicy(PolicyServer.OWNER, "spy", spy);
		});
		await File.WriteAllTextAsync(Path.Combine(server.Root, "file.txt"), "content", Token);
		await using PolicyPeer peer = await PolicyPeer.LoginAsync(server.Listener.Connect(), Token);

		await using (ISshSftpClient sftp = await peer.SftpAsync(Token))
		{
			await sftp.DownloadAsync("/file.txt", Stream.Null, cancellationToken: Token);
		}

		Assert.Single(spy.Requests, static request => request.RequestName == "subsystem" && request.Target == "sftp");
		Assert.Single(spy.Paths, static request => request.Path == "/file.txt" && request.Operation == SshPathOperation.Read && request.User.UserName == PolicyServer.USER);
	}

	[Fact]
	[Trait("Case", "TC-POLICY-004")]
	public async Task DeniedCommandWithoutReply_StartsNothingAndDropsTheData()
	{
		await using PolicyServer server = await PolicyServer.StartWithRulesAsync(
			Token,
			static rules => rules.Session(SshSessionAccessKind.Login).Session(SshSessionAccessKind.Command, "true"));
		await using PolicyPeer peer = await PolicyPeer.LoginAsync(server.Listener.Connect(), Token);
		ISshChannel channel = await peer.Connection.OpenChannelAsync("session", cancellationToken: Token);

		await channel.SendRequestAsync(SshSessionRequests.Command("date", wantReply: false), Token);
		// The close may overtake the data; either way nothing reads it.
		_ = await Record.ExceptionAsync(async () => await channel.Stream.WriteAsync("secret input"u8.ToArray(), Token));
		// A reply was not wanted, so the close is what says that the command was not run.
		await channel.Closed.WaitAsync(Token);
		Assert.True((await peer.SessionAsync(SshSessionRequests.Command("true"), Token)).Accepted);
		Assert.Equal(["true"], server.Commands.Started);
	}

	[Theory]
	[InlineData("ls /srv; rm -rf /")]
	[InlineData("ls  /srv")]
	[InlineData("LS /srv")]
	[InlineData("ls /srv\n")]
	[Trait("Case", "TC-POLICY-005")]
	public async Task CommandRule_ComparesTheExactString(string command)
	{
		await using PolicyServer server = await PolicyServer.StartWithRulesAsync(
			Token,
			static rules => rules.Session(SshSessionAccessKind.Login).Session(SshSessionAccessKind.Command, "ls /srv"));
		await using PolicyPeer peer = await PolicyPeer.LoginAsync(server.Listener.Connect(), Token);

		Assert.False((await peer.SessionAsync(SshSessionRequests.Command(command), Token)).Accepted);
		Assert.True((await peer.SessionAsync(SshSessionRequests.Command("ls /srv"), Token)).Accepted);
		Assert.Equal(["ls /srv"], server.Commands.Started);
	}

	// A rule matches whatever it leaves unset. One that sets only its effect is about logins, the default kind, and is
	// for every user.
	[Fact]
	[Trait("Case", "TC-POLICY-001")]
	public async Task AllowRuleThatSetsOnlyItsEffect_AllowsLoggingInAndNothingElse()
	{
		await using PolicyServer server = await PolicyServer.StartWithRulesAsync(
			Token,
			static rules => rules.Sessions.Add(new SshSessionAccessRule { Effect = SshAccessRuleEffect.Allow }));
		await using PolicyPeer peer = await PolicyPeer.LoginAsync(server.Listener.Connect(), Token);

		Assert.False((await peer.SessionAsync(SshSessionRequests.Shell(), Token)).Accepted);
		Assert.False((await peer.SessionAsync(SshSessionRequests.Command("date"), Token)).Accepted);
		Assert.False((await peer.SessionAsync(SshSessionRequests.Subsystem("sftp"), Token)).Accepted);
		Assert.Empty(server.Commands.Started);
	}

	// A command or subsystem rule without a value is for every command or every subsystem.
	[Fact]
	[Trait("Case", "TC-POLICY-005")]
	public async Task AllowRuleWithoutAValue_AllowsEveryCommandOrSubsystem()
	{
		await using PolicyServer server = await PolicyServer.StartWithRulesAsync(
			Token,
			static rules => rules.Session(SshSessionAccessKind.Login).Session(SshSessionAccessKind.Command).Session(SshSessionAccessKind.Subsystem));
		await using PolicyPeer peer = await PolicyPeer.LoginAsync(server.Listener.Connect(), Token);

		Assert.True((await peer.SessionAsync(SshSessionRequests.Command("date"), Token)).Accepted);
		Assert.True((await peer.SessionAsync(SshSessionRequests.Command("rm -rf /srv"), Token)).Accepted);
		Assert.True((await peer.SessionAsync(SshSessionRequests.Subsystem("sftp"), Token)).Accepted);
		Assert.Equal(["date", "rm -rf /srv"], server.Commands.Started);
		// No rule is about shells.
		Assert.False((await peer.SessionAsync(SshSessionRequests.Shell(), Token)).Accepted);
	}

	private static int Denials(PolicyServer server) =>
		server.Audit.Events.Count(static record => record.Type == SshAuditEventTypes.POLICY_DECISION && record.Outcome == SshAuditOutcome.Denied);
}
