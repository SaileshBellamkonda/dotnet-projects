// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

// Specification: none (GoldBull design).

using System.Security.Cryptography;

using GoldBull.Ssh.Resume.Server;
using GoldBull.Ssh.Server.Doubles;
using GoldBull.Ssh.Server.Features;
using GoldBull.Ssh.Server.TestKit;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Server.Middleware;

/// <summary>
/// The questions and audit events of each kind of request of a server with no middleware, allowed and denied, each in its
/// place.
/// </summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Doubles live as long as the server of the test.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AuditSequenceTests : IDisposable
{
	private const string CUSTOM = "custom@tests.invalid";
	private const string PING = "ping@tests.invalid";
	private const int REPLAY = 1024 * 1024;
	private const string IN_NETWORK_PROCESS =
		"The test looks into a handler of its own, which runs in the network process, where a stand-in of the same name takes its place.";

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public AuditSequenceTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	[Fact]
	[Trait("Case", "TC-MWPIN-009")]
	public async Task DeclinedApproval_IsRecordedBeforeTheDenial()
	{
		await using PinnedServer server = await PinnedServer.StartAsync(cancellationToken: Token);
		ClientPeer client = await server.LoginAsync(Token);
		await using ISshChannel session = await OpenAsync(client, server.Trail, Token);
		server.Trail.Decides = static _ => SshAuthorizationDecision.RequireApproval;
		server.Trail.Approves = false;

		Assert.False(await session.SendRequestAsync(SshSessionRequests.Command("date"), Token));

		Assert.Equal(
			["asked exec date", "asked approver", "policy-decision/approval date Denied", "policy-decision/exec date Denied"],
			server.Trail.All);
		Assert.Empty(server.Handlers.Started);
	}

	[Fact]
	[Trait("Case", "TC-MWPIN-012")]
	public async Task AllowedLogin_IsRecordedBeforeTheClientHearsOfIt_WithoutADecisionEvent()
	{
		await using PinnedServer server = await PinnedServer.StartAsync(cancellationToken: Token);
		await using ClientPeer client = await ClientPeer.HandshakeAsync(server.Host.Listener.Connect(PinnedServer.Source), Token);

		Assert.True(await client.TryPasswordAsync(ClientPeer.USER, ServerHost.PASSWORD, Token));

		Assert.Equal(["connection", "key-exchange", "asked login", "authentication"], server.Trail.All);
	}

	[Fact]
	[Trait("Case", "TC-MWPIN-014")]
	public async Task CommandSession_LeavesItsEventsInOrder()
	{
		await using PinnedServer server = await PinnedServer.StartAsync(cancellationToken: Token);
		server.Handlers.Run = static _ => Task.FromResult(new SshSessionExit { ExitStatus = 0 });

		await using (ClientPeer client = await ClientPeer.LoginAsync(server.Host.Listener.Connect(PinnedServer.Source), Token))
		{
			await using ISshChannel session = await client.Connection.OpenChannelAsync("session", cancellationToken: Token);
			Assert.True(await session.SendRequestAsync(SshSessionRequests.Command("date"), Token));
		}

		await Waiting.UntilAsync(() => server.Trail.Events.Any(static text => text.StartsWith("disconnect", StringComparison.Ordinal)), Token);

		Assert.Equal(
			["connection", "key-exchange", "authentication", "channel session", "command date", "disconnect"],
			server.Trail.Events);
	}

	[Fact]
	[Trait("Case", "TC-MWPIN-015")]
	public async Task DeniedSessionOpen_LeavesADecisionAndNoChannelEvent()
	{
		await using PinnedServer server = await PinnedServer.StartAsync(cancellationToken: Token);
		ClientPeer client = await server.LoginAsync(Token);
		server.Trail.Decides = static _ => SshAuthorizationDecision.Deny;

		SshChannelOpenException refused = await Assert.ThrowsAsync<SshChannelOpenException>(
			async () => await client.Connection.OpenChannelAsync("session", cancellationToken: Token));

		Assert.Equal(SshChannelOpenFailureReason.AdministrativelyProhibited, refused.FailureReason);
		Assert.Equal(["asked open session", "policy-decision/channel-open session Denied"], server.Trail.All);
	}

	[Fact]
	[Trait("Case", "TC-MWPIN-016")]
	public async Task RequestsOfASession_LeaveADecisionEventEach_AndAShellACommandEvent()
	{
		await using PinnedServer server = await PinnedServer.StartAsync(cancellationToken: Token);
		ClientPeer client = await server.LoginAsync(Token);
		await using ISshChannel session = await OpenAsync(client, server.Trail, Token);
		SshTerminalRequest terminal = new() { Type = "xterm", Size = new SshTerminalSize(80, 24, 0, 0), Modes = [] };

		Assert.True(await session.SendRequestAsync(SshSessionRequests.EnvironmentVariable("LANG", "C"), Token));
		Assert.True(await session.SendRequestAsync(SshSessionRequests.PseudoTerminal(terminal), Token));
		Assert.True(await session.SendRequestAsync(SshSessionRequests.Shell(), Token));
		await session.SendRequestAsync(SshSessionRequests.WindowChange(new SshTerminalSize(100, 30, 0, 0)), Token);
		await session.SendRequestAsync(SshSessionRequests.Signal("INT"), Token);
		Assert.True(await session.SendRequestAsync(SshSessionRequests.Break(TimeSpan.FromSeconds(1)), Token));

		Assert.Equal(
			[
				"asked env LANG", "policy-decision/env LANG",
				"asked pty-req", "policy-decision/pty-req",
				"asked shell", "command/shell",
				"asked window-change", "policy-decision/window-change",
				"asked signal INT", "policy-decision/signal INT",
				"asked break", "policy-decision/break",
			],
			server.Trail.All);
	}

	[Fact]
	[Trait("Case", "TC-MWPIN-017")]
	public async Task ValueOverTheLimit_IsAllowedAndThenRefused()
	{
		await using PinnedServer server = await PinnedServer.StartAsync(cancellationToken: Token);
		ClientPeer client = await server.LoginAsync(Token);
		await using ISshChannel session = await OpenAsync(client, server.Trail, Token);

		Assert.False(await session.SendRequestAsync(SshSessionRequests.EnvironmentVariable("LANG", new string('x', 4097)), Token));

		Assert.Equal(["asked env LANG", "policy-decision/env LANG"], server.Trail.All);
	}

	[Theory]
	[InlineData("exec", "asked exec date")]
	[InlineData("shell", "asked shell")]
	[Trait("Case", "TC-MWPIN-018")]
	public async Task ForcedCommand_IsAskedAboutWhatWasRequestedAndThenAboutTheCommand(string request, string first)
	{
		await using PinnedServer server = await PinnedServer.StartAsync(cancellationToken: Token);
		ClientPeer client = await server.LoginWithKeyAsync([("command-override", "backup")], Token);
		await using ISshChannel session = await OpenAsync(client, server.Trail, Token);

		Assert.True(await session.SendRequestAsync(request == "exec" ? SshSessionRequests.Command("date") : SshSessionRequests.Shell(), Token));

		Assert.Equal([first, "asked exec backup", "command/forced backup"], server.Trail.All);
	}

	[Fact]
	[Trait("Case", "TC-MWPIN-019")]
	public async Task DeniedForcedCommand_IsRecordedWithItsTarget_AndRunsNothing()
	{
		await using PinnedServer server = await PinnedServer.StartAsync(cancellationToken: Token);
		ClientPeer client = await server.LoginWithKeyAsync([("command-override", "backup")], Token);
		await using ISshChannel session = await OpenAsync(client, server.Trail, Token);
		server.Trail.Decides = static request => request.Target == "backup" ? SshAuthorizationDecision.Deny : SshAuthorizationDecision.Allow;

		Assert.False(await session.SendRequestAsync(SshSessionRequests.Command("date"), Token));

		Assert.Equal(["asked exec date", "asked exec backup", "policy-decision/exec backup Denied"], server.Trail.All);
		Assert.Empty(server.Handlers.Started);
	}

	[Fact]
	[Trait("Case", "TC-MWPIN-020")]
	public async Task RefusingRecorder_RefusesAfterTheCommandEvent()
	{
		await using PinnedServer server = await PinnedServer.StartAsync(
			builder => builder.ConfigureObservability(observability => observability.UseSessionRecorder(ServerHost.OWNER, new RefusingRecorder())),
			cancellationToken: Token);
		ClientPeer client = await server.LoginAsync(Token);
		await using ISshChannel session = await OpenAsync(client, server.Trail, Token);

		Assert.False(await session.SendRequestAsync(SshSessionRequests.Command("date"), Token));

		Assert.Equal(["asked exec date", "command date"], server.Trail.All);
		Assert.Empty(server.Handlers.Started);
	}

	[Fact]
	[Trait("Case", "TC-MWPIN-021")]
	public async Task UnrecordableEvent_RefusesItsRequest()
	{
		await using PinnedServer server = await PinnedServer.StartAsync(cancellationToken: Token);
		ClientPeer client = await server.LoginAsync(Token);
		await using ISshChannel first = await OpenAsync(client, server.Trail, Token);
		await using ISshChannel second = await OpenAsync(client, server.Trail, Token);
		server.Trail.Rejects = static entry => entry is { Type: SshAuditEventTypes.POLICY_DECISION, Action: "env" };

		Assert.False(await first.SendRequestAsync(SshSessionRequests.EnvironmentVariable("LANG", "C"), Token));
		Assert.True(await first.SendRequestAsync(SshSessionRequests.Shell(), Token));
		server.Trail.Rejects = static entry => entry.Type == SshAuditEventTypes.COMMAND;
		Assert.False(await second.SendRequestAsync(SshSessionRequests.Command("date"), Token));

		Assert.Empty(Assert.Single(server.Handlers.Started).Session.Environment);
		Assert.Equal(["asked env LANG", "asked shell", "command/shell", "asked exec date"], server.Trail.All);
	}

	[Fact]
	[Trait("Case", "TC-MWPIN-022")]
	public async Task ConsumerCommandHandler_IsCalledAfterTheCommandEvent()
	{
		Assert.SkipWhen(SeparatedTestServers.Asked, IN_NETWORK_PROCESS);

		Trail? trail = null;
		NotedRequest handler = new("session", "exec", () => trail!.Note("handled"));
		await using PinnedServer server = await PinnedServer.StartAsync(
			builder => builder.Services.AddSingleton<ISshChannelRequestHandler>(handler),
			programs: false,
			cancellationToken: Token);
		trail = server.Trail;
		ClientPeer client = await server.LoginAsync(Token);
		await using ISshChannel session = await OpenAsync(client, server.Trail, Token);

		Assert.True(await session.SendRequestAsync(SshSessionRequests.Command("date"), Token));

		Assert.Equal(["asked exec date", "command date", "handled"], server.Trail.All);
	}

	[Fact]
	[Trait("Case", "TC-MWPIN-023")]
	public async Task ConsumerChannelAndRequest_LeaveAChannelEventAndThenADecisionEvent()
	{
		Assert.SkipWhen(SeparatedTestServers.Asked, IN_NETWORK_PROCESS);

		Trail? trail = null;
		NotedChannels channels = new(CUSTOM, () => trail!.Note("handled open"));
		NotedRequest handler = new(CUSTOM, PING, () => trail!.Note("handled request"));
		await using PinnedServer server = await PinnedServer.StartAsync(
			builder =>
			{
				builder.Services.AddSingleton<ISshChannelHandler>(channels);
				builder.Services.AddSingleton<ISshChannelRequestHandler>(handler);
			},
			cancellationToken: Token);
		trail = server.Trail;
		ClientPeer client = await server.LoginAsync(Token);

		await using ISshChannel channel = await client.Connection.OpenChannelAsync(CUSTOM, cancellationToken: Token);
		Assert.True(await channel.SendRequestAsync(new SshRequest(PING, default, WantReply: true), Token));

		Assert.Equal(
			[
				$"asked open {CUSTOM}", "handled open", $"channel {CUSTOM}",
				$"asked {PING}", $"policy-decision/{PING}", "handled request",
			],
			server.Trail.All);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[Trait("Case", "TC-MWPIN-024")]
	public async Task ConsumerGlobalRequest_ReachesItsHandlerOnlyAfterAnAllowingDecisionEvent(bool allowed)
	{
		Assert.SkipWhen(allowed && SeparatedTestServers.Asked, IN_NETWORK_PROCESS);

		Trail? trail = null;
		NotedGlobal handler = new(PING, () => trail!.Note("handled"));
		await using PinnedServer server = await PinnedServer.StartAsync(builder => builder.Services.AddSingleton<ISshGlobalRequestHandler>(handler), cancellationToken: Token);
		trail = server.Trail;
		ClientPeer client = await server.LoginAsync(Token);
		server.Trail.Decides = _ => allowed ? SshAuthorizationDecision.Allow : SshAuthorizationDecision.Deny;

		SshRequestReply reply = await client.Connection.SendGlobalRequestAsync(new SshRequest(PING, default, WantReply: true), Token);

		Assert.Equal(allowed, reply.Succeeded);
		Assert.Equal(
			allowed
				? [$"asked global {PING}", $"policy-decision/{PING}", "handled"]
				: [$"asked global {PING}", $"policy-decision/{PING} Denied"],
			server.Trail.All);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[Trait("Case", "TC-MWPIN-025")]
	public async Task Subsystem_LeavesItsOwnEventWhereAllowed_AndADecisionEventWhereDenied(bool allowed)
	{
		Assert.SkipWhen(allowed && SeparatedTestServers.Asked, IN_NETWORK_PROCESS);

		Trail? trail = null;
		NotedSubsystem subsystem = new(PING, () => trail!.Note("ran"));
		await using PinnedServer server = await PinnedServer.StartAsync(builder => builder.Services.AddSingleton<ISshSubsystem>(subsystem), cancellationToken: Token);
		trail = server.Trail;
		ClientPeer client = await server.LoginAsync(Token);
		await using ISshChannel session = await OpenAsync(client, server.Trail, Token);
		server.Trail.Decides = _ => allowed ? SshAuthorizationDecision.Allow : SshAuthorizationDecision.Deny;

		Assert.Equal(allowed, await session.SendRequestAsync(SshSessionRequests.Subsystem(PING), Token));

		Assert.Equal(
			allowed
				? [$"asked subsystem {PING}", $"subsystem {PING}", "ran"]
				: [$"asked subsystem {PING}", $"policy-decision/subsystem {PING} Denied"],
			server.Trail.All);
	}

	[Fact]
	[Trait("Case", "TC-MWPIN-027")]
	public async Task AllowedConnect_IsRecordedAfterTheTargetWasReachedAndBeforeTheChannel()
	{
		await using PinnedServer server = await PinnedServer.StartAsync(cancellationToken: Token);
		ClientPeer client = await server.LoginAsync(Token);

		await using ISshChannel channel = await Forward.ConnectAsync(client.Connection, cancellationToken: Token);

		Assert.Equal(
			[
				"asked forwarding connect 192.0.2.80:8080",
				"dialled 8080",
				"forwarding/connect 192.0.2.80:8080",
				"channel direct-tcpip",
			],
			server.Trail.All);
	}

	[Fact]
	[Trait("Case", "TC-MWPIN-029")]
	public async Task AllowedListen_IsRecordedBeforeAnythingListens()
	{
		await using PinnedServer server = await PinnedServer.StartAsync(cancellationToken: Token);
		ClientPeer client = await server.LoginAsync(Token);

		Assert.True(await Forward.ListenAsync(client.Connection, cancellationToken: Token));

		Assert.Equal(
			["asked forwarding listen 192.0.2.80:8022", "forwarding/listen 192.0.2.80:8022", "listened 8022"],
			server.Trail.All);
	}

	[Fact]
	[Trait("Case", "TC-MWPIN-030")]
	public async Task UnrecordableForwarding_IsRefused_TheTargetClosedAndNothingListening()
	{
		await using PinnedServer server = await PinnedServer.StartAsync(cancellationToken: Token);
		ClientPeer client = await server.LoginAsync(Token);
		server.Trail.Rejects = static entry => entry.Type == SshAuditEventTypes.FORWARDING;

		_ = await Assert.ThrowsAsync<SshChannelOpenException>(async () => await Forward.ConnectAsync(client.Connection, cancellationToken: Token));
		Assert.False(await Forward.ListenAsync(client.Connection, cancellationToken: Token));

		await Assert.Single(server.Network.Dialled).Disposed.WaitAsync(Token);
		Assert.Equal(
			["asked forwarding connect 192.0.2.80:8080", "dialled 8080", "asked forwarding listen 192.0.2.80:8022"],
			server.Trail.All);
	}

	[Fact]
	[Trait("Case", "TC-MWPIN-031")]
	public async Task Attach_IsAskedAboutTheOpenTheOriginalAndTheForcedCommand()
	{
		await using PinnedServer server = await StartResumingAsync(Token);
		byte[] secret = await HoldAsync(server, [("command-override", "backup")], Token);
		(ISshConnection connection, InMemoryCarrier _) = await server.ResumingAsync([("command-override", "backup")], Token);
		server.Trail.Clear();

		await using ISshChannel channel = await AttachAsync(connection, secret, Token);
		await Waiting.UntilAsync(() => server.Trail.Events.Contains("session-attached"), Token);

		Assert.Equal(
			["asked open session", "asked exec date", "asked exec backup", "channel session", "session-attached"],
			server.Trail.All);
	}

	[Fact]
	[Trait("Case", "TC-MWPIN-032")]
	public async Task DeniedAttach_EndsTheHeldSession_AndJudgesNoFurther()
	{
		await using PinnedServer server = await StartResumingAsync(Token);
		byte[] secret = await HoldAsync(server, [("command-override", "backup")], Token);
		(ISshConnection connection, InMemoryCarrier _) = await server.ResumingAsync([("command-override", "backup")], Token);
		server.Trail.Clear();
		server.Trail.Decides = static request => request.Target == "date" ? SshAuthorizationDecision.Deny : SshAuthorizationDecision.Allow;

		_ = await Assert.ThrowsAsync<SshChannelOpenException>(async () => await AttachAsync(connection, secret, Token));
		await Waiting.UntilAsync(() => server.Host.Connections.List().All(static entry => !entry.Held), Token);
		await Waiting.UntilAsync(() => server.Trail.Events.Any(static text => text.StartsWith("session-ended", StringComparison.Ordinal)), Token);

		Assert.Equal(
			[
				"asked open session", "asked exec date", "policy-decision/exec date Denied",
				"session-attach-refused Denied", "session-ended/policy",
			],
			server.Trail.All);
	}

	[Fact]
	[Trait("Case", "TC-MWPIN-033")]
	public async Task AttachThatIsNotApproved_LeavesTheSessionHeld()
	{
		await using PinnedServer server = await StartResumingAsync(Token);
		byte[] secret = await HoldAsync(server, cancellationToken: Token);
		(ISshConnection connection, InMemoryCarrier _) = await server.ResumingAsync(cancellationToken: Token);
		server.Trail.Clear();
		server.Trail.Decides = static request => request.RequestName == "exec"
			? SshAuthorizationDecision.RequireApproval
			: SshAuthorizationDecision.Allow;
		server.Trail.Approves = false;

		_ = await Assert.ThrowsAsync<SshChannelOpenException>(async () => await AttachAsync(connection, secret, Token));

		Assert.Equal(
			[
				"asked open session", "asked exec date", "asked approver", "policy-decision/approval date Denied",
				"policy-decision/exec date Denied", "session-attach-refused Denied",
			],
			server.Trail.All);
		Assert.Single(server.Host.Connections.List(), static entry => entry.Held);
	}

	private static Task<PinnedServer> StartResumingAsync(CancellationToken cancellationToken = default) =>
		PinnedServer.StartAsync(static builder => builder.AddSessionResumeServer(ServerHost.OWNER), cancellationToken: cancellationToken);

	private static async Task<ISshChannel> OpenAsync(ClientPeer client, Trail trail, CancellationToken cancellationToken = default)
	{
		ISshChannel channel = await client.Connection.OpenChannelAsync("session", cancellationToken: cancellationToken);
		trail.Clear();

		return channel;
	}

	// Starts "exec date" on a session that can be resumed, loses its transport and waits until all of that is recorded.
	private static async Task<byte[]> HoldAsync(PinnedServer server, (string Name, string Value)[]? attributes = null, CancellationToken cancellationToken = default)
	{
		(ISshConnection connection, InMemoryCarrier carrier) = await server.ResumingAsync(attributes, cancellationToken);
		ISshChannel channel = await ResumeAsync(connection, new PeerDataWriter().WriteByte(0).WriteUInt32(REPLAY).ToArray(), cancellationToken);
		byte[] secret = new PeerDataReader(channel.PeerData).ReadString().ToArray();
		Assert.True(await channel.SendRequestAsync(SshSessionRequests.Command("date"), cancellationToken));

		carrier.Abort();
		await Waiting.UntilAsync(() => server.Host.Connections.List().Count(static entry => entry.Held) == 1, cancellationToken);
		await Waiting.UntilAsync(() => server.Trail.Events.Contains("session-held") && server.Trail.Events.Any(static text => text.StartsWith("disconnect", StringComparison.Ordinal)), cancellationToken);

		return secret;
	}

	private static async Task<ISshChannel> AttachAsync(ISshConnection connection, byte[] secret, CancellationToken cancellationToken = default) => await ResumeAsync(
		connection,
		new PeerDataWriter().WriteByte(1).WriteUInt32(1).WriteString(secret).WriteString(RandomNumberGenerator.GetBytes(32)).WriteUInt64(0).ToArray(), cancellationToken);

	private static async Task<ISshChannel> ResumeAsync(ISshConnection connection, byte[] data, CancellationToken cancellationToken = default) => await connection.OpenChannelAsync(
		SshResumeNames.EXTENSION,
		new SshChannelOptions { Data = data, WindowSize = REPLAY, IsSession = true },
		cancellationToken);

	private sealed class RefusingRecorder : ISshSessionRecorder
	{
		public ValueTask<ISshSessionRecording?> StartAsync(SshRecordingContext context, CancellationToken cancellationToken = default) =>
			throw new IOException("Nothing can be recorded.");
	}

	private sealed class NotedGlobal(string name, Action handled) : ISshGlobalRequestHandler
	{
		public string RequestName => name;

		public ValueTask<SshRequestReply> HandleAsync(ISshConnection connection, SshRequest request, CancellationToken cancellationToken = default)
		{
			handled();

			return ValueTask.FromResult(new SshRequestReply(Succeeded: true, Data: default));
		}
	}

	private sealed class NotedSubsystem(string name, Action ran) : ISshSubsystem
	{
		public string Name => name;

		public async ValueTask RunAsync(ISshSubsystemRequest request, CancellationToken cancellationToken = default)
		{
			ran();
			await using ISshChannel channel = await request.AcceptAsync(cancellationToken).ConfigureAwait(false);
		}
	}
}
