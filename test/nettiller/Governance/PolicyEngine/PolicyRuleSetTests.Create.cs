// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.RegularExpressions;
using static GoldBull.NetTiller.Governance.PolicyEngine.PolicyRules;

namespace GoldBull.NetTiller.Governance.PolicyEngine;

public sealed partial class PolicyRuleSetTests
{
	/// <summary>
	/// Verifies that every compiled pattern runs on the linear-time engine, with the invariant culture and the configured backstop time, and ignores case only when the options say so.
	/// </summary>
	/// <param name="ignoreCase">The option.</param>
	/// <param name="expected">The options that every compiled pattern carries.</param>
	[Theory]
	[InlineData(true, RegexOptions.NonBacktracking | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
	[InlineData(false, RegexOptions.NonBacktracking | RegexOptions.CultureInvariant)]
	public void Create_CompilesEveryPatternOnTheLinearTimeEngineWithTheConfiguredTimeout(bool ignoreCase, RegexOptions expected)
	{
		// Arrange
		PolicyEngineOptions options = Options(Rule(PolicyEffect.Deny, sites: ["a", "b"], commands: ["c"]), Rule(PolicyEffect.Allow, commands: ["d", "e"]));
		options.IgnoreCase = ignoreCase;
		options.MatchTimeout = TimeSpan.FromMilliseconds(250);

		// Act
		PolicyRuleSet rules = PolicyRuleSet.Create(options);

		// Assert
		Assert.Equal(5, rules.Patterns.Count);
		Assert.All(rules.Patterns, pattern => Assert.Equal(expected, pattern.Options));
		Assert.All(rules.Patterns, static pattern => Assert.Equal(TimeSpan.FromMilliseconds(250), pattern.MatchTimeout));
	}

	/// <summary>
	/// Verifies that the rules are read when the set is created: a rule added to the options afterwards changes nothing.
	/// </summary>
	[Fact]
	public void Create_ReadsTheRulesOnce()
	{
		// Arrange
		PolicyEngineOptions options = Options(Rule(PolicyEffect.Deny, commands: ["^reload"]));
		PolicyRuleSet rules = PolicyRuleSet.Create(options);

		// Act
		options.Rules[0].Commands[0] = "^nothing";
		options.Rules.Add(Rule(PolicyEffect.Deny, commands: ["^show"]));
		PolicyVerdict reload = rules.Decide("linux", Context(), ["reload"]);
		PolicyVerdict show = rules.Decide("linux", Context(), ["show clock"]);

		// Assert
		Assert.Equal(Deny(), reload);
		Assert.Equal(Allow(), show);
	}

	/// <summary>
	/// Verifies that a pattern the validation would refuse is refused when the set is created as well, with fixed text that never repeats the pattern.
	/// </summary>
	/// <param name="pattern">The pattern, with a canary in it.</param>
	/// <param name="expected">The message.</param>
	[Theory]
	[InlineData("   ", "A policy rule pattern is null, empty or white space.")]
	[InlineData("(canary-4711", "A policy rule pattern is not a valid regular expression.")]
	[InlineData("(?=canary-4711)x", "A policy rule pattern uses a construct that the linear-time regular expression engine cannot run. A lookaround, a back reference, an atomic group or a conditional is not allowed.")]
	public void Create_WithAPatternThatCannotBeCompiled_ThrowsFixedTextWithoutThePattern(string pattern, string expected)
	{
		// Arrange
		PolicyEngineOptions options = Options(Rule(PolicyEffect.Deny, commands: [pattern]));

		// Act
		ArgumentException failure = Assert.Throws<ArgumentException>(() => PolicyRuleSet.Create(options));

		// Assert
		Assert.StartsWith(expected, failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("canary", failure.ToString(), StringComparison.Ordinal);
		Assert.Null(failure.InnerException);
	}

	/// <summary>
	/// Verifies that a pattern longer than the limit of the options is refused when the set is created, with fixed text that names the limit and not the pattern.
	/// </summary>
	[Fact]
	public void Create_WithAPatternLongerThanTheLimit_ThrowsFixedTextWithoutThePattern()
	{
		// Arrange
		PolicyEngineOptions options = Options(Rule(PolicyEffect.Deny, commands: ["canary-4711" + new string('x', 10)]));
		options.MaxPatternLength = 20;

		// Act
		ArgumentException failure = Assert.Throws<ArgumentException>(() => PolicyRuleSet.Create(options));

		// Assert
		Assert.StartsWith("A policy rule pattern has more than 20 characters.", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("canary", failure.ToString(), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a pattern of exactly the limit is accepted.
	/// </summary>
	[Fact]
	public void Create_WithAPatternOfExactlyTheLimit_Accepts()
	{
		// Arrange
		PolicyEngineOptions options = Options(Rule(PolicyEffect.Deny, commands: [new string('x', 20)]));
		options.MaxPatternLength = 20;

		// Act
		Exception? failure = Record.Exception(() => PolicyRuleSet.Create(options));

		// Assert
		Assert.Null(failure);
	}

	/// <summary>
	/// Verifies that a rule without an effect is refused when the set is created, so that a set is never made from options that were not validated.
	/// </summary>
	[Fact]
	public void Create_WithARuleWithoutAnEffect_Throws()
	{
		// Arrange
		PolicyEngineOptions options = Options(new PolicyRule());

		// Act
		ArgumentException failure = Assert.Throws<ArgumentException>(() => PolicyRuleSet.Create(options));

		// Assert
		Assert.StartsWith("A policy rule has no effect.", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a rule that is null is refused when the set is created, as a rule without an effect is.
	/// </summary>
	[Fact]
	public void Create_WithANullRule_Throws()
	{
		// Arrange
		PolicyEngineOptions options = new();
		options.Rules.Add(null!);

		// Act
		ArgumentException failure = Assert.Throws<ArgumentException>(() => PolicyRuleSet.Create(options));

		// Assert
		Assert.StartsWith("A policy rule has no effect.", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that an effect that is not one of the effects is refused when the set is created, so that it is never taken for an allowance.
	/// </summary>
	[Fact]
	public void Create_WithAnEffectThatIsNotDefined_Throws()
	{
		// Arrange
		PolicyEngineOptions options = Options(new PolicyRule { Effect = (PolicyEffect)99 });

		// Act
		ArgumentException failure = Assert.Throws<ArgumentException>(() => PolicyRuleSet.Create(options));

		// Assert
		Assert.StartsWith("A policy rule has an effect that is not defined.", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a default effect that is neither an allowance nor a denial is refused when the set is created, so that it is never taken for an allowance.
	/// </summary>
	/// <param name="effect">The default effect.</param>
	[Theory]
	[InlineData(PolicyEffect.RequireApproval)]
	[InlineData((PolicyEffect)99)]
	public void Create_WithADefaultEffectThatIsNotAnAllowanceOrADenial_Throws(PolicyEffect effect)
	{
		// Arrange
		PolicyEngineOptions options = new() { DefaultEffect = effect };

		// Act
		ArgumentException failure = Assert.Throws<ArgumentException>(() => PolicyRuleSet.Create(options));

		// Assert
		Assert.StartsWith("The default effect of the policy engine is not Allow or Deny.", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a reason code outside the grammar is refused when the set is created, with fixed text that does not repeat the code.
	/// </summary>
	[Fact]
	public void Create_WithAReasonCodeOutsideTheGrammar_ThrowsWithoutTheCode()
	{
		// Arrange
		PolicyEngineOptions options = Options(Rule(PolicyEffect.Deny, "Bad Code canary-4711"));

		// Act
		ArgumentException failure = Assert.Throws<ArgumentException>(() => PolicyRuleSet.Create(options));

		// Assert
		Assert.StartsWith("A reason code must have 1 to 64 characters", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("canary", failure.ToString(), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies the arguments of the set.
	/// </summary>
	[Fact]
	public void CreateAndDecide_WithoutTheirArguments_Throw()
	{
		// Arrange
		PolicyRuleSet rules = SetOf();

		// Act and Assert
		Assert.Equal("options", Assert.Throws<ArgumentNullException>(static () => PolicyRuleSet.Create(null!)).ParamName);
		Assert.Equal("deviceType", Assert.Throws<ArgumentNullException>(() => rules.Decide(null!, Context(), [])).ParamName);
		Assert.Equal("texts", Assert.Throws<ArgumentNullException>(() => rules.Decide("linux", Context(), null!)).ParamName);
		Assert.Equal("texts", Assert.Throws<ArgumentNullException>(() => rules.Decide("linux", Context(), [null!])).ParamName);
	}
}
