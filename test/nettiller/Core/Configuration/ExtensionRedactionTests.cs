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
