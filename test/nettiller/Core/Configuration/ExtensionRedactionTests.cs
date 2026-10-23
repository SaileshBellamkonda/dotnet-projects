// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Configuration;

/// <summary>
/// Tests of what a rule that a package or the host adds can do to the redaction of a snapshot: a stateful rule can only mask more, the rules reach a line that is too long to be scanned, the client takes the rules from the rules that were
/// registered and not from the normalizer, and the rules are fixed when the client is made.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class ExtensionRedactionTests : IDisposable
{
	private const string COMMAND = "cat /etc/app.conf";

	private const string HOST = "device.example.com";

	// A line that no built-in rule changes.
	private const string PLAIN_LINE = "alpha beta gamma delta";

	// A line whose hash the built-in rules mask, with text after the hash that they leave alone.
	private const string HASH_LINE = "enable secret 5 $1$abcd$hashedvalue trailing words";

	private const string HASH_LINE_MASKED = "enable secret 5 <redacted> trailing words";

	// A secret that only an added rule knows, on a line of more than 4096 characters that mentions no secret-like word.
	private const string TOKEN_PATTERN = @"^\s*acme-badge (?<secret>\S+)";

	private readonly List<ServiceProvider> _providers = [];

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static string LongBadgeLine => "acme-badge BADGEVALUE1 " + new string('x', 4100);

	/// <inheritdoc/>
	public void Dispose()
	{
		foreach (ServiceProvider provider in _providers)
		{
			provider.Dispose();
		}
	}

	private ServiceProvider Container(string[] deviceLines, Action<IConfigRulesBuilder>? rules = null, Action<NetTillerOptions>? configure = null, Action<IServiceCollection>? before = null)
	{
		ManualTimeProvider time = new();
		ScriptedDeviceFarm farm = new(time) { ConfigureLinux = shell => shell.Outputs[COMMAND] = deviceLines };
		ServiceCollection services = new();
		services.AddSingleton<TimeProvider>(time);
		services.AddSingleton<IDeviceSessionFactory>(farm.Factory);
		before?.Invoke(services);
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers(
			options =>
			{
				options.DeviceType = "linux";
				options.Username = "netops";
				options.Password = "pw";
				options.Port = 22;
				configure?.Invoke(options);
			}).UseSshLikeProtocol();
		if (rules is not null)
		{
			_ = builder.ConfigureConfigRules(rules);
		}

		ServiceProvider provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
		_providers.Add(provider);
		return provider;
	}

	private static async Task<string> SnapshotTextAsync(INetTillerClient client)
	{
		ConfigSnapshot snapshot = await client.GetConfigAsync(new DeviceTarget(HOST), ConfigSource.Running, new ConfigRetrievalOptions { Command = COMMAND }, Ct);
		return snapshot.Text.Replace("\r\n", "\n", StringComparison.Ordinal).TrimEnd('\n');
	}

	private static Task<string> SnapshotTextAsync(ServiceProvider provider) => SnapshotTextAsync(provider.GetRequiredService<INetTillerClient>());

	// A scan that answers a line that is exactly the one it is told about with a fixed text, and leaves every other line alone.
	private static Action<IConfigRulesBuilder> Answers(string line, string? answer) =>
		rules => rules.AddStatefulSecretLineRule(new StatefulSecretLineRule("probe-answer", () => new FixedAnswerScan(line, answer)));

	#region A stateful rule can only mask

	/// <summary>
	/// Verifies that a result that is not the line with spans replaced by the mask masks the whole line: reordered, inserted, deleted or replaced text, an empty text, a mask that was inserted without replacing anything, and no text at all.
	/// </summary>
	/// <param name="answer">What the scan returns for the line.</param>
	[Theory]
	[InlineData("gamma beta alpha delta")]
	[InlineData("alpha beta gamma delta epsilon")]
	[InlineData("alpha gamma delta")]
	[InlineData("")]
	[InlineData("alpha beta <redacted>gamma delta")]
	[InlineData("alpha <redacted> epsilon delta")]
	[InlineData("alpha <redacted> zeta <redacted> delta")]
	[InlineData("intro <redacted> gamma delta")]
	[InlineData("alpha <redacted> gamma")]
	[InlineData("alpha beta gamma delta<redacted>")]
	[InlineData("<redacted>alpha beta gamma delta")]
	[InlineData(null)]
	public async Task GetConfig_WithAScanThatDoesMoreThanMask_MasksTheWholeLine(string? answer)
	{
		// Act
		string text = await SnapshotTextAsync(Container([PLAIN_LINE, "hostname r1"], Answers(PLAIN_LINE, answer)));

		// Assert
		Assert.Equal("<redacted>\nhostname r1", text);
	}

	/// <summary>
	/// Verifies that the whole line that is masked keeps its indentation.
	/// </summary>
	[Fact]
	public async Task GetConfig_WithAScanThatDoesMoreThanMaskOnAnIndentedLine_KeepsTheIndentation()
	{
		// Act
		string text = await SnapshotTextAsync(Container(["    " + PLAIN_LINE], Answers("    " + PLAIN_LINE, "    alpha")));

		// Assert
		Assert.Equal("    <redacted>", text);
	}

	/// <summary>
	/// Verifies that a scan that returns the line it observed, which is the line as the device printed it, does not bring back the secrets that the built-in rules masked.
	/// </summary>
	[Fact]
	public async Task GetConfig_WithAScanThatReturnsTheObservedLine_DoesNotUndoTheBuiltInMasks()
	{
		// Arrange
		Action<IConfigRulesBuilder> rules = static rules => rules.AddStatefulSecretLineRule(new StatefulSecretLineRule("probe-remembers", static () => new RemembersOriginalScan()));

		// Act
		string text = await SnapshotTextAsync(Container([HASH_LINE, "snmp-server community public RO", "hostname r1"], rules));

		// Assert
		Assert.Equal("<redacted>\n<redacted>\nhostname r1", text);
	}

	/// <summary>
	/// Verifies that a span that holds a mask and something else is not accepted: the whole line is masked.
	/// </summary>
	/// <param name="answer">What the scan returns for the line that the built-in rules masked.</param>
	[Theory]
	[InlineData("enable secret 5 <redacted>")]
	[InlineData("enable secret 5 <redacted> words")]
	[InlineData("enable <redacted> trailing words")]
	public async Task GetConfig_WithAScanThatMasksASpanAroundAMask_MasksTheWholeLine(string answer)
	{
		// Act
		string text = await SnapshotTextAsync(Container([HASH_LINE], Answers(HASH_LINE_MASKED, answer)));

		// Assert
		Assert.Equal("<redacted>", text);
	}

	/// <summary>
	/// Verifies that results that replace spans by the mask, one or several, and a result that is the line itself, are accepted as they are.
	/// </summary>
	/// <param name="answer">What the scan returns for the line, and what the snapshot holds.</param>
	[Theory]
	[InlineData("alpha <redacted> gamma delta")]
	[InlineData("<redacted> beta <redacted> delta")]
	[InlineData("alpha beta gamma <redacted>")]
	[InlineData("al<redacted> beta gamma delta")]
	[InlineData("<redacted>")]
	[InlineData("alpha beta gamma delta")]
	public async Task GetConfig_WithAScanThatOnlyMasks_KeepsItsResult(string answer)
	{
		// Act
		string text = await SnapshotTextAsync(Container([PLAIN_LINE], Answers(PLAIN_LINE, answer)));

		// Assert
		Assert.Equal(answer, text);
	}

	/// <summary>
	/// Verifies that a result that keeps the masks of the built-in rules and masks something else, before or after them, is accepted.
	/// </summary>
	/// <param name="answer">What the scan returns for the line that the built-in rules masked, and what the snapshot holds.</param>
	[Theory]
	[InlineData("enable secret 5 <redacted> <redacted> words")]
	[InlineData("<redacted> secret 5 <redacted> trailing words")]
	[InlineData("enable secret 5 <redacted> trailing <redacted>")]
	public async Task GetConfig_WithAScanThatMasksNextToAMask_KeepsItsResult(string answer)
	{
		// Act
		string text = await SnapshotTextAsync(Container([HASH_LINE], Answers(HASH_LINE_MASKED, answer)));

		// Assert
		Assert.Equal(answer, text);
	}

	#endregion

	#region Lines that are too long to be scanned

	/// <summary>
	/// Verifies that a secret-line rule that a package added reaches a line of more than 4096 characters that mentions no secret-like word, and that a hit masks the whole line with its indentation.
	/// </summary>
	[Fact]
	public async Task GetConfig_WithAnOverLongLineThatAnAddedRuleHits_MasksTheWholeLine()
	{
		// Act
		string text = await SnapshotTextAsync(Container(["  " + LongBadgeLine, "hostname r1"], static rules => rules.AddSecretLineRule(new SecretLineRule(TOKEN_PATTERN))));

		// Assert
		Assert.Equal("  <redacted>\nhostname r1", text);
	}

	/// <summary>
	/// Verifies that a pattern of the host reaches such a line as well.
	/// </summary>
	[Fact]
	public async Task GetConfig_WithAnOverLongLineThatAHostPatternHits_MasksTheWholeLine()
	{
		// Act
		string text = await SnapshotTextAsync(Container([LongBadgeLine, "hostname r1"], configure: static options => options.SecretLinePatterns.Add(TOKEN_PATTERN)));

		// Assert
		Assert.Equal("<redacted>\nhostname r1", text);
	}

	/// <summary>
	/// Verifies that a stateful rule reaches such a line, and that any change it would make masks the whole line.
	/// </summary>
	/// <param name="answer">What the scan returns for the long line.</param>
	[Theory]
	[InlineData("acme-badge <redacted> xxx")]
	[InlineData("something else")]
	public async Task GetConfig_WithAnOverLongLineThatAStatefulRuleChanges_MasksTheWholeLine(string answer)
	{
		// Act
		string text = await SnapshotTextAsync(Container([LongBadgeLine, "hostname r1"], Answers(LongBadgeLine, answer)));

		// Assert
		Assert.Equal("<redacted>\nhostname r1", text);
	}

	/// <summary>
	/// Verifies that an over-long line that no added rule hits, and that mentions no secret-like word, is left as the device printed it.
	/// </summary>
	[Fact]
	public async Task GetConfig_WithAnOverLongLineThatNothingHits_LeavesIt()
	{
		// Arrange
		string line = "description " + new string('x', 4100);

		// Act
		string text = await SnapshotTextAsync(Container(
			[line],
			static rules => rules.AddSecretLineRule(new SecretLineRule(TOKEN_PATTERN)).AddStatefulSecretLineRule(new StatefulSecretLineRule("probe-idle", static () => new FixedAnswerScan("nothing", "nothing"))),
			static options => options.SecretLinePatterns.Add("^not-there")));

		// Assert
		Assert.Equal(line, text);
	}

	/// <summary>
	/// Verifies that an added pattern that exceeds its match timeout on an over-long line masks the line.
	/// </summary>
	[Fact]
	public async Task GetConfig_WithAPatternThatTimesOutOnAnOverLongLine_MasksTheWholeLine()
	{
		// Arrange
		string line = new string('x', 4100) + "!";

		// Act
		string text = await SnapshotTextAsync(Container([line, "hostname r1"], static rules => rules.AddSecretLineRule(new SecretLineRule(@"^(?:x|x?x)+$"))));

		// Assert
		Assert.Equal("<redacted>\nhostname r1", text);
	}

	/// <summary>
	/// Verifies that an over-long line that opens a private key block, and that an added rule hits, is masked whole and not only after the marker, and that the lines of the block that follows are still masked.
	/// </summary>
	[Fact]
	public async Task GetConfig_WithAnOverLongLineThatOpensAKeyBlockAndThatAnAddedRuleHits_MasksTheWholeLine()
	{
		// Arrange
		string line = "acme-badge BADGEVALUE1 -----BEGIN RSA PRIVATE KEY----- " + new string('x', 4100);

		// Act
		string text = await SnapshotTextAsync(Container(
			[line, "MIIEowIBAAKCAQEA", "-----END RSA PRIVATE KEY-----"],
			static rules => rules.AddSecretLineRule(new SecretLineRule(TOKEN_PATTERN))));

		// Assert
		Assert.Equal("<redacted>\n<redacted>\n-----END RSA PRIVATE KEY-----", text);
	}

	/// <summary>
	/// Verifies that redacting redacted text changes nothing when the mask makes a line longer than 4096 characters: the rule that masked it does not count as a hit on its own mask.
	/// </summary>
	[Fact]
	public void Redact_OfALineThatTheMaskMakesTooLong_IsStable()
	{
		// Arrange
		string line = "acme x " + new string('y', 4085);
		string[] patterns = [@"^acme (?<secret>\S+) "];

		// Act
		string once = ConfigRedactor.Redact(line, patterns);
		string twice = ConfigRedactor.Redact(once, patterns);

		// Assert
		Assert.Equal("acme <redacted> " + new string('y', 4085), once);
		Assert.Equal(once, twice);
	}

	#endregion

	#region The rules come from the registry

	/// <summary>
	/// Verifies that a host that registers its own normalizer keeps the stateful rules and the secret-line rules that were added: the client does not take the redaction from the normalizer.
	/// </summary>
	[Fact]
	public async Task GetConfig_WithANormalizerThatTheHostRegistered_StillAppliesTheAddedRules()
	{
		// Arrange
		ServiceProvider provider = Container(
			[PLAIN_LINE, "acme-badge BADGEVALUE1", "hostname r1"],
			static rules => rules
				.AddSecretLineRule(new SecretLineRule(TOKEN_PATTERN))
				.AddStatefulSecretLineRule(new StatefulSecretLineRule("probe-answer", static () => new FixedAnswerScan(PLAIN_LINE, "alpha <redacted> gamma delta"))),
			before: static services => services.AddSingleton(new ConfigNormalizer()));

		// Act
		string text = await SnapshotTextAsync(provider);

		// Assert
		Assert.Equal("alpha <redacted> gamma delta\nacme-badge <redacted>\nhostname r1", text);
	}

	#endregion

	#region The rules are fixed when the client is made

	/// <summary>
	/// Verifies that a pattern that the host adds to the options after the client was made masks nothing.
	/// </summary>
	/// <param name="withAnAddedRule">Whether the container also has a rule that a package added.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task GetConfig_AfterAPatternWasAddedToTheOptions_DoesNotApplyIt(bool withAnAddedRule)
	{
		// Arrange
		ServiceProvider provider = Container(["acme-badge BADGEVALUE1"], withAnAddedRule ? static rules => rules.AddSecretLineRule(new SecretLineRule("^never")) : null);
		INetTillerClient client = provider.GetRequiredService<INetTillerClient>();

		// Act
		provider.GetRequiredService<IOptions<NetTillerOptions>>().Value.SecretLinePatterns.Add(TOKEN_PATTERN);

		// Assert
		Assert.Equal("acme-badge BADGEVALUE1", await SnapshotTextAsync(client));
	}

	/// <summary>
	/// Verifies that a pattern that the host takes out of the options after the client was made still masks.
	/// </summary>
	/// <param name="withAnAddedRule">Whether the container also has a rule that a package added.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task GetConfig_AfterThePatternsOfTheOptionsWereCleared_StillAppliesThem(bool withAnAddedRule)
	{
		// Arrange
		ServiceProvider provider = Container(
			["acme-badge BADGEVALUE1"],
			withAnAddedRule ? static rules => rules.AddSecretLineRule(new SecretLineRule("^never")) : null,
			static options => options.SecretLinePatterns.Add(TOKEN_PATTERN));
		INetTillerClient client = provider.GetRequiredService<INetTillerClient>();

		// Act
		provider.GetRequiredService<IOptions<NetTillerOptions>>().Value.SecretLinePatterns.Clear();

		// Assert
		Assert.Equal("acme-badge <redacted>", await SnapshotTextAsync(client));
	}

	#endregion

	#region Removing a stateful rule

	/// <summary>
	/// Verifies that a stateful rule that was added and removed is applied no longer: it is found by its name, ignoring case, whatever its delegate, and the catalog lists it no longer.
	/// </summary>
	[Fact]
	public async Task RemoveStatefulSecretLineRule_OfARuleThatWasAdded_NoLongerAppliesIt()
	{
		// Act
		ServiceProvider provider = Container([PLAIN_LINE], static rules => rules
			.AddStatefulSecretLineRule(new StatefulSecretLineRule("probe-answer", static () => new FixedAnswerScan(PLAIN_LINE, "<redacted>")))
			.RemoveStatefulSecretLineRule(new StatefulSecretLineRule("PROBE-ANSWER", static () => new RemembersOriginalScan())));

		// Assert
		Assert.Equal(PLAIN_LINE, await SnapshotTextAsync(provider));
		Assert.Empty(provider.GetRequiredService<ConfigRuleRegistry>().StatefulRules);
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();
		Assert.DoesNotContain(catalog.Effective, static record => record.Key.StartsWith("stateful-secret-line.", StringComparison.Ordinal));
		Assert.DoesNotContain(catalog.Findings, static finding => finding.Key.StartsWith("stateful-secret-line.", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that removing a stateful rule once more than it was added is information and not a problem, and takes nothing out.
	/// </summary>
	[Fact]
	public void RemoveStatefulSecretLineRule_OfARuleThatWasAlreadyRemoved_IsInformation()
	{
		// Arrange
		StatefulSecretLineRule kept = new("probe-kept", static () => new RemembersOriginalScan());
		StatefulSecretLineRule removed = new("probe-removed", static () => new RemembersOriginalScan());
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureConfigRules(rules => rules
			.AddStatefulSecretLineRule(kept)
			.AddStatefulSecretLineRule(removed)
			.RemoveStatefulSecretLineRule(removed)
			.RemoveStatefulSecretLineRule(removed));
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		FeatureFinding finding = Assert.Single(provider.GetRequiredService<FeatureCatalog>().Findings);

		Assert.Equal(FeatureSeverity.Information, finding.Severity);
		Assert.StartsWith("stateful-secret-line.", finding.Key, StringComparison.Ordinal);
		Assert.Equal(["probe-kept"], provider.GetRequiredService<ConfigRuleRegistry>().StatefulRules.Select(static rule => rule.Name));
		Assert.Empty(provider.GetRequiredService<FeatureLog>().OpenProblems);
	}

	/// <summary>
	/// Verifies that the remove verb refuses a missing builder or rule, and a name that is not a name, as the add verb does.
	/// </summary>
	[Fact]
	public void RemoveStatefulSecretLineRule_WithBadArguments_Throws()
	{
		// Arrange
		INetTillerBuilder builder = new ServiceCollection().AddNetTillerWithDefaultDrivers();
		StatefulSecretLineRule rule = new("probe-rule", static () => new RemembersOriginalScan());

		// Act
		ArgumentNullException noBuilder = Assert.Throws<ArgumentNullException>(() => ConfigBuilderExtensions.RemoveStatefulSecretLineRule(null!, rule));
		ArgumentNullException noRule = Assert.Throws<ArgumentNullException>(() => builder.ConfigureConfigRules(static rules => rules.RemoveStatefulSecretLineRule(null!)));
		ArgumentException badName = Assert.Throws<ArgumentException>(() => builder.ConfigureConfigRules(static rules => rules.RemoveStatefulSecretLineRule(new StatefulSecretLineRule("has space", static () => new RemembersOriginalScan()))));

		// Assert
		Assert.Equal("builder", noBuilder.ParamName);
		Assert.Equal("rule", noRule.ParamName);
		Assert.Equal("rule", badName.ParamName);
		Assert.StartsWith("A stateful secret-line rule needs a name of 1 to 64 letters, digits, dots, hyphens or underscores.", badName.Message, StringComparison.Ordinal);
	}

	#endregion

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

	#region Rules of one container, over-long lines and control characters

	/// <summary>
	/// Verifies that a rule that was added to one container reaches the clients of that container only.
	/// </summary>
	[Fact]
	public async Task GetConfig_WithARuleOfAnotherContainer_DoesNotApplyIt()
	{
		// Arrange
		ServiceProvider with = Container([PLAIN_LINE], static rules => rules.AddSecretLineRule(new SecretLineRule(@"^alpha (?<secret>\S+)")));
		ServiceProvider without = Container([PLAIN_LINE]);

		// Act
		string masked = await SnapshotTextAsync(with);
		string untouched = await SnapshotTextAsync(without);

		// Assert
		Assert.Equal("alpha <redacted> gamma delta", masked);
		Assert.Equal(PLAIN_LINE, untouched);
	}

	/// <summary>
	/// Verifies that an over-long line that a rule without a group called secret matches is masked whole.
	/// </summary>
	[Fact]
	public async Task GetConfig_WithAnOverLongLineThatARuleWithoutAGroupHits_MasksTheWholeLine()
	{
		// Arrange
		ServiceProvider provider = Container(["  acme-badge " + new string('x', 4100), "hostname r1"], static rules => rules.AddSecretLineRule(new SecretLineRule(@"^\s*acme-badge ")));

		// Act
		string text = await SnapshotTextAsync(provider);

		// Assert
		Assert.Equal("  <redacted>\nhostname r1", text);
	}

	/// <summary>
	/// Verifies that a line in which an escape sequence, a backspace or a carriage return splits what a rule looks for is masked whole.
	/// </summary>
	/// <param name="line">The line: what a rule looks for shows in one form of it only, or the line moves the cursor.</param>
	[Theory]
	[InlineData("ac\u001b[0mme VALUEA")]
	[InlineData("acme\b VALUEB")]
	[InlineData("acme VALUEC  QQQQ\b\b\b\b")]
	[InlineData("acmx VALUED\b\b\b\b\b\b\b\be")]
	[InlineData("zzzz VALUEF\racme")]
	public void Redact_OfALineThatControlCharactersSplit_MasksTheWholeLine(string line)
	{
		// Arrange
		ConfigRedaction redaction = new(expressions: [new Regex(@"^acme (?<secret>\S+)\s*$", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1))]);

		// Act
		string redacted = redaction.Redact("hostname r1\n" + line + "\nend", null);

		// Assert
		Assert.Equal("hostname r1\n<redacted>\nend", redacted);
	}

	/// <summary>
	/// Verifies that a line that holds control characters and a secret is masked whole, because what a reader sees is judged from the line as it was given.
	/// </summary>
	[Fact]
	public void Redact_OfALineWithASecretAndControlCharacters_MasksTheWholeLine()
	{
		// Arrange
		ConfigRedaction redaction = new(expressions: [new Regex(@"^beta (?<secret>\S+)", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1))]);

		// Act
		string redacted = redaction.Redact("beta VALUEK \u001b[0m\r\nend", null);

		// Assert
		Assert.Equal("<redacted>\r\nend", redacted);
	}

	/// <summary>
	/// Verifies that a line in which masking takes a control sequence away is masked whole, with the output switch off and on, so that a mask that swallowed the sequence cannot leave the value beside it.
	/// </summary>
	/// <param name="line">The line: a rule takes the sequence, or part of it, for the value.</param>
	[Theory]
	[InlineData("password \u001b[5G S3cretQ")]
	[InlineData("password \u001b[5G")]
	public void Redact_OfALineWhoseMaskTakesASequenceAway_MasksTheWholeLine(string line)
	{
		// Arrange
		string text = "hostname r1\n" + line + "\nend";

		// Act
		string redacted = ConfigRedactor.Redact(text);
		string masked = SecretMasker.Empty.MaskConfig(text);
		string output = ConfigRedaction.Default.RedactOutput(text);

		// Assert
		Assert.Equal("hostname r1\n<redacted>\nend", redacted);
		Assert.Equal("hostname r1\n<redacted>\nend", masked);
		Assert.Equal("hostname r1\n<redacted>\nend", output);
	}

	/// <summary>
	/// Verifies that a line without control characters keeps its mask only, beside a line that holds some.
	/// </summary>
	[Fact]
	public void Redact_OfAPlainSecretLineBesideAControlledOne_KeepsItsMask()
	{
		// Arrange
		const string TEXT = "\u001b[1mhostname r1\u001b[0m\r\nenable secret 5 HIDDENVALUE\r\nend";

		// Act
		string redacted = ConfigRedactor.Redact(TEXT);

		// Assert
		Assert.Equal("\u001b[1mhostname r1\u001b[0m\r\nenable secret 5 <redacted>\r\nend", redacted);
	}

	/// <summary>
	/// Verifies that the lines of a private key whose header a colour sequence splits are masked, although they hold no control character themselves.
	/// </summary>
	[Fact]
	public void Redact_OfAKeyWhoseHeaderASequenceSplits_MasksItsLines()
	{
		// Arrange
		const string TEXT = "-----BEGIN RSA PRIV\u001b[0mATE KEY-----\nHIDDENKEYBODY\n-----END RSA PRIVATE KEY-----\nend";

		// Act
		string redacted = ConfigRedactor.Redact(TEXT);

		// Assert
		Assert.DoesNotContain("HIDDENKEYBODY", redacted, StringComparison.Ordinal);
		Assert.EndsWith("\nend", redacted, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that command output keeps a line with a sequence that can only change how text looks, and masks a line with any other sequence or character that can move, remove or reorder text, while the static redactor keeps both.
	/// </summary>
	/// <param name="line">The line, which holds no secret.</param>
	/// <param name="kept">Whether command output keeps the line.</param>
	[Theory]
	[InlineData("ab\u001b[1;31mcd\u001b[0m", true)]
	[InlineData("ab\u001b[38:5:1mcd\u001b[m", true)]
	[InlineData("ab\u001b[?2004hcd\u001b[?2004l", true)]
	[InlineData("ab\u001b[?25l\u001b[?1;12hcd", true)]
	[InlineData("ab\tcd", true)]
	[InlineData("ab\rcd", true)]
	[InlineData("ab\u001b[?7lcd", false)]
	[InlineData("ab\u001b[?2004;7hcd", false)]
	[InlineData("ab\u001b[?1049hcd", false)]
	[InlineData("ab\u001b[4hcd", false)]
	[InlineData("ab\u001b[Kcd", false)]
	[InlineData("ab\u001b[>4mcd", false)]
	[InlineData("ab\u001b7cd", false)]
	[InlineData("ab\u001bMcd", false)]
	[InlineData("ab\u001b]0;title\u0007cd", false)]
	[InlineData("abcd\u001b", false)]
	[InlineData("abcd\u001b[3", false)]
	[InlineData("ab\bcd", false)]
	[InlineData("ab\u007fcd", false)]
	[InlineData("ab\u009b5Gcd", false)]
	[InlineData("ab\u000fcd", false)]
	public void RedactOutput_KeepsOnlyALineWhoseSequencesCannotRewriteIt(string line, bool kept)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(line);
		string text = "hostname r1\n" + line + "\nend";

		// Act
		string output = ConfigRedaction.Default.RedactOutput(text);
		string untied = ConfigRedactor.Redact(text);

		// Assert
		Assert.Equal(kept ? text : "hostname r1\n<redacted>\nend", output);
		Assert.Equal(text, untied);
	}

	/// <summary>
	/// Verifies that a line that a terminal redraws and that hides no secret is left as it is, cursor movement and all, by the static redactor and by <see cref="SecretMasker"/>.
	/// </summary>
	/// <param name="line">A line as a device wrote it.</param>
	[Theory]
	[InlineData("\u001b[0mA:admin@r1#\u001b[11D\u001b[12C\u001b[?7h\u001b[0m\u001b[?12l\u001b[?25h")]
	[InlineData("\u001b[?25l\u001b[?7l\u001b[3A\u001b[12D\u001b[0m\u001b[J\u001b[0m\r\r")]
	[InlineData("\u001b[0mA:admin@r1# environment complete-on-space false\u001b[47D\u001b[47C\u001b[?7h\u001b[0m\u001b[?12l\u001b[?25h")]
	public void Redact_OfARedrawThatHidesNoSecret_LeavesItAsItIs(string line)
	{
		// Arrange
		string text = "hostname r1\n" + line + "\nend";

		// Act
		string redacted = ConfigRedactor.Redact(text);
		string masked = SecretMasker.Empty.MaskConfig(text);

		// Assert
		Assert.Same(text, redacted);
		Assert.Equal(text, masked);
	}

	/// <summary>
	/// Verifies that a secret whose keyword a colour sequence, a backspace or a carriage return hides from the rules is masked by the static redactor and by <see cref="SecretMasker"/>.
	/// </summary>
	/// <param name="line">The line: only a form of it shows the keyword.</param>
	[Theory]
	[InlineData("ena\u001b[0mble pass\u001b[0mword HIDDENVALUE")]
	[InlineData("snmp-server commux\bnity HIDDENVALUE RO")]
	[InlineData("zzzz-server community HIDDENVALUE RO\rsnmp")]
	public void Redact_OfASecretThatColourOrOverstrikeHides_MasksTheWholeLine(string line)
	{
		// Arrange
		string text = "hostname r1\n" + line + "\nend";

		// Act
		string redacted = ConfigRedactor.Redact(text);
		string masked = SecretMasker.Empty.MaskConfig(text);

		// Assert
		Assert.Equal("hostname r1\n<redacted>\nend", redacted);
		Assert.Equal("hostname r1\n<redacted>\nend", masked);
	}

	/// <summary>
	/// Verifies that a line that moves the cursor and shows no secret in any form is masked in command output only: the redaction of a snapshot and the static redactor keep it.
	/// </summary>
	/// <param name="line">The line.</param>
	[Theory]
	[InlineData("\u001b[0mA:admin@r1#\u001b[11D\u001b[12C")]
	[InlineData("acmx\u001b[1Dxx VALUEE")]
	public void RedactOutput_OfALineThatMovesTheCursor_MasksTheWholeLineThatASnapshotKeeps(string line)
	{
		// Arrange
		ConfigRedaction redaction = new(expressions: [new Regex(@"^acme (?<secret>\S+)\s*$", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1))]);
		string text = "hostname r1\n" + line + "\nend";

		// Act
		string output = redaction.RedactOutput(text);
		string snapshot = redaction.Redact(text, null);
		string untied = ConfigRedactor.Redact(text);

		// Assert
		Assert.Equal("hostname r1\n<redacted>\nend", output);
		Assert.Same(text, snapshot);
		Assert.Same(text, untied);
	}

	#endregion

	[GeneratedRegex(@"^acme token (?<secret>\S+)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 500)]
	private static partial Regex IgnoreCaseToken();

	[GeneratedRegex(@"^\s*acme token \S+$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 500)]
	private static partial Regex WholeLineToken();

	private sealed class FixedAnswerScan(string line, string? answer) : IStatefulSecretLineScan
	{
		public void Observe(string observed, int indent)
		{
		}

		public string Redact(string current, int indent) => string.Equals(current, line, StringComparison.Ordinal) ? answer! : current;
	}

	// A scan that computes its answer from the line that it observed instead of from the line it is asked to redact.
	private sealed class RemembersOriginalScan : IStatefulSecretLineScan
	{
		private string _original = string.Empty;

		public void Observe(string line, int indent) => _original = line;

		public string Redact(string line, int indent) => _original;
	}
}
