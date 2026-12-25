// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Configuration;

/// <summary>
/// Tests of the built-in redaction rules as a default group: <c>AddNetTiller</c> puts the group in force once and the catalog lists it, <c>RemoveDefaults</c> never touches it, no verb takes it out, and the redaction of a snapshot always has every
/// built-in rule.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class BuiltInRedactionRulesGroupTests : IDisposable
{
	private const string GROUP_KEY = "built-in.redaction";

	private const string OTHER_GROUP_KEY = "built-in.volatile-line";

	// A line that only the generic rules know: a hash after the keyword secret. No rule of one platform has a gate that this line contains.
	private const string GENERIC_SECRET_LINE = "enable secret 5 $1$abcd$hashedvalue";

	// A line that only the rule of one platform knows: a value that the device marks with a trailing comment saying the data is secret.
	private const string PLATFORM_SECRET_LINE = "    somename \"platformvalue\"; ## SECRET-DATA";

	// What the redaction of the lines above must give: the value after the keyword, and the quoted value of the platform line, are replaced by the mask and nothing else changes.
	private const string GENERIC_MASKED_LINE = "enable secret 5 <redacted>";

	private const string PLATFORM_MASKED_LINE = "    somename <redacted>; ## SECRET-DATA";

	private const string RETRIEVAL_COMMAND = "cat /etc/app.conf";

	private const string DEVICE_HOST = "device.example.com";

	private readonly List<ServiceProvider> _providers = [];

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <inheritdoc/>
	public void Dispose()
	{
		foreach (ServiceProvider provider in _providers)
		{
			provider.Dispose();
		}
	}

	private static INetTillerBuilder Add(IServiceCollection services, string? serviceKey = null) =>
		services.AddNetTiller(static options => options.Host = "device.example.com", serviceKey);

	private static FeatureRecord GroupRecord(string key) => new(FeatureSeams.CONFIG_RULE, key, FeatureAction.Added, FeatureScope.Container, null, FeatureOwners.CORE);

	private ServiceProvider Build(IServiceCollection services)
	{
		ServiceProvider provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
		_providers.Add(provider);
		return provider;
	}

	// The snapshot as the client makes it from the normalizer of the container and the redaction that the container makes from its rules; the client holds the patterns of its domain in that redaction, here the call passes them.
	private static ConfigSnapshot SnapshotThroughTheContainer(ServiceProvider provider, string text, IEnumerable<string>? secretLinePatterns = null) =>
		ConfigSnapshotBuilder.Create(text, ConfigSource.Running, "cisco_ios", redact: true, secretLinePatterns, retrieval: null, provider.GetRequiredService<ConfigNormalizer>(), (provider.GetService<ConfigRuleRegistry>()?.CreateRedaction() ?? ConfigRedaction.Default).Redact);

	private static string RedactThroughTheContainer(ServiceProvider provider, string text) => SnapshotThroughTheContainer(provider, text).Text;

	// A container whose device connections go to one scripted Linux device that prints the given lines for the retrieval command, so a snapshot is made by the client that the container resolves.
	private ServiceProvider BuildContainerWithADevice(ManualTimeProvider time, string[] deviceLines)
	{
		ScriptedDeviceFarm farm = new(time) { ConfigureLinux = shell => shell.Outputs[RETRIEVAL_COMMAND] = deviceLines };
		ServiceCollection services = new();
		services.AddSingleton<TimeProvider>(time);
		services.AddSingleton<IDeviceSessionFactory>(farm.Factory);
		_ = services.AddNetTillerWithDefaultDrivers(
			static options =>
			{
				options.DeviceType = "linux";
				options.Username = "netops";
				options.Password = "pw";
				options.Port = 22;
			}).UseSshLikeProtocol();

		return Build(services);
	}

	private static Task<ConfigSnapshot> ReadConfigAsync(INetTillerClient client) =>
		client.GetConfigAsync(new DeviceTarget(DEVICE_HOST), ConfigSource.Running, new ConfigRetrievalOptions { Command = RETRIEVAL_COMMAND }, Ct);

	private static RedactionRule[] AllRules() =>
		[.. BuiltInRedactionRules.All, BuiltInRedactionRules.FortiOsSnmpCommunityName, BuiltInRedactionRules.IndentedKey, BuiltInRedactionRules.VyosTrapTargetCommunity, BuiltInRedactionRules.HsrpGroupAuthentication, BuiltInRedactionRules.JunosSnmpBareName];

	private static List<FeatureRecord> RuleRecords(ServiceProvider provider) =>
		[.. provider.GetRequiredService<FeatureCatalog>().Effective.Where(static record => record.Seam == FeatureSeams.CONFIG_RULE)];

	#region The default group

	/// <summary>
	/// Verifies that the first <c>AddNetTiller</c> puts the group in force for the whole container under the owner of the core, and that a container with the defaults only validates and resolves its client.
	/// </summary>
	[Fact]
	public void AddNetTiller_OnAnEmptyCollection_ListsTheRedactionGroupInTheCatalog()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = Add(services);
		ServiceProvider provider = Build(services);

		// Assert
		Assert.Contains(GroupRecord(GROUP_KEY), RuleRecords(provider));
		Assert.Empty(provider.GetRequiredService<FeatureCatalog>().Findings);
		_ = provider.GetRequiredService<IOptions<NetTillerOptions>>().Value;
		_ = provider.GetRequiredService<INetTillerClient>();
	}

	/// <summary>
	/// Verifies that a second <c>AddNetTiller</c>, for the default domain or for a keyed one, lists the group once.
	/// </summary>
	[Fact]
	public void AddNetTiller_CalledTwiceAndForAKeyedDomain_ListsTheGroupOnce()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = Add(services);
		_ = Add(services);
		_ = Add(services, "lab");
		ServiceProvider provider = Build(services);

		// Assert
		Assert.Single(provider.GetRequiredService<FeatureCatalog>().History, static record => record.Seam == FeatureSeams.CONFIG_RULE && record.Key == GROUP_KEY);
	}

	/// <summary>
	/// Verifies that <c>RemoveDefaults</c> leaves the group in force and writes no problem and no record for it: nothing takes a security group out.
	/// </summary>
	[Fact]
	public void RemoveDefaults_AfterTheDefaults_LeavesTheRedactionGroupInForceWithoutAProblem()
	{
		// Arrange
		ServiceCollection services = new();
		_ = Add(services).RemoveDefaults();
		ServiceProvider provider = Build(services);

		// Act
		List<FeatureRecord> records = RuleRecords(provider);

		// Assert
		Assert.Contains(GroupRecord(GROUP_KEY), records);
		Assert.DoesNotContain(records, static record => record.Key == OTHER_GROUP_KEY);
		Assert.DoesNotContain(provider.GetRequiredService<FeatureCatalog>().History, static record => record.Key == GROUP_KEY && record.Action == FeatureAction.Removed);
		Assert.DoesNotContain(provider.GetRequiredService<FeatureCatalog>().Findings, static finding => finding.Key == GROUP_KEY);
		_ = provider.GetRequiredService<IOptions<NetTillerOptions>>().Value;
	}

	/// <summary>
	/// Verifies that <c>RemoveDefaults</c> called twice, and followed by a second <c>AddNetTiller</c>, still leaves the group alone.
	/// </summary>
	[Fact]
	public void RemoveDefaults_CalledTwiceWithASecondAddNetTiller_LeavesTheRedactionGroupInForce()
	{
		// Arrange
		ServiceCollection services = new();
		_ = Add(services).RemoveDefaults().RemoveDefaults();
		_ = Add(services);

		// Act
		ServiceProvider provider = Build(services);

		// Assert
		Assert.Contains(GroupRecord(GROUP_KEY), RuleRecords(provider));
		Assert.DoesNotContain(provider.GetRequiredService<FeatureCatalog>().Findings, static finding => finding.Key == GROUP_KEY);
	}

	/// <summary>
	/// Verifies that the public configuration-rule verbs that remove are exactly these, and none of them touches the built-in redaction rules: no verb takes the built-in rules out.
	/// </summary>
	[Fact]
	public void ConfigBuilderExtensions_ThePublicRemoveVerbs_DoNotReachTheBuiltInRedactionRules()
	{
		// Act
		string[] verbs = [.. typeof(ConfigBuilderExtensions).GetMethods(BindingFlags.Public | BindingFlags.Static)
			.Where(static method => method.Name.StartsWith("Remove", StringComparison.Ordinal) || method.Name.Contains("BuiltInRedaction", StringComparison.Ordinal))
			.Select(static method => method.Name)
			.Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(["RemoveBuiltInVolatileLineRules", "RemoveFamilyVolatileLineRule", "RemoveSecretLineRule", "RemoveStatefulSecretLineRule", "RemoveVolatileLineRule"], verbs);
	}

	#endregion

	#region The redactor of the container

	/// <summary>
	/// Verifies that with the defaults the redaction that the container makes for its client masks both a line that only a generic rule knows and a line that only a rule of one platform knows, also after <c>RemoveDefaults</c>.
	/// </summary>
	/// <param name="removeDefaults">Whether <c>RemoveDefaults</c> is called.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void ContainerRedactor_WithTheDefaults_MasksTheGenericLineAndThePlatformLine(bool removeDefaults)
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = Add(services);
		if (removeDefaults)
		{
			_ = builder.RemoveDefaults();
		}

		ServiceProvider provider = Build(services);

		// Act
		string generic = RedactThroughTheContainer(provider, GENERIC_SECRET_LINE);
		string platform = RedactThroughTheContainer(provider, PLATFORM_SECRET_LINE);

		// Assert
		Assert.Equal(GENERIC_MASKED_LINE, generic);
		Assert.Equal(PLATFORM_MASKED_LINE, platform);
	}

	/// <summary>
	/// Verifies which built-in rules are marked as the rules of one platform family: the rules that are named after a platform, and nothing else.
	/// </summary>
	[Fact]
	public void BuiltInRedactionRules_TheRulesMarkedAsOnePlatformFamily_AreTheOnesNamedAfterAPlatform()
	{
		// Arrange
		string[] expected =
		[
			"junos.secret-data-marker", "vrp.cipher-marker", "fortios.enc", "fortios.field", "panos.xml-element", "junos.snmp-community-block", "junos.snmp-trap-group", "vrp.mode-cipher", "vyos.api-key", "panos.ike-psk",
			"fortios.snmp-community-name", "vyos.trap-target-community",
			"vrp.mode-plain", "vrp.trap-securityname", "vrp.ipsec-sa-key", "junos.snmp-bare-name",
		];

		// Act
		string[] platform = [.. AllRules().Where(static rule => !rule.IsGeneric).Select(static rule => rule.Id).Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal([.. expected.Order(StringComparer.Ordinal)], platform);
		Assert.True(BuiltInRedactionRules.IndentedKey.IsGeneric);
	}

	/// <summary>
	/// Verifies that a text that belongs to no container, masked with the public static redactor or with a masker made by hand, has every built-in rule and none of the rules of a container.
	/// </summary>
	[Fact]
	public void ConfigRedactorAndSecretMasker_OfATextOfNoContainer_HaveTheBuiltInRulesAndNotTheRulesOfAContainer()
	{
		// Arrange
		ServiceCollection services = new();
		_ = Add(services).ConfigureConfigRules(static rules => rules.AddSecretLineRule(new SecretLineRule("^acme-badge (?<secret>\\S+)$")));
		ServiceProvider provider = Build(services);
		string text = GENERIC_SECRET_LINE + "\nacme-badge BADGEVALUE1";

		// Act
		string staticRedactor = ConfigRedactor.Redact(text);
		string masker = SecretMasker.Empty.MaskConfig(text);
		string container = RedactThroughTheContainer(provider, text);

		// Assert
		Assert.Equal(GENERIC_MASKED_LINE + "\nacme-badge BADGEVALUE1", staticRedactor);
		Assert.Equal(GENERIC_MASKED_LINE + "\nacme-badge BADGEVALUE1", masker);
		Assert.Equal(GENERIC_MASKED_LINE + "\nacme-badge <redacted>", container);
	}

	/// <summary>
	/// Verifies that a snapshot says it was redacted and that its hash is what the hash of the unredacted text is, not the hash of the masked text.
	/// </summary>
	[Fact]
	public void ContainerSnapshot_WithTheDefaults_IsRedactedAndKeepsTheHashOfTheUnredactedText()
	{
		// Arrange
		ServiceCollection services = new();
		_ = Add(services);
		ServiceProvider provider = Build(services);

		// Act
		ConfigSnapshot snapshot = SnapshotThroughTheContainer(provider, GENERIC_SECRET_LINE);

		// Assert
		Assert.True(snapshot.IsRedacted);
		Assert.False(snapshot.IsKeyedHash);
		Assert.Equal(GENERIC_MASKED_LINE, snapshot.Text);
		Assert.Equal(ConfigHash.ComputeNormalized(GENERIC_SECRET_LINE, "cisco_ios", HostNormalizer.Instance), snapshot.Sha256);
		Assert.NotEqual(ConfigHash.ComputeNormalized(GENERIC_MASKED_LINE, "cisco_ios", HostNormalizer.Instance), snapshot.Sha256);
	}

	/// <summary>
	/// Verifies that a line that is too long to be scanned is handled by the structure of the redactor: it is masked whole, with its indentation, when it mentions a secret word and left alone when it does not.
	/// </summary>
	[Fact]
	public void Redact_AnOverLongLine_IsMaskedWholeOnlyWhenItMentionsASecretWord()
	{
		// Arrange
		string secretLine = "  note secret " + new string('a', 5000);
		string plainLine = new string('a', 5000);

		// Act
		string redacted = ConfigRedactor.Redact(secretLine + "\n" + plainLine);

		// Assert
		Assert.Equal("  " + ConfigRedactor.MASK + "\n" + plainLine, redacted);
	}

	/// <summary>
	/// Verifies that a line that the rules keep changing is masked whole by the redaction of a container.
	/// </summary>
	[Fact]
	public void ContainerRedactor_OfALineThatNeverSettles_MasksItWhole()
	{
		// Arrange
		ServiceCollection services = new();
		_ = Add(services);
		ServiceProvider provider = Build(services);
		string[] patterns = [@"^(?<secret>[^\r\n]{1,3})"];
		const string TEXT = "hostname r1\n  ip route 0.0.0.0 0.0.0.0 10.0.0.1";

		// Act
		string redacted = SnapshotThroughTheContainer(provider, TEXT, patterns).Text;

		// Assert
		Assert.Equal("<redacted>\n  <redacted>", redacted);
	}

	/// <summary>
	/// Verifies that the client of a container with the defaults masks both the generic line and the platform line over a scripted device, and that the hash is that of the unredacted text.
	/// </summary>
	[Fact]
	public async Task GetConfigAsync_ThroughTheClientOfAContainerWithTheDefaults_MasksTheGenericLineAndThePlatformLine()
	{
		// Arrange
		ManualTimeProvider time = new();
		string[] device = [GENERIC_SECRET_LINE, PLATFORM_SECRET_LINE, "hostname r1"];
		ServiceProvider provider = BuildContainerWithADevice(time, device);

		// Act
		ConfigSnapshot snapshot = await ReadConfigAsync(provider.GetRequiredService<INetTillerClient>());

		// Assert
		Assert.Equal(string.Join('\n', GENERIC_MASKED_LINE, PLATFORM_MASKED_LINE, "hostname r1"), snapshot.Text);
		Assert.True(snapshot.IsRedacted);
		Assert.Equal(ConfigHash.ComputeNormalized(string.Join('\n', device), "linux", HostNormalizer.Instance), snapshot.Sha256);
	}

	#endregion
}
