// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Policy;

/// <summary>The rules about logging in, shells, commands, subsystems and variables, copied from the options.</summary>
/// <remarks>Specification: RFC 4252 section 5; RFC 4254 sections 5.1, 6.4 to 6.9.</remarks>
internal sealed class SshSessionAccessRules(IEnumerable<SshSessionAccessRule> rules)
{
	private const string PSEUDO_TERMINAL = SshSessionRequestNames.PSEUDO_TERMINAL;

	private readonly Rule[] _rules = [.. rules.Select(static rule => new Rule(rule.Effect, rule.Kind, rule.Value, rule.UserName))];

	public SshAuthorizationDecision Decide(SshAuthorizationRequest request)
	{
		if (request.User?.UserName is not { Length: > 0 } user)
		{
			return SshAuthorizationDecision.Deny;
		}

		return request.Kind switch
		{
			SshAuthorizationKind.Login => Login(user),
			// The channel alone does nothing; what is asked on it is judged by itself.
			SshAuthorizationKind.ChannelOpen when request.ChannelType == SshChannelTypes.SESSION =>
				Enum.GetValues<SshSessionAccessKind>().Any(kind => Granted(user, kind)) ? SshAuthorizationDecision.Allow : SshAuthorizationDecision.Abstain,
			SshAuthorizationKind.ChannelRequest when request.ChannelType == SshChannelTypes.SESSION => Request(user, request.RequestName, request.Target),
			_ => SshAuthorizationDecision.Abstain,
		};
	}

	/// <summary>Gets whether a rule gives a user something to do once logged in.</summary>
	public bool Grants(string user) =>
		Enum.GetValues<SshSessionAccessKind>().Any(kind => kind != SshSessionAccessKind.Login && Granted(user, kind));

	private SshAuthorizationDecision Request(string user, string? name, string? target) => name switch
	{
		SshSessionRequestNames.SHELL => Judge(user, SshSessionAccessKind.Shell, value: null),
		SshSessionRequestNames.EXEC => Named(user, SshSessionAccessKind.Command, target),
		SshSessionRequestNames.SUBSYSTEM => Named(user, SshSessionAccessKind.Subsystem, target),
		SshSessionRequestNames.ENVIRONMENT => Named(user, SshSessionAccessKind.Environment, target),
		PSEUDO_TERMINAL or SshSessionRequestNames.WINDOW_CHANGE or SshSessionRequestNames.SIGNAL or SshSessionRequestNames.BREAK =>
			Granted(user, SshSessionAccessKind.Shell) ? SshAuthorizationDecision.Allow : SshAuthorizationDecision.Abstain,
		_ => SshAuthorizationDecision.Abstain,
	};

	private SshAuthorizationDecision Named(string user, SshSessionAccessKind kind, string? value) =>
		value is null ? SshAuthorizationDecision.Deny : Judge(user, kind, value);

	private SshAuthorizationDecision Login(string user)
	{
		SshAuthorizationDecision decision = Judge(user, SshSessionAccessKind.Login, value: null);

		// A list of who may log in denies whoever is not on it, also where another policy would allow.
		return decision == SshAuthorizationDecision.Abstain && _rules.Any(static rule => rule.Kind == SshSessionAccessKind.Login && rule.Effect != SshAccessRuleEffect.Deny)
			? SshAuthorizationDecision.Deny
			: decision;
	}

	private SshAuthorizationDecision Judge(string user, SshSessionAccessKind kind, string? value)
	{
		bool denied = false;
		bool held = false;
		bool allowed = false;

		foreach (Rule rule in _rules)
		{
			if (rule.Kind != kind || !SshAccessRuleMatch.IsFor(rule.UserName, user, rule.Effect) || !Names(rule, value))
			{
				continue;
			}

			denied |= rule.Effect == SshAccessRuleEffect.Deny;
			held |= rule.Effect == SshAccessRuleEffect.RequireApproval;
			allowed |= rule.Effect == SshAccessRuleEffect.Allow;
		}

		return SshAccessRuleMatch.Combine(denied, held, allowed);
	}

	// Whether a rule gives the user anything of a kind that no rule takes back.
	private bool Granted(string user, SshSessionAccessKind kind) => _rules.Any(rule =>
		rule.Kind == kind
		&& rule.Effect != SshAccessRuleEffect.Deny
		&& SshAccessRuleMatch.IsFor(rule.UserName, user, rule.Effect)
		&& Judge(user, kind, rule.Value) != SshAuthorizationDecision.Deny);

	// A rule without a value is for every one. A variable is denied whatever its case, as some systems read it so.
	private static bool Names(Rule rule, string? value) =>
		rule.Value is null
		|| string.Equals(
			rule.Value,
			value,
			rule.Kind == SshSessionAccessKind.Environment && rule.Effect == SshAccessRuleEffect.Deny ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

	private sealed record Rule(SshAccessRuleEffect Effect, SshSessionAccessKind Kind, string? Value, string? UserName);
}
