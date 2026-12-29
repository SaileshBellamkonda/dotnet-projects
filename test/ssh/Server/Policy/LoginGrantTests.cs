// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Policy;

/// <summary>Who the access policy lets log in.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LoginGrantTests
{
	private const string USER = "alice";

	// Without a rule about logging in, only a user some rule grants something to may log in.
	[Theory]
	[InlineData("nothing", SshAuthorizationDecision.Abstain)]
	[InlineData("shell", SshAuthorizationDecision.Allow)]
	[InlineData("command held for approval", SshAuthorizationDecision.Allow)]
	[InlineData("subsystem", SshAuthorizationDecision.Allow)]
	[InlineData("forwarding", SshAuthorizationDecision.Allow)]
	[InlineData("path", SshAuthorizationDecision.Allow)]
	[InlineData("only denials", SshAuthorizationDecision.Abstain)]
	[InlineData("shell taken back", SshAuthorizationDecision.Abstain)]
	[InlineData("another user's shell", SshAuthorizationDecision.Abstain)]
	[InlineData("shell of the name in another case", SshAuthorizationDecision.Abstain)]
	[Trait("Case", "TC-POLICY-029")]
	public async Task NoLoginRule_AllowsTheLoginOfAUserWithAGrant(string rules, SshAuthorizationDecision expected)
	{
		SshAccessPolicyOptions options = new();
		SshSessionAccessRule shell = new() { Effect = SshAccessRuleEffect.Allow, Kind = SshSessionAccessKind.Shell };

		switch (rules)
		{
			case "shell":
				options.Sessions.Add(shell);
				break;
			case "command held for approval":
				options.Sessions.Add(new() { Effect = SshAccessRuleEffect.RequireApproval, Kind = SshSessionAccessKind.Command, Value = "deploy" });
				break;
			case "subsystem":
				options.Sessions.Add(new() { Effect = SshAccessRuleEffect.Allow, Kind = SshSessionAccessKind.Subsystem, Value = "sftp" });
				break;
			case "forwarding":
				options.Forwarding.Add(new() { Effect = SshAccessRuleEffect.Allow, Operation = SshForwardingOperation.Connect, Network = "192.0.2.0/24" });
				break;
			case "path":
				options.Paths.Add(new() { Effect = SshAccessRuleEffect.Allow, Folder = "/srv" });
				break;
			case "only denials":
				options.Sessions.Add(new() { Effect = SshAccessRuleEffect.Deny, Kind = SshSessionAccessKind.Shell });
				options.Forwarding.Add(new() { Effect = SshAccessRuleEffect.Deny, Operation = SshForwardingOperation.Connect });
				options.Paths.Add(new() { Effect = SshAccessRuleEffect.Deny, Folder = "/srv" });
				break;
			case "shell taken back":
				options.Sessions.Add(shell);
				options.Sessions.Add(new() { Effect = SshAccessRuleEffect.Deny, Kind = SshSessionAccessKind.Shell });
				break;
			case "another user's shell":
				shell.UserName = "bob";
				options.Sessions.Add(shell);
				break;
			case "shell of the name in another case":
				shell.UserName = "Alice";
				options.Sessions.Add(shell);
				break;
		}

		Assert.Equal(expected, await LoginAsync(options));
	}

	// Rules about logging in are the list: a grant of something else does not put a user on it.
	[Theory]
	[InlineData("bob", SshAuthorizationDecision.Deny)]
	[InlineData(USER, SshAuthorizationDecision.Allow)]
	[Trait("Case", "TC-POLICY-029")]
	public async Task LoginRules_AreTheList(string listed, SshAuthorizationDecision expected)
	{
		SshAccessPolicyOptions options = new();
		options.Sessions.Add(new() { Effect = SshAccessRuleEffect.Allow, Kind = SshSessionAccessKind.Login, UserName = listed });
		options.Sessions.Add(new() { Effect = SshAccessRuleEffect.Allow, Kind = SshSessionAccessKind.Shell });

		Assert.Equal(expected, await LoginAsync(options));
	}

	private static ValueTask<SshAuthorizationDecision> LoginAsync(SshAccessPolicyOptions options) =>
		new SshAccessPolicy(options).AuthorizeAsync(
			new SshAuthorizationRequest { Kind = SshAuthorizationKind.Login, User = new SshAuthenticatedUser { UserName = USER, Methods = ["password"] } },
			TestContext.Current.CancellationToken);
}
