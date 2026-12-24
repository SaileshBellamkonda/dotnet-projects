// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Sockets;

using GoldBull.Ssh.Server.Policy.Doubles;

namespace GoldBull.Ssh.Server.Policy;

/// <summary>Every place a request can be held, and what ends the wait without letting it through.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
public sealed partial class ApprovalTests
{
	private const SshAccessRuleEffect HELD = SshAccessRuleEffect.RequireApproval;

	[Fact]
	[Trait("Case", "TC-POLICY-021")]
	public async Task WithoutAnApprover_WhatIsHeldIsDeniedAndRecorded()
	{
		await using PolicyServer server = await PolicyServer.StartWithRulesAsync(
			Token,
			static rules => rules.Session(SshSessionAccessKind.Login).Session(SshSessionAccessKind.Command, effect: HELD));
		await using PolicyPeer peer = await PolicyPeer.LoginAsync(server.Listener.Connect(), Token);

		Assert.False((await peer.SessionAsync(SshSessionRequests.Command("deploy"), Token)).Accepted);
		Assert.Empty(server.Commands.Started);
		await Waiting.UntilAsync(() => Recorded(server, SshAuditOutcome.Denied, "no-approver"), Token);
	}

	// An approval that does not say who gave it cannot be shown to be someone else's.
	[Theory]
	[InlineData(null)]
	[InlineData(" ")]
	[Trait("Case", "TC-POLICY-021")]
	public async Task ApprovalThatNamesNobody_Denies(string? name)
	{
		GatedApprover approver = new();
		await using PolicyServer server = await StartHoldingAsync(approver);
		await using PolicyPeer peer = await PolicyPeer.LoginAsync(server.Listener.Connect(), Token);
		Task<bool> reply = await HoldAsync(peer, "deploy");
		await Waiting.UntilAsync(() => approver.Calls == 1, Token);

		approver[0].Answer.SetResult(new SshApproval { Approved = true, Approver = name });

		Assert.False(await reply);
		Assert.Empty(server.Commands.Started);
	}

	[Theory]
	[InlineData("ALICE")]
	[InlineData(" alice ")]
	[Trait("Case", "TC-POLICY-023")]
	public async Task RequesterUnderAnotherSpelling_CannotApprove(string name)
	{
		ManualTimeProvider time = new();
		GatedApprover approver = new();
		await using PolicyServer server = await StartHoldingAsync(approver, time);
		await using PolicyPeer peer = await PolicyPeer.LoginAsync(server.Listener.Connect(), Token);
		Task<bool> reply = await HoldAsync(peer, "deploy");
		await Waiting.UntilAsync(() => approver.Calls == 1, Token);

		approver[0].Accept(name);

		await Waiting.UntilAsync(() => Recorded(server, SshAuditOutcome.Denied, "self"), Token);
		time.Advance(TimeSpan.FromMinutes(5));
		Assert.False(await reply);
		Assert.Empty(server.Commands.Started);
	}

	[Fact]
	[Trait("Case", "TC-POLICY-024")]
	public async Task Approver_IsGivenTheUserTheActionAndTheSession()
	{
		GatedApprover approver = new();
		await using PolicyServer server = await StartHoldingAsync(approver);
		await using PolicyPeer peer = await PolicyPeer.LoginAsync(server.Listener.Connect(), Token);
		Task<bool> reply = await HoldAsync(peer, "deploy --now");
		await Waiting.UntilAsync(() => approver.Calls == 1, Token);

		SshAuthorizationRequest held = Assert.IsType<SshAuthorizationRequest>(approver[0].Request.Authorization);
		Assert.Equal(PolicyServer.USER, approver[0].Request.User.UserName);
		Assert.Equal(("exec", "deploy --now"), (held.RequestName, held.Target));
		Assert.NotNull(held.Connection);
		Assert.Equal(SshSessionRequests.Command("deploy --now").Data.ToArray(), held.Data.ToArray());
		approver[0].Accept();
		Assert.True(await reply);
	}

	[Fact]
	[Trait("Case", "TC-POLICY-002")]
	public async Task Denial_LeavesNothingToApprove()
	{
		GatedApprover approver = new();
		await using PolicyServer server = await PolicyServer.StartWithRulesAsync(
			Token,
			static rules => rules
				.Session(SshSessionAccessKind.Login)
				.Session(SshSessionAccessKind.Command, effect: HELD)
				.Session(SshSessionAccessKind.Command, "deploy", SshAccessRuleEffect.Deny),
			builder => builder.UseApprover(PolicyServer.OWNER, approver));
		await using PolicyPeer peer = await PolicyPeer.LoginAsync(server.Listener.Connect(), Token);

		Assert.False((await peer.SessionAsync(SshSessionRequests.Command("deploy"), Token)).Accepted);
		Assert.Equal(0, approver.Calls);
	}

	// The connection stays, and only the channel the request came on is closed. A client can send an exit status ahead of
	// its close to delay what waits for the close, and one that wants no reply is not cancelled with its channel.
	[Theory]
	[InlineData(true, false)]
	[InlineData(false, false)]
	[InlineData(false, true)]
	[Trait("Case", "TC-POLICY-025")]
	public async Task ChannelThatCloses_CancelsItsApproval(bool wantReply, bool sendExitStatus)
	{
		GatedApprover approver = new();
		await using PolicyServer server = await StartHoldingAsync(approver);
		await using PolicyPeer peer = await PolicyPeer.LoginAsync(server.Listener.Connect(), Token);
		ISshChannel channel = await peer.Connection.OpenChannelAsync("session", cancellationToken: Token);
		Task<bool> reply = channel.SendRequestAsync(SshSessionRequests.Command("deploy", wantReply), Token).AsTask();
		await Waiting.UntilAsync(() => approver.Calls == 1, Token);

		if (sendExitStatus)
		{
			await channel.SendRequestAsync(SshSessionRequests.Exit(new SshSessionExit { ExitStatus = 0 }), Token);
		}

		await channel.DisposeAsync();

		await Waiting.UntilAsync(() => approver[0].Cancelled.IsCancellationRequested, Token);
		approver[0].Accept();
		_ = await Record.ExceptionAsync(() => reply);
		Assert.False(await peer.GlobalAsync("made-up@tests.invalid", default, Token));
		Assert.Empty(server.Commands.Started);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[Trait("Case", "TC-POLICY-020")]
	public async Task HeldLogin_SucceedsOnlyWhenAccepted(bool accepted)
	{
		GatedApprover approver = new();
		await using PolicyServer server = await StartLoginHoldingAsync(approver);
		await using PolicyPeer peer = await PolicyPeer.HandshakeAsync(server.Listener.Connect(), Token);
		Task<byte> answer = peer.PasswordAsync(PolicyServer.USER, PolicyServer.PASSWORD, Token);
		await Waiting.UntilAsync(() => approver.Calls == 1, Token);
		Assert.False(answer.IsCompleted);

		approver[0].Answer.SetResult(new SshApproval { Approved = accepted, Approver = "bob" });

		Assert.Equal(accepted ? SshMessageNumbers.USERAUTH_SUCCESS : SshMessageNumbers.USERAUTH_FAILURE, await answer);
		await Waiting.UntilAsync(() => Recorded(server, accepted ? SshAuditOutcome.Success : SshAuditOutcome.Denied, accepted ? "approved" : "refused"), Token);
	}

	[Fact]
	[Trait("Case", "TC-POLICY-022")]
	public async Task HeldLogin_IsDeniedWhenNobodyAnswersInTime()
	{
		ManualTimeProvider time = new();
		GatedApprover approver = new();
		await using PolicyServer server = await StartLoginHoldingAsync(approver, time);
		await using PolicyPeer peer = await PolicyPeer.HandshakeAsync(server.Listener.Connect(), Token);
		Task<byte> answer = peer.PasswordAsync(PolicyServer.USER, PolicyServer.PASSWORD, Token);
		await Waiting.UntilAsync(() => approver.Calls == 1, Token);

		time.Advance(TimeSpan.FromMinutes(5));

		Assert.Equal(SshMessageNumbers.USERAUTH_FAILURE, await answer);
		Assert.True(approver[0].Cancelled.IsCancellationRequested);
	}

	[Fact]
	[Trait("Case", "TC-POLICY-025")]
	public async Task ClientThatLeavesWhileItsLoginIsHeld_CancelsTheApproval()
	{
		GatedApprover approver = new();
		await using PolicyServer server = await StartLoginHoldingAsync(approver);
		PolicyPeer peer = await PolicyPeer.HandshakeAsync(server.Listener.Connect(), Token);
		Task<byte> answer = peer.PasswordAsync(PolicyServer.USER, PolicyServer.PASSWORD, Token);
		await Waiting.UntilAsync(() => approver.Calls == 1, Token);

		await peer.DisposeAsync();
		_ = await Record.ExceptionAsync(() => answer);

		await Waiting.UntilAsync(() => approver[0].Cancelled.IsCancellationRequested, Token);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[Trait("Case", "TC-POLICY-020")]
	public async Task HeldForwardingTarget_IsConnectedToOnlyWhenAccepted(bool accepted)
	{
		using TcpListener target = new(IPAddress.Loopback, 0);
		target.Start();
		int port = ((IPEndPoint)target.LocalEndpoint).Port;
		GatedApprover approver = new();
		await using PolicyServer server = await PolicyServer.StartWithRulesAsync(
			Token,
			static rules => rules.Sessions().Forward(effect: HELD),
			builder => builder.UseApprover(PolicyServer.OWNER, approver));
		await using PolicyPeer peer = await PolicyPeer.LoginAsync(server.Listener.Connect(), Token);
		Task<ISshChannel> opening = peer.DirectAsync("127.0.0.1", port, Token).AsTask();
		await Waiting.UntilAsync(() => approver.Calls == 1, Token);
		Assert.False(target.Pending());
		Assert.Equal(IPAddress.Loopback, approver[0].Request.Forwarding?.ResolvedAddress);

		approver[0].Answer.SetResult(new SshApproval { Approved = accepted, Approver = "bob" });

		if (accepted)
		{
			await using ISshChannel channel = await opening;
			using TcpClient connected = await target.AcceptTcpClientAsync(Token);
		}
		else
		{
			SshChannelOpenException refused = await Assert.ThrowsAsync<SshChannelOpenException>(() => opening);
			Assert.Equal(SshChannelOpenFailureReason.AdministrativelyProhibited, refused.FailureReason);
			Assert.False(target.Pending());
		}
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[Trait("Case", "TC-POLICY-020")]
	public async Task HeldListenRequest_ListensOnlyWhenAccepted(bool accepted)
	{
		GatedApprover approver = new();
		await using PolicyServer server = await PolicyServer.StartWithRulesAsync(
			Token,
			static rules => rules.Sessions().Forward(effect: HELD, operation: SshForwardingOperation.Listen),
			builder => builder.UseApprover(PolicyServer.OWNER, approver));
		await using PolicyPeer peer = await PolicyPeer.LoginAsync(server.Listener.Connect(), Token);
		Task<bool> listening = peer.ListenAsync("127.0.0.1", Token);
		await Waiting.UntilAsync(() => approver.Calls == 1, Token);

		approver[0].Answer.SetResult(new SshApproval { Approved = accepted, Approver = "bob" });

		Assert.Equal(accepted, await listening);
	}

	// A policy that only refuses grants nothing, so an approval of what it alone holds lets nothing through.
	[Fact]
	[Trait("Case", "TC-POLICY-009")]
	public async Task HoldOfARestriction_GrantsNothing()
	{
		GatedApprover approver = new();
		HoldingRestriction restriction = new();
		await using PolicyServer server = await PolicyServer.StartWithRulesAsync(
			Token,
			// A rule about another network, so that there is a policy that could grant, and it does not here.
			static rules => rules.Sessions().Forward("198.51.100.0/24"),
			builder =>
			{
				builder.UseApprover(PolicyServer.OWNER, approver);
				builder.ConfigureForwarding(forwarding => forwarding.AddForwardingPolicy(PolicyServer.OWNER, "holding", restriction));
			});
		await using PolicyPeer peer = await PolicyPeer.LoginAsync(server.Listener.Connect(), Token);

		await Assert.ThrowsAsync<SshChannelOpenException>(async () => await peer.DirectAsync("192.0.2.80", 80, Token));
		Assert.Equal(1, restriction.Asked);
		Assert.Equal(0, approver.Calls);
	}

	[Theory]
	[InlineData("bob", true)]
	[InlineData("alice", false)]
	[InlineData(null, false)]
	[Trait("Case", "TC-POLICY-020")]
	public async Task HeldPath_IsReadOnlyWithTheAcceptanceOfSomeoneElse(string? name, bool read)
	{
		NamedApprover approver = new(name);
		ManualTimeProvider time = new();
		await using PolicyServer server = await PolicyServer.StartWithRulesAsync(
			Token,
			static rules =>
			{
				SshPathAccessRule held = new() { Folder = "/held", Effect = HELD };
				held.Operations.Add(SshPathOperation.Read);
				rules.Sessions().Session(SshSessionAccessKind.Subsystem, "sftp").Path("/").Paths.Add(held);
			},
			builder => builder.UseApprover(PolicyServer.OWNER, approver),
			time);
		System.IO.Directory.CreateDirectory(Path.Combine(server.Root, "held"));
		await File.WriteAllTextAsync(Path.Combine(server.Root, "held", "file"), "content", Token);
		await using PolicyPeer peer = await PolicyPeer.LoginAsync(server.Listener.Connect(), Token);
		await using ISshSftpClient sftp = await peer.SftpAsync(Token);
		using MemoryStream content = new();

		Task download = sftp.DownloadAsync("/held/file", content, cancellationToken: Token).AsTask();

		if (name == PolicyServer.USER)
		{
			// One's own acceptance leaves the request held until its time is up. The clock moves only once the approver has
			// answered, since a clock moved while the request is on its way ends more than the hold.
			await Waiting.UntilAsync(() => Recorded(server, SshAuditOutcome.Denied, "self"), Token);
			time.Advance(TimeSpan.FromMinutes(5));
		}

		Exception? failure = await Record.ExceptionAsync(() => download);
		Assert.Equal(read, failure is null);
		Assert.Equal(read ? "content".Length : 0, content.Length);
		SshApprovalRequest asked = Assert.IsType<SshApprovalRequest>(approver.Asked);
		Assert.Equal(("/held/file", SshPathOperation.Read), (asked.Path?.Path, asked.Path?.Operation));
	}

	[Fact]
	[Trait("Case", "TC-POLICY-021")]
	public async Task HeldPathWithoutAnApprover_IsDenied()
	{
		await using PolicyServer server = await PolicyServer.StartWithRulesAsync(
			Token,
			static rules => rules.Sessions().Session(SshSessionAccessKind.Subsystem, "sftp").Path("/", HELD));
		await File.WriteAllTextAsync(Path.Combine(server.Root, "file"), "content", Token);
		await using PolicyPeer peer = await PolicyPeer.LoginAsync(server.Listener.Connect(), Token);
		await using ISshSftpClient sftp = await peer.SftpAsync(Token);

		Assert.NotNull(await Record.ExceptionAsync(async () => await sftp.DownloadAsync("/file", Stream.Null, cancellationToken: Token)));
	}

	private Task<PolicyServer> StartLoginHoldingAsync(GatedApprover approver, TimeProvider? time = null) =>
		PolicyServer.StartWithRulesAsync(
			Token,
			static rules => rules.Session(SshSessionAccessKind.Login, effect: HELD),
			// A held login must be approved within the time for authentication, which these tests are not about.
			builder => builder
				.UseApprover(PolicyServer.OWNER, approver)
				.ConfigureTransport(static transport => transport.UpdateLimits(PolicyServer.OWNER, static limits => limits.AuthenticationTimeout = TimeSpan.FromMinutes(30))),
			time);

	private static bool Recorded(PolicyServer server, SshAuditOutcome outcome, string result) =>
		server.Audit.Events.Any(record => record.Type == SshAuditEventTypes.POLICY_DECISION
			&& record.Outcome == outcome
			&& record.Action == "approval"
			&& record.Properties["result"] == result);

	private sealed class NamedApprover(string? name) : ISshApprover
	{
		public SshApprovalRequest? Asked { get; private set; }

		public ValueTask<SshApproval> ApproveAsync(SshApprovalRequest request, CancellationToken cancellationToken = default)
		{
			Asked = request;

			return name is null
				? throw new InvalidOperationException("The double fails.")
				: ValueTask.FromResult(new SshApproval { Approved = true, Approver = name });
		}
	}

	private sealed class HoldingRestriction : ISshForwardingRestriction
	{
		public int Asked { get; private set; }

		public ValueTask<SshForwardingDecision> AuthorizeAsync(SshForwardingContext context, CancellationToken cancellationToken = default)
		{
			Asked++;

			return ValueTask.FromResult(SshForwardingDecision.RequireApproval);
		}
	}
}
