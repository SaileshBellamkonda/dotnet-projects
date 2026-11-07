// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.NetTiller.Governance.PolicyEngine.PolicyRules;

namespace GoldBull.NetTiller.Governance.PolicyEngine;

/// <summary>
/// Property tests of the precedence of the rules, run exhaustively on small finite spaces instead of by sampling: a denial beats an approval beats an allowance for every combination of conditions and whatever the specificity, the specificity only picks the reason code
/// among the rules of the winning effect, the decision does not depend on the order of the rules (every permutation of a pool of rules, against a table of requests with the verdicts written out), and a rule that does not match or a copy of a rule changes nothing.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PolicyPrecedenceTests
{
	private static readonly PolicyEffect[] _effects = [PolicyEffect.Allow, PolicyEffect.RequireApproval, PolicyEffect.Deny];

	private static readonly (string Role, string DeviceType, string Site, DeviceOperationKind Operation, string Command) _request = ("operator", "cisco_ios", @"\.lon1\.", DeviceOperationKind.SendConfig, "^no router");

	private static PolicyRule WithConditions(PolicyEffect effect, int mask, string? reasonCode = null)
	{
		PolicyRule rule = Rule(effect, reasonCode);
		if ((mask & 1) != 0)
		{
			rule.Roles.Add(_request.Role);
		}

		if ((mask & 2) != 0)
		{
			rule.DeviceTypes.Add(_request.DeviceType);
		}

		if ((mask & 4) != 0)
		{
			rule.Sites.Add(_request.Site);
		}

		if ((mask & 8) != 0)
		{
			rule.Operations.Add(_request.Operation);
		}

		if ((mask & 16) != 0)
		{
			rule.Commands.Add(_request.Command);
		}

		return rule;
	}

	private static PolicyContext RequestContext(string host = LONDON_HOST, OperationActor? actor = null, DeviceOperationKind kind = DeviceOperationKind.SendCommand, string deviceType = "cisco_ios") => Context(kind, host, deviceType, actor);

	private static IEnumerable<T[]> Permutations<T>(T[] items)
	{
		if (items.Length <= 1)
		{
			yield return items;
			yield break;
		}

		for (int index = 0; index < items.Length; index++)
		{
			T[] rest = [.. items[..index], .. items[(index + 1)..]];
			foreach (T[] tail in Permutations(rest))
			{
				yield return [items[index], .. tail];
			}
		}
	}

	/// <summary>
	/// Verifies, for every combination of the five conditions (all 32) and every pair of effects, in both orders of the rules, that two rules with the same conditions, which a request meets together, give the stricter effect: a denial beats an approval, which
	/// beats an allowance.
	/// </summary>
	[Fact]
	public void Decide_OfTwoRulesWithTheSameConditions_GivesTheStricterEffect_ForEveryCombinationOfConditions()
	{
		// Arrange
		PolicyContext context = RequestContext(kind: _request.Operation, actor: Actor(_request.Role));
		int checkedCombinations = 0;

		// Act and Assert
		for (int mask = 0; mask < 32; mask++)
		{
			foreach (PolicyEffect first in _effects)
			{
				foreach (PolicyEffect second in _effects)
				{
					PolicyEffect expected = _effects[Math.Max(Array.IndexOf(_effects, first), Array.IndexOf(_effects, second))];
					PolicyRule a = WithConditions(first, mask);
					PolicyRule b = WithConditions(second, mask);

					PolicyEffect forward = SetOf(a, b).Decide("cisco_ios", context, ["no router bgp 1"]).Effect;
					PolicyEffect backward = SetOf(b, a).Decide("cisco_ios", context, ["no router bgp 1"]).Effect;

					Assert.True(expected == forward && expected == backward, $"mask {mask}, {first} and {second}: expected {expected}, got {forward} and {backward}.");
					checkedCombinations++;
				}
			}
		}

		Assert.Equal(32 * 3 * 3, checkedCombinations);
	}

	/// <summary>
	/// Verifies, for every combination of the five conditions and every pair of effects, that a rule with one more condition than another never overrides the stricter effect, in either order of the rules: the stricter effect wins with its own code, and when the effects are
	/// equal the narrow rule gives the code, though its code sorts last, so a narrow allowance is never an exception to a broad denial or approval.
	/// </summary>
	[Fact]
	public void Decide_OfARuleWithOneMoreCondition_GivesTheStricterEffect_AndTheCodeOfTheNarrowRuleOnEqualEffects()
	{
		// Arrange
		PolicyContext context = RequestContext(kind: _request.Operation, actor: Actor(_request.Role));
		int checkedCombinations = 0;

		// Act and Assert
		for (int mask = 0; mask < 32; mask++)
		{
			for (int extra = 0; extra < 5; extra++)
			{
				int bit = 1 << extra;
				if ((mask & bit) != 0)
				{
					continue;
				}

				foreach (PolicyEffect broad in _effects)
				{
					foreach (PolicyEffect narrow in _effects)
					{
						PolicyRule broadRule = WithConditions(broad, mask, "policy.aa-broad");
						PolicyRule narrowRule = WithConditions(narrow, mask | bit, "policy.zz-narrow");
						PolicyVerdict expected = narrow == broad || CompiledRule.SeverityOf(narrow) > CompiledRule.SeverityOf(broad) ? new(narrow, "policy.zz-narrow") : new(broad, "policy.aa-broad");

						PolicyVerdict forward = SetOf(broadRule, narrowRule).Decide("cisco_ios", context, ["no router bgp 1"]);
						PolicyVerdict backward = SetOf(narrowRule, broadRule).Decide("cisco_ios", context, ["no router bgp 1"]);

						Assert.True(expected == forward && expected == backward, $"mask {mask} plus condition {extra}, broad {broad}, narrow {narrow}: expected {expected}, got {forward} and {backward}.");
						checkedCombinations++;
					}
				}
			}
		}

		Assert.Equal(80 * 9, checkedCombinations);
	}

	/// <summary>
	/// Verifies that the decision does not depend on the order of the rules: every one of the 720 orders of a pool of six rules (ties between effects, ties between codes, a narrow exception and a request-level rule) gives, for each request of a table,
	/// the verdict that the table states.
	/// </summary>
	[Fact]
	public void Decide_DoesNotDependOnTheOrderOfTheRules_ForEveryOrderOfAPool()
	{
		// Arrange
		PolicyRule[] pool =
		[
			Rule(PolicyEffect.Deny, "policy.zeta", commands: ["^reload"]),
			Rule(PolicyEffect.Deny, "policy.alpha", commands: ["^reload"]),
			Rule(PolicyEffect.Allow, roles: ["admin"], commands: ["^reload"]),
			Rule(PolicyEffect.RequireApproval, commands: ["^write"]),
			Rule(PolicyEffect.Allow, commands: ["^write"]),
			Rule(PolicyEffect.Deny, sites: [@"\.nyc1\."]),
		];
		(string Name, string Host, string Role, string[] Commands, PolicyVerdict Expected)[] table =
		[
			("operator reloads in London", LONDON_HOST, "operator", ["reload"], new(PolicyEffect.Deny, "policy.alpha")),
			("admin reloads in London", LONDON_HOST, "admin", ["reload"], new(PolicyEffect.Deny, "policy.alpha")),
			("operator writes in London", LONDON_HOST, "operator", ["write memory"], new(PolicyEffect.RequireApproval, "policy.approval-required")),
			("operator shows in London", LONDON_HOST, "operator", ["show clock"], new(PolicyEffect.Allow, "policy.allowed")),
			("operator shows in New York", NEW_YORK_HOST, "operator", ["show clock"], new(PolicyEffect.Deny, "policy.denied")),
			("admin reloads in New York", NEW_YORK_HOST, "admin", ["reload"], new(PolicyEffect.Deny, "policy.alpha")),
			("operator writes in New York", NEW_YORK_HOST, "operator", ["write memory"], new(PolicyEffect.Deny, "policy.denied")),
			("operator batch in London", LONDON_HOST, "operator", ["show clock", "reload"], new(PolicyEffect.Deny, "policy.alpha")),
		];
		int checkedOrders = 0;

		// Act and Assert
		foreach (PolicyRule[] order in Permutations(pool))
		{
			PolicyRuleSet rules = SetOf(order);
			foreach ((string name, string host, string role, string[] commands, PolicyVerdict expected) in table)
			{
				PolicyVerdict verdict = rules.Decide("cisco_ios", RequestContext(host, Actor(role)), commands);
				Assert.True(expected == verdict, $"{name}: expected {expected}, got {verdict}, for the order {string.Join(',', order.Select(rule => Array.IndexOf(pool, rule)))}.");
			}

			checkedOrders++;
		}

		Assert.Equal(720, checkedOrders);
	}

	/// <summary>
	/// Verifies that a rule that cannot match any request of the table, in any of its conditions, and a second copy of each rule of the pool change no verdict.
	/// </summary>
	[Fact]
	public void Decide_IsUnchangedByARuleThatNeverMatches_AndByACopyOfARule()
	{
		// Arrange
		PolicyRule[] pool =
		[
			Rule(PolicyEffect.Deny, "policy.alpha", commands: ["^reload"]),
			Rule(PolicyEffect.Allow, roles: ["admin"], commands: ["^reload"]),
			Rule(PolicyEffect.RequireApproval, commands: ["^write"]),
			Rule(PolicyEffect.Deny, sites: [@"\.nyc1\."]),
		];
		PolicyRule[] neverMatching =
		[
			Rule(PolicyEffect.Deny, roles: ["nobody"]),
			Rule(PolicyEffect.Deny, deviceTypes: ["no_such_device"]),
			Rule(PolicyEffect.Deny, sites: [@"\.mars9\."]),
			Rule(PolicyEffect.Deny, operations: [DeviceOperationKind.TransferFile]),
			Rule(PolicyEffect.Deny, commands: ["^no such command$"]),
			Rule(PolicyEffect.Allow, "policy.never", roles: ["nobody"], commands: ["^reload"]),
		];
		(string Host, string Role, string[] Commands)[] requests =
		[
			(LONDON_HOST, "operator", ["reload"]),
			(LONDON_HOST, "admin", ["reload"]),
			(LONDON_HOST, "operator", ["write memory"]),
			(NEW_YORK_HOST, "operator", ["show clock"]),
			(NEW_YORK_HOST, "admin", ["reload", "write memory"]),
		];
		PolicyRuleSet baseline = SetOf(pool);

		// Act and Assert
		foreach ((string host, string role, string[] commands) in requests)
		{
			PolicyContext context = RequestContext(host, Actor(role));
			PolicyVerdict expected = baseline.Decide("cisco_ios", context, commands);

			Assert.Equal(expected, SetOf([.. pool, .. neverMatching]).Decide("cisco_ios", context, commands));
			Assert.Equal(expected, SetOf([.. neverMatching, .. pool]).Decide("cisco_ios", context, commands));
			foreach (PolicyRule copied in pool)
			{
				Assert.Equal(expected, SetOf([.. pool, Copy(copied)]).Decide("cisco_ios", context, commands));
			}
		}
	}

	private static PolicyRule Copy(PolicyRule rule) => Rule(rule.Effect!.Value, rule.ReasonCode, [.. rule.Roles], [.. rule.DeviceTypes], [.. rule.Sites], [.. rule.Operations], [.. rule.Commands]);
}
