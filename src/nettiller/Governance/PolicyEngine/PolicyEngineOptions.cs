// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Governance.PolicyEngine;

/// <summary>
/// The rules of the policy engine and the limits they are held to: how long the pattern of a rule may be, how long one match of a pattern may run, whether patterns ignore case, and what the engine does with a request that no rule matches.
/// </summary>
/// <remarks>
/// <para>
/// The options belong to the whole container, not to a credential domain, because governance is shared by every domain: they are the options without a name. <see cref="PolicyEngineBuilderExtensions.AddPolicyEngine"/> binds them from the
/// configuration section <c>NetTiller:Governance:PolicyEngine</c> and validates them when the host starts, so an invalid value fails the start of the application with a message that names the option and its limits and never the value.
/// The container must provide <c>IConfiguration</c> (every ASP.NET Core and Generic Host application does).
/// </para>
/// <para>
/// <b>Rules.</b> <see cref="Rules"/> is the list of rules that the engine decides by, from configuration (<c>NetTiller:Governance:PolicyEngine:Rules:0:Effect</c> and so on) and from <see cref="PolicyEngineBuilderExtensions.UpdatePolicyEngine"/>; see <see cref="PolicyRule"/> for the conditions, the precedence
/// and the patterns. The rules are read and compiled once, when the engine is first used, and a change to the configuration afterwards changes nothing. The limits are those that the engine holds every pattern to: a pattern is matched by an engine that cannot backtrack, so a hostile
/// pattern or a hostile input cannot make a match run for ever; <see cref="MatchTimeout"/> is the backstop that ends a match that runs long anyway (the request is then refused, with the reason code <c>policy.timeout</c>), and <see cref="MaxPatternLength"/> keeps a pattern
/// small enough to be reviewed by a person. A pattern or a rule that breaks a rule of the validation fails the start of the host with a message that names the rule and the pattern by position and never quotes it.
/// </para>
/// </remarks>
public sealed class PolicyEngineOptions
{
	/// <summary>The longest pattern <see cref="MaxPatternLength"/> can allow, in characters.</summary>
	internal const int MAX_PATTERN_LENGTH_LIMIT = 1024;

	/// <summary>Gets or sets the longest pattern a rule may have, in characters.</summary>
	/// <value>From 1 to 1024. The default is 256.</value>
	public int MaxPatternLength { get; set; } = 256;

	/// <summary>Gets or sets the longest time one match of a pattern may run before the match is stopped.</summary>
	/// <value>A time greater than zero and at most five seconds. The default is 100 milliseconds.</value>
	public TimeSpan MatchTimeout { get; set; } = TimeSpan.FromMilliseconds(100);

	/// <summary>Gets or sets whether the patterns of the rules ignore case.</summary>
	/// <value><see langword="true"/> (the default) to match the patterns of <see cref="PolicyRule.Sites"/> and <see cref="PolicyRule.Commands"/> without regard to case, using the invariant culture; <see langword="false"/> to match them case-sensitively.</value>
	public bool IgnoreCase { get; set; } = true;

	/// <summary>Gets or sets what the engine does with a request that no rule matches.</summary>
	/// <value><see cref="PolicyEffect.Allow"/> (the default) or <see cref="PolicyEffect.Deny"/>; the validation refuses <see cref="PolicyEffect.RequireApproval"/> and a value that is not an effect.</value>
	/// <remarks>
	/// <para>
	/// With the default, an allowance, rules that allow change nothing: the engine allows what no rule denies or sends for approval, and an engine that has only rules that allow is a no-op. With <see cref="PolicyEffect.Deny"/> the engine is a list of what is allowed: a request is allowed only when a rule
	/// that allows it matches and no rule denies it or sends it for approval, and every other request is refused with the reason code <c>policy.denied</c>. The default applies to every request that no rule matches, whatever it is: at the write gate that includes a save, the comment of a commit, the line that enters
	/// configuration mode and the text of an upload (its direction and path), so a list of what is allowed needs rules that allow those too. It applies without a context as well, where an allowance that needs the role, the site or the operation is not given (see <see cref="PolicyRule"/>), so a session built
	/// by hand is refused what the list allows only for such a rule. A denying default is also how an anonymous caller is restricted, because a rule on a role does not apply to a caller without roles. The reference policy of the core is a list of what is allowed in the same sense.
	/// </para>
	/// </remarks>
	public PolicyEffect DefaultEffect { get; set; } = PolicyEffect.Allow;

	/// <summary>Gets the rules that the engine decides by.</summary>
	/// <value>A list of rules, empty by default (the engine then allows every request); never <see langword="null"/>. The order of the rules does not matter.</value>
	[SuppressMessage("Design", "CA1002:Do not expose generic lists", Justification = "Options classes expose a mutable list so configuration binding and callers can append rules.")]
	public List<PolicyRule> Rules { get; } = [];
}
