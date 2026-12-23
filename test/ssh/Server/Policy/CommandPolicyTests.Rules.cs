// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Server.Policy.Doubles;

using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Server.Policy;

/// <summary>The session rules asked directly, and through a server for what the rules say about a terminal.</summary>
/// <remarks>Specification: none (GoldBull design); RFC 4254 section 6 for the requests.</remarks>
public sealed partial class CommandPolicyTests
{
	private const SshSessionAccessKind LOGIN = SshSessionAccessKind.Login;
	private const SshSessionAccessKind SHELL = SshSessionAccessKind.Shell;
	private const SshSessionAccessKind COMMAND = SshSessionAccessKind.Command;
	private const SshSessionAccessKind ENVIRONMENT = SshSessionAccessKind.Environment;
	private const SshAccessRuleEffect ALLOW = SshAccessRuleEffect.Allow;
	private const SshAccessRuleEffect DENY = SshAccessRuleEffect.Deny;
	private const SshAccessRuleEffect APPROVAL = SshAccessRuleEffect.RequireApproval;

	[Fact]
	[Trait("Case", "TC-POLICY-002")]
	public async Task DenyAndApproval_WinInAnyOrderOfTheRules()
	{
		SshAccessPolicy policy = Sessions(
			Rule(COMMAND, DENY, "reboot"),
			Rule(COMMAND, ALLOW),
			Rule(COMMAND, APPROVAL, "deploy"),
			Rule(COMMAND, APPROVAL, "reboot"));

		Assert.Equal(SshAuthorizationDecision.Deny, await AskAsync(policy, "exec", "reboot"));
		Assert.Equal(SshAuthorizationDecision.RequireApproval, await AskAsync(policy, "exec", "deploy"));
		Assert.Equal(SshAuthorizationDecision.Allow, await AskAsync(policy, "exec", "date"));
	}

	// An authentication back end may take a name in any case. A restriction then still holds, and a grant does not spread.
	[Fact]
	[Trait("Case", "TC-POLICY-002")]
	public async Task UserName_InAnotherCaseKeepsRestrictionsAndGetsNoGrant()
	{
		SshAccessPolicy policy = Sessions(
			Rule(COMMAND, ALLOW, user: "alice"),
			Rule(COMMAND, ALLOW, "date"),
			Rule(COMMAND, DENY, "date", "alice"),
			Rule(COMMAND, APPROVAL, "deploy", "alice"));

		Assert.Equal(SshAuthorizationDecision.Abstain, await AskAsync(policy, "exec", "id", "ALICE"));
		Assert.Equal(SshAuthorizationDecision.Deny, await AskAsync(policy, "exec", "date", "ALICE"));
		Assert.Equal(SshAuthorizationDecision.RequireApproval, await AskAsync(policy, "exec", "deploy", "Alice"));
	}

	// The server stops a login on a denial alone, so a list of who may log in has to deny everyone else.
	[Fact]
	[Trait("Case", "TC-POLICY-001")]
	public async Task LoginRules_ThatGrantAreAListOfWhoMayLogIn()
	{
		SshAccessPolicy listed = Sessions(Rule(LOGIN, ALLOW, user: "alice"));
		SshAccessPolicy refusing = Sessions(Rule(LOGIN, DENY, user: "mallory"));

		Assert.Equal(SshAuthorizationDecision.Allow, await LoginAsync(listed, "alice"));
		Assert.Equal(SshAuthorizationDecision.Deny, await LoginAsync(listed, "bob"));
		Assert.Equal(SshAuthorizationDecision.Deny, await LoginAsync(listed, "Alice"));
		Assert.Equal(SshAuthorizationDecision.Deny, await LoginAsync(refusing, "Mallory"));
		Assert.Equal(SshAuthorizationDecision.Abstain, await LoginAsync(refusing, "bob"));
		Assert.Equal(SshAuthorizationDecision.Abstain, await LoginAsync(Sessions(Rule(COMMAND, ALLOW)), "bob"));
	}

	[Theory]
	[InlineData("pty-req")]
	[InlineData("window-change")]
	[InlineData("signal")]
	[InlineData("break")]
	[Trait("Case", "TC-POLICY-001")]
	public async Task TerminalRequests_ComeWithAShellGrantOnly(string request)
	{
		Assert.Equal(SshAuthorizationDecision.Allow, await AskAsync(Sessions(Rule(SHELL, ALLOW)), request));
		Assert.Equal(SshAuthorizationDecision.Allow, await AskAsync(Sessions(Rule(SHELL, APPROVAL)), request));
		Assert.Equal(SshAuthorizationDecision.Abstain, await AskAsync(Sessions(Rule(COMMAND, ALLOW)), request));
		Assert.Equal(SshAuthorizationDecision.Abstain, await AskAsync(Sessions(Rule(SHELL, ALLOW), Rule(SHELL, DENY, user: "alice")), request));
		Assert.Equal(SshAuthorizationDecision.Abstain, await AskAsync(Sessions(Rule(SHELL, ALLOW, user: "bob")), request));
		Assert.Equal(SshAuthorizationDecision.Abstain, await AskAsync(Sessions(), request));
	}

	[Fact]
	[Trait("Case", "TC-POLICY-005")]
	public async Task Variable_IsAllowedOnlyByItsNameAsWritten()
	{
		SshAccessPolicy policy = Sessions(
			Rule(SHELL, ALLOW),
			Rule(ENVIRONMENT, ALLOW, "LANG"),
			Rule(ENVIRONMENT, ALLOW, "Path"),
			Rule(ENVIRONMENT, DENY, "PATH"));

		Assert.Equal(SshAuthorizationDecision.Allow, await AskAsync(policy, "env", "LANG"));
		Assert.Equal(SshAuthorizationDecision.Abstain, await AskAsync(policy, "env", "lang"));
		Assert.Equal(SshAuthorizationDecision.Abstain, await AskAsync(policy, "env", "LD_PRELOAD"));
		Assert.Equal(SshAuthorizationDecision.Deny, await AskAsync(policy, "env", "Path"));
		Assert.Equal(SshAuthorizationDecision.Deny, await AskAsync(policy, "env", target: null));
	}

	[Fact]
	[Trait("Case", "TC-POLICY-005")]
	public async Task RequestWithoutWhatItNames_IsDeniedAndOtherRequestsAreLeftToOthers()
	{
		SshAccessPolicy policy = Sessions(Rule(SHELL, ALLOW), Rule(COMMAND, ALLOW), Rule(SshSessionAccessKind.Subsystem, ALLOW));

		Assert.Equal(SshAuthorizationDecision.Deny, await AskAsync(policy, "exec", target: null));
		Assert.Equal(SshAuthorizationDecision.Deny, await AskAsync(policy, "subsystem", target: null));
		Assert.Equal(SshAuthorizationDecision.Abstain, await AskAsync(policy, "x11-req"));
		Assert.Equal(SshAuthorizationDecision.Abstain, await AskAsync(policy, "agent-req"));
		// The names mean what the rules say on a session channel only.
		Assert.Equal(SshAuthorizationDecision.Abstain, await AskAsync(policy, "shell", channelType: "made-up"));
		Assert.Equal(SshAuthorizationDecision.Abstain, await OpenAsync(policy, "direct-tcpip"));
		Assert.Equal(SshAuthorizationDecision.Allow, await OpenAsync(policy, "session"));
		Assert.Equal(SshAuthorizationDecision.Allow, await OpenAsync(Sessions(Rule(LOGIN, ALLOW)), "session"));
		Assert.Equal(SshAuthorizationDecision.Abstain, await OpenAsync(Sessions(), "session"));
		Assert.Equal(SshAuthorizationDecision.Abstain, await OpenAsync(Sessions(Rule(COMMAND, ALLOW, user: "bob")), "session"));
		Assert.Equal(SshAuthorizationDecision.Abstain, await OpenAsync(Sessions(Rule(COMMAND, ALLOW, "date"), Rule(COMMAND, DENY)), "session"));
	}

	[Theory]
	[InlineData(COMMAND, ALLOW, "", null)]
	[InlineData(SHELL, ALLOW, "bash", null)]
	[InlineData(LOGIN, DENY, "x", null)]
	[InlineData(ENVIRONMENT, ALLOW, null, null)]
	[InlineData(ENVIRONMENT, APPROVAL, null, null)]
	[InlineData(COMMAND, DENY, null, " ")]
	[InlineData(COMMAND, (SshAccessRuleEffect)7, null, null)]
	[InlineData((SshSessionAccessKind)9, DENY, null, null)]
	[Trait("Case", "TC-POLICY-001")]
	public void RuleThatCannotBeApplied_IsRefused(SshSessionAccessKind kind, SshAccessRuleEffect effect, string? value, string? user) =>
		Assert.Throws<ArgumentException>(() => Sessions(Rule(kind, effect, value, user)));

	[Fact]
	[Trait("Case", "TC-POLICY-001")]
	public async Task RulesOfAPolicy_DoNotChangeAfterItIsMade()
	{
		SshAccessPolicyOptions options = new();
		SshSessionAccessRule rule = Rule(COMMAND, ALLOW, "date");
		options.Sessions.Add(rule);
		SshAccessPolicy policy = new(options);

		rule.Value = null;
		options.Sessions.Add(Rule(SHELL, ALLOW));

		Assert.Equal(SshAuthorizationDecision.Abstain, await AskAsync(policy, "exec", "id"));
		Assert.Equal(SshAuthorizationDecision.Abstain, await AskAsync(policy, "shell"));
	}

	[Fact]
	[Trait("Case", "TC-POLICY-001")]
	public async Task ServerWithARuleThatCannotBeApplied_DoesNotStart() =>
		await Assert.ThrowsAsync<OptionsValidationException>(async () =>
		{
			await using PolicyServer server = await PolicyServer.StartWithRulesAsync(
				Token,
				static rules => rules.Session(SshSessionAccessKind.Shell, "bash"));
		});

	[Fact]
	[Trait("Case", "TC-POLICY-003")]
	public async Task TerminalAndVariables_ReachAProgramOnlyAsTheRulesSayAndAreRecorded()
	{
		await using PolicyServer server = await PolicyServer.StartWithRulesAsync(
			Token,
			static rules => rules.Sessions().Session(SshSessionAccessKind.Environment, "LANG"));
		await using PolicyPeer peer = await PolicyPeer.LoginAsync(server.Listener.Connect(), Token);
		ISshChannel channel = await peer.Connection.OpenChannelAsync("session", cancellationToken: Token);

		Assert.True(await channel.SendRequestAsync(SshSessionRequests.PseudoTerminal(new SshTerminalRequest { Type = "vt100", Size = new SshTerminalSize(80, 24) }), Token));
		Assert.True(await channel.SendRequestAsync(SshSessionRequests.EnvironmentVariable("LANG", "C"), Token));
		Assert.False(await channel.SendRequestAsync(SshSessionRequests.EnvironmentVariable("LD_PRELOAD", "/tmp/x.so"), Token));

		await Waiting.UntilAsync(
			() => server.Audit.Events.Any(static record => record is { Type: SshAuditEventTypes.POLICY_DECISION, Outcome: SshAuditOutcome.Success, Action: "env", Target: "LANG" })
				&& server.Audit.Events.Any(static record => record is { Type: SshAuditEventTypes.POLICY_DECISION, Outcome: SshAuditOutcome.Success, Action: "pty-req" })
				&& server.Audit.Events.Any(static record => record is { Type: SshAuditEventTypes.POLICY_DECISION, Outcome: SshAuditOutcome.Denied, Target: "LD_PRELOAD" }),
			Token);
	}

	[Fact]
	[Trait("Case", "TC-POLICY-001")]
	public async Task CommandGrant_GivesNoTerminal()
	{
		await using PolicyServer server = await PolicyServer.StartWithRulesAsync(Token, static rules => rules.Session(SshSessionAccessKind.Command));
		await using PolicyPeer peer = await PolicyPeer.LoginAsync(server.Listener.Connect(), Token);
		ISshChannel channel = await peer.Connection.OpenChannelAsync("session", cancellationToken: Token);

		Assert.False(await channel.SendRequestAsync(SshSessionRequests.PseudoTerminal(new SshTerminalRequest { Type = "vt100", Size = new SshTerminalSize(80, 24) }), Token));
	}

	private static SshSessionAccessRule Rule(SshSessionAccessKind kind, SshAccessRuleEffect effect, string? value = null, string? user = null) =>
		new() { Kind = kind, Effect = effect, Value = value, UserName = user };

	private static SshAccessPolicy Sessions(params SshSessionAccessRule[] rules)
	{
		SshAccessPolicyOptions options = new();

		foreach (SshSessionAccessRule rule in rules)
		{
			options.Sessions.Add(rule);
		}

		return new SshAccessPolicy(options);
	}

	private static SshAuthenticatedUser User(string name) => new() { UserName = name, Methods = ["publickey"] };

	private ValueTask<SshAuthorizationDecision> AskAsync(SshAccessPolicy policy, string request, string? target = null, string user = PolicyServer.USER, string channelType = "session") =>
		policy.AuthorizeAsync(
			new SshAuthorizationRequest
			{
				Kind = SshAuthorizationKind.ChannelRequest,
				User = User(user),
				ChannelType = channelType,
				RequestName = request,
				Target = target,
			},
			Token);

	private ValueTask<SshAuthorizationDecision> OpenAsync(SshAccessPolicy policy, string channelType) =>
		policy.AuthorizeAsync(new SshAuthorizationRequest { Kind = SshAuthorizationKind.ChannelOpen, User = User(PolicyServer.USER), ChannelType = channelType }, Token);

	private ValueTask<SshAuthorizationDecision> LoginAsync(SshAccessPolicy policy, string user) =>
		policy.AuthorizeAsync(new SshAuthorizationRequest { Kind = SshAuthorizationKind.Login, User = User(user) }, Token);
}
