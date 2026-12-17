// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Configuration;

public sealed partial class ExtensionRedactionTests
{
	#region A rule made with a compiled expression

	/// <summary>
	/// Verifies that a rule made with a source-generated expression is applied with the options of that expression, which a rule made with its pattern would not have: only the group called secret is masked.
	/// </summary>
	[Fact]
	public async Task GetConfig_WithAGeneratedExpression_UsesItsOptions()
	{
		// Act
		string text = await SnapshotTextAsync(Container(["ACME TOKEN TOKENVALUE1", "hostname r1"], static rules => rules.AddSecretLineRule(new SecretLineRule(IgnoreCaseToken()))));

		// Assert
		Assert.Equal("ACME TOKEN <redacted>\nhostname r1", text);
	}

	/// <summary>
	/// Verifies that an expression without a group called secret masks the whole line, with its indentation.
	/// </summary>
	[Fact]
	public async Task GetConfig_WithAGeneratedExpressionWithoutTheGroup_MasksTheWholeLine()
	{
		// Act
		string text = await SnapshotTextAsync(Container(["  Acme Token TOKENVALUE1"], static rules => rules.AddSecretLineRule(new SecretLineRule(WholeLineToken()))));

		// Assert
		Assert.Equal("  <redacted>", text);
	}

	/// <summary>
	/// Verifies that the redaction of the client is made with the very instance of the rule, so nothing is compiled again, and that the rule carries the pattern of the expression.
	/// </summary>
	[Fact]
	public void CreateRedaction_WithAnExpression_UsesThatInstance()
	{
		// Arrange
		Regex expression = IgnoreCaseToken();
		SecretLineRule rule = new(expression, "The Acme device prints its token.");
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureConfigRules(rules => rules.AddSecretLineRule(rule));

		// Act
		ConfigRedaction redaction = ConfigRuleRegistry.For(services).CreateRedaction();

		// Assert
		Assert.Same(expression, Assert.Single(redaction.Expressions));
		Assert.Same(expression, rule.Expression);
		Assert.Equal(@"^acme token (?<secret>\S+)$", rule.Pattern);
		Assert.Equal("The Acme device prints its token.", rule.Evidence);
		Assert.Null(new SecretLineRule("^a$").Expression);
	}

	/// <summary>
	/// Verifies that a rule without an expression is refused by the name of its parameter.
	/// </summary>
	[Fact]
	public void SecretLineRule_WithoutAnExpression_Throws()
	{
		// Act
		ArgumentNullException failure = Assert.Throws<ArgumentNullException>(() => new SecretLineRule((Regex)null!));

		// Assert
		Assert.Equal("expression", failure.ParamName);
	}

	/// <summary>
	/// Verifies that an expression is held to the length limit of a pattern and to having one at all.
	/// </summary>
	[Fact]
	public void AddSecretLineRule_WithAnExpressionOfABadPattern_Throws()
	{
		// Arrange
		INetTillerBuilder builder = new ServiceCollection().AddNetTillerWithDefaultDrivers();
		Regex longest = new(new string('a', 1024), RegexOptions.None, TimeSpan.FromSeconds(1));
		Regex tooLong = new(new string('a', 1025), RegexOptions.None, TimeSpan.FromSeconds(1));
		Regex blank = new(" ", RegexOptions.None, TimeSpan.FromSeconds(1));

		// Act
		_ = builder.ConfigureConfigRules(rules => rules.AddSecretLineRule(new SecretLineRule(longest)));
		ArgumentException overlong = Assert.Throws<ArgumentException>(() => builder.ConfigureConfigRules(rules => rules.AddSecretLineRule(new SecretLineRule(tooLong))));
		ArgumentException empty = Assert.Throws<ArgumentException>(() => builder.ConfigureConfigRules(rules => rules.AddSecretLineRule(new SecretLineRule(blank))));

		// Assert
		Assert.StartsWith("A configuration rule has a pattern of more than 1024 characters.", overlong.Message, StringComparison.Ordinal);
		Assert.StartsWith("A configuration rule needs a pattern, and the pattern is null, empty or white space.", empty.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that an expression without a match timeout, one that matches from the right and one that runs on the linear-time engine, which would keep only the last capture of a group that repeats, are refused with fixed text and add nothing.
	/// </summary>
	[Fact]
	public void AddSecretLineRule_WithAnExpressionThatTheRedactionCannotUse_Throws()
	{
		// Arrange
		INetTillerBuilder builder = new ServiceCollection().AddNetTillerWithDefaultDrivers();
		Regex noTimeout = new("^MARKERZ (?<secret>.+)$", RegexOptions.None, Regex.InfiniteMatchTimeout);
		Regex rightToLeft = new("^MARKERZ (?<secret>.+)$", RegexOptions.RightToLeft, TimeSpan.FromSeconds(1));
		Regex linear = new("^MARKERZ (?<secret>.+)$", RegexOptions.NonBacktracking, TimeSpan.FromSeconds(1));

		// Act
		ArgumentException forever = Assert.Throws<ArgumentException>(() => builder.ConfigureConfigRules(rules => rules.AddSecretLineRule(new SecretLineRule(noTimeout))));
		ArgumentException backwards = Assert.Throws<ArgumentException>(() => builder.ConfigureConfigRules(rules => rules.AddSecretLineRule(new SecretLineRule(rightToLeft))));
		ArgumentException lastCaptureOnly = Assert.Throws<ArgumentException>(() => builder.ConfigureConfigRules(rules => rules.AddSecretLineRule(new SecretLineRule(linear))));

		// Assert
		Assert.Equal("rule", forever.ParamName);
		Assert.StartsWith("A secret-line rule with a compiled expression needs a match timeout.", forever.Message, StringComparison.Ordinal);
		Assert.Equal("rule", lastCaptureOnly.ParamName);
		Assert.StartsWith("A secret-line rule cannot use an expression of the linear-time engine (RegexOptions.NonBacktracking), which reports only the last capture of a group that repeats.", lastCaptureOnly.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("MARKERZ", lastCaptureOnly.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("MARKERZ", forever.Message, StringComparison.Ordinal);
		Assert.Equal("rule", backwards.ParamName);
		Assert.StartsWith("A secret-line rule cannot use an expression that matches from the right (RegexOptions.RightToLeft).", backwards.Message, StringComparison.Ordinal);
		Assert.Empty(ConfigRuleRegistry.For(builder.Services).SecretRules);
	}

	/// <summary>
	/// Verifies that an expression that exceeds its match timeout while a snapshot is redacted masks the line.
	/// </summary>
	[Fact]
	public async Task GetConfig_WithAnExpressionThatTimesOut_MasksTheLine()
	{
		// Arrange
		Regex catastrophic = new("^(?:y|y?y)+$", RegexOptions.None, TimeSpan.FromMilliseconds(50));

		// Act
		string text = await SnapshotTextAsync(Container([new string('y', 40) + "!", "hostname r1"], rules => rules.AddSecretLineRule(new SecretLineRule(catastrophic))));

		// Assert
		Assert.Equal("<redacted>\nhostname r1", text);
	}

	/// <summary>
	/// Verifies that the rules made with a pattern and with an expression, and with expressions of different options, are different rules: each is kept and each is removed on its own, by an expression of the same pattern and options.
	/// </summary>
	[Fact]
	public void SecretLineRules_AreTheSameOnlyWithTheSamePatternAndOptions()
	{
		// Arrange
		const string PATTERN = "^acme token (?<secret>\\S+)$";
		SecretLineRule text = new(PATTERN);
		SecretLineRule ignoreCase = new(IgnoreCaseToken());
		SecretLineRule caseSensitive = new(new Regex(PATTERN, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1)));
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();
		ConfigRuleRegistry registry = ConfigRuleRegistry.For(services);

		// Act
		_ = builder.ConfigureConfigRules(rules => rules.AddSecretLineRule(text).AddSecretLineRule(ignoreCase).AddSecretLineRule(caseSensitive)
			.AddSecretLineRule(new SecretLineRule(new Regex(PATTERN, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(9)))));
		SecretLineRule[] added = [.. registry.SecretRules];
		_ = builder.ConfigureConfigRules(rules => rules.RemoveSecretLineRule(new SecretLineRule(new Regex(PATTERN, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(9)))));
		SecretLineRule[] afterTheExpression = [.. registry.SecretRules];
		_ = builder.ConfigureConfigRules(rules => rules.RemoveSecretLineRule(new SecretLineRule(PATTERN)));
		SecretLineRule[] afterTheText = [.. registry.SecretRules];
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal([text, ignoreCase, caseSensitive], added);
		Assert.Equal([text, caseSensitive], afterTheExpression);
		Assert.Equal([caseSensitive], afterTheText);
		Assert.Equal(
			[ConfigBuilderExtensions.SecretRuleKey(caseSensitive)],
			provider.GetRequiredService<FeatureCatalog>().Effective.Where(static record => record.Key.StartsWith("secret-line.", StringComparison.Ordinal)).Select(static record => record.Key));
	}

	/// <summary>
	/// Verifies the keys of the feature log: that of a rule made with a pattern is what it always was, and that of a rule made with an expression holds its options and is never the key of a pattern.
	/// </summary>
	[Fact]
	public void SecretRuleKey_OfAnExpression_HoldsItsOptions()
	{
		// Act
		string text = ConfigBuilderExtensions.SecretRuleKey(new SecretLineRule("^a$"));
		string expression = ConfigBuilderExtensions.SecretRuleKey(new SecretLineRule(new Regex("^a$", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1))));
		string ignoreCase = ConfigBuilderExtensions.SecretRuleKey(new SecretLineRule(new Regex("^a$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1))));

		// Assert
		Assert.Equal("secret-line.237ff43571734f33", text);
		Assert.StartsWith("secret-line.regex-", expression, StringComparison.Ordinal);
		Assert.NotEqual(expression, ignoreCase);
		Assert.True(FeatureNames.IsValidName(expression));
		Assert.DoesNotContain("^a$", expression, StringComparison.Ordinal);
	}

	#endregion
}
