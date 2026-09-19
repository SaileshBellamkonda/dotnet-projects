// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.RegularExpressions;

namespace GoldBull.NetTiller.Governance.PolicyEngine;

/// <summary>
/// The rules of the engine, compiled once, and the decision they give for a request.
/// </summary>
/// <remarks>
/// <para>
/// <b>Compiled once.</b> <see cref="Create"/> reads the rules of the options and compiles every pattern, so a later change to the options changes nothing, and a pattern that the validation would refuse is refused again with the same fixed text.
/// </para>
/// <para>
/// <b>The decision.</b> A request is judged command by command. For one command, the rules that apply are those whose conditions on the context (device type, role, site and operation) the request meets and whose command condition, when they have one, the
/// command meets. Of those, the stricter effect wins whatever the specificity (a denial over a request for approval over an allowance), so an allowance never lifts a denial; among the rules of the winning effect the one with the highest specificity (the number of kinds of condition it has)
/// gives the reason code, then the code that sorts first, so the verdict is a function of the set of rules and never of their order. The commands are taken together: the request is as restricted as its most restricted command, and the first command that is that restricted gives the code,
/// except that a request whose commands need approval under different codes is refused with <see cref="MIXED_APPROVAL_CODE"/>. A request with no command is judged by the rules that have no command condition. A request that no rule matches gets the default effect of the options, an allowance
/// unless the options say otherwise.
/// </para>
/// <para>
/// <b>Without a context.</b> A session that was built by hand has no context, so the role, the site and the operation are not known. The device type and the text always are. A rule that has one of the three conditions and restricts (a denial or a request
/// for approval) applies, because a restriction that cannot be ruled out is kept, and an allowance with such a condition does not, because an allowance that cannot be shown to apply is not given; that matters when the default effect is a denial, where it is what keeps such a write refused.
/// </para>
/// <para>
/// <b>Time.</b> A match that runs out of time (<see cref="PolicyEngineOptions.MatchTimeout"/>) is a denial with the reason code <see cref="TIMED_OUT_CODE"/>; the exception is never passed on, because it can quote the text.
/// </para>
/// </remarks>
internal sealed class PolicyRuleSet
{
	/// <summary>The reason code of a request whose match ran out of time.</summary>
	internal const string TIMED_OUT_CODE = "policy.timeout";

	/// <summary>The reason code of a request whose commands need approval under more than one reason code: the engine answers one code per call, and the request is refused up front so that no command of a batch runs before another is refused in the middle of it.</summary>
	internal const string MIXED_APPROVAL_CODE = "policy.approval-mixed";

	/// <summary>The message of a default effect that is not an allowance or a denial.</summary>
	internal const string UNDEFINED_DEFAULT_MESSAGE = "The default effect of the policy engine is not Allow or Deny.";

	private readonly CompiledRule[] _rules;

	private readonly PolicyVerdict _unmatched;

	private PolicyRuleSet(CompiledRule[] rules, List<Regex> patterns, PolicyVerdict unmatched)
	{
		_rules = rules;
		Patterns = patterns;
		_unmatched = unmatched;
	}

	/// <summary>Gets every compiled pattern of the set, for the sites and the commands of every rule.</summary>
	/// <value>The patterns, in the order of the rules.</value>
	internal IReadOnlyList<Regex> Patterns { get; }

	/// <summary>Creates the rule set of the options.</summary>
	/// <param name="options">The options; the rules are read once, so a later change to them changes nothing.</param>
	/// <returns>The rule set.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The default effect is not an allowance or a denial, a rule has no effect or an effect that is not defined, a reason code is outside the grammar, or a pattern is null, empty or white space, has more characters than <see cref="PolicyEngineOptions.MaxPatternLength"/>, is not a regular expression, or cannot run on the linear-time engine; the message is fixed text that never repeats the pattern or the code, and no inner exception is chained for the same reason.</exception>
	internal static PolicyRuleSet Create(PolicyEngineOptions options)
	{
		ArgumentNullException.ThrowIfNull(options);

		// A default that is neither an allowance nor a denial is never taken for an allowance.
		PolicyVerdict unmatched = options.DefaultEffect switch
		{
			PolicyEffect.Allow => PolicyVerdict.Allowed,
			PolicyEffect.Deny => new PolicyVerdict(PolicyEffect.Deny, CommandPolicyDecision.DENIED_CODE),
			_ => throw new ArgumentException(UNDEFINED_DEFAULT_MESSAGE, nameof(options)),
		};

		List<Regex> patterns = [];
		CompiledRule[] rules = new CompiledRule[options.Rules.Count];
		for (int index = 0; index < rules.Length; index++)
		{
			rules[index] = CompiledRule.From(options.Rules[index], options, patterns);
		}

		return new PolicyRuleSet(rules, patterns, unmatched);
	}

	/// <summary>Decides what the engine does with a request.</summary>
	/// <param name="deviceType">The base device type of the device.</param>
	/// <param name="context">The context of the call, or <see langword="null"/> for a session that has none.</param>
	/// <param name="texts">The commands or lines of the request, or the exact writes of a session; empty for a request with no command.</param>
	/// <returns>The verdict: the effect and the reason code of the rule that decided, or an allowance when no rule matched.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="deviceType"/> or <paramref name="texts"/> is <see langword="null"/>, or <paramref name="texts"/> holds <see langword="null"/>.</exception>
	internal PolicyVerdict Decide(string deviceType, PolicyContext? context, IReadOnlyList<string> texts)
	{
		ArgumentNullException.ThrowIfNull(deviceType);
		ArgumentNullException.ThrowIfNull(texts);

		foreach (string text in texts)
		{
			ArgumentNullException.ThrowIfNull(text, nameof(texts));
		}

		try
		{
			return DecideCore(deviceType, context, texts);
		}
		catch (RegexMatchTimeoutException)
		{
			// The exception can quote the text, so only the code is kept.
			return new PolicyVerdict(PolicyEffect.Deny, TIMED_OUT_CODE);
		}
	}

	// The stricter effect wins whatever the specificity; among the rules of that effect the more specific rule gives the code, then the code that sorts first.
	private static bool Beats(CompiledRule candidate, CompiledRule? best) =>
		best is null
		|| candidate.Severity > best.Severity
		|| (candidate.Severity == best.Severity && (candidate.Specificity > best.Specificity || (candidate.Specificity == best.Specificity && string.CompareOrdinal(candidate.ReasonCode, best.ReasonCode) < 0)));

	private PolicyVerdict VerdictOf(CompiledRule? decisive) => decisive is null ? _unmatched : new PolicyVerdict(decisive.Effect, decisive.ReasonCode);

	private PolicyVerdict DecideCore(string deviceType, PolicyContext? context, IReadOnlyList<string> texts)
	{
		List<CompiledRule> applicable = [];
		foreach (CompiledRule rule in _rules)
		{
			if (rule.MeetsContext(deviceType, context))
			{
				applicable.Add(rule);
			}
		}

		if (texts.Count == 0)
		{
			return VerdictOf(Best(applicable, hasText: false, default));
		}

		PolicyVerdict verdict = default;
		string? approvalCode = null;
		bool mixed = false;
		for (int index = 0; index < texts.Count; index++)
		{
			PolicyVerdict ofText = VerdictOf(Best(applicable, hasText: true, texts[index].AsSpan().Trim()));
			if (ofText.Effect == PolicyEffect.RequireApproval)
			{
				approvalCode ??= ofText.ReasonCode;
				mixed |= !string.Equals(approvalCode, ofText.ReasonCode, StringComparison.Ordinal);
			}

			if (index == 0 || CompiledRule.SeverityOf(ofText.Effect) > CompiledRule.SeverityOf(verdict.Effect))
			{
				verdict = ofText;
			}
		}

		// The engine answers one code per call and a gate that judges the commands one by one would refuse the later one after the earlier one had run: the request is refused before anything runs.
		return verdict.Effect == PolicyEffect.RequireApproval && mixed ? new PolicyVerdict(PolicyEffect.Deny, MIXED_APPROVAL_CODE) : verdict;
	}

	// A request with no command (hasText is false) is judged by the rules that have no command condition only.
	private static CompiledRule? Best(List<CompiledRule> applicable, bool hasText, ReadOnlySpan<char> text)
	{
		CompiledRule? best = null;
		foreach (CompiledRule rule in applicable)
		{
			if ((hasText ? rule.MeetsText(text) : !rule.HasCommands) && Beats(rule, best))
			{
				best = rule;
			}
		}

		return best;
	}
}
