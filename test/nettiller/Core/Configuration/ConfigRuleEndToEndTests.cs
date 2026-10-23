// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Configuration;

/// <summary>
/// End-to-end tests of the configuration rules that <c>AddVolatileLineRule</c> and <c>AddSecretLineRule</c> add: through the container and the real client over a scripted device. They prove that a
/// volatile-line rule changes the hash of its device type only, that a secret-line rule masks the snapshot text and never changes the hash, that a rule is shared by every credential domain, and that the same rule from two
/// domains is kept once.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConfigRuleEndToEndTests : IDisposable
{
	private const string HOST = "device.example.com";

	private const string COMMAND = "cat /etc/app.conf";

	private const string STAMP_PATTERN = @"^rotating-stamp \d+$";

	private const string SEED_PATTERN = @"^vendor-seed\s+(?<secret>\S+)$";

	private readonly ManualTimeProvider _time = new();

	private readonly ScriptedDeviceFarm _farm;

	private readonly List<ServiceProvider> _providers = [];

	private string _stamp = "1001";

	/// <summary>Initializes a new instance of the <see cref="ConfigRuleEndToEndTests"/> class.</summary>
	public ConfigRuleEndToEndTests()
	{
		_farm = new ScriptedDeviceFarm(_time)
		{
			ConfigureLinux = shell => shell.Outputs[COMMAND] = ["mode = fast", "rotating-stamp " + _stamp, "vendor-seed zx81qq77"],
		};
	}

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <inheritdoc/>
	public void Dispose()
	{
		foreach (ServiceProvider provider in _providers)
		{
			provider.Dispose();
		}
	}

	private ServiceCollection NewServices()
	{
		ServiceCollection services = new();

		// Registered before AddNetTiller on purpose: the TryAdd registrations keep the test doubles.
		services.AddSingleton<TimeProvider>(_time);
		services.AddSingleton<IDeviceSessionFactory>(_farm.Factory);
		return services;
	}

	private ServiceProvider Build(IServiceCollection services)
	{
		ServiceProvider provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
		_providers.Add(provider);
		return provider;
	}

	private static Action<NetTillerOptions> Domain(Action<NetTillerOptions>? more = null) => options =>
	{
		options.DeviceType = "linux";
		options.Username = "netops";
		options.Password = "pw";
		options.Port = 22;
		more?.Invoke(options);
	};

	private async Task<ConfigSnapshot> ReadAsync(INetTillerClient client, string stamp)
	{
		_stamp = stamp;
		return await client.GetConfigAsync(new DeviceTarget(HOST), ConfigSource.Running, new ConfigRetrievalOptions { Command = COMMAND }, Ct);
	}

	#region Volatile-line rules

	/// <summary>
	/// Verifies that without a rule a changing line changes the hash: the control of the tests that follow.
	/// </summary>
	[Fact]
	public async Task GetConfigAsync_WithoutRules_SeesTheChangingLine()
	{
		// Arrange
		ServiceCollection services = NewServices();
		_ = services.AddNetTillerWithDefaultDrivers(Domain()).UseSshLikeProtocol();
		INetTillerClient client = Build(services).GetRequiredService<INetTillerClient>();

		// Act
		ConfigSnapshot first = await ReadAsync(client, "1001");
		ConfigSnapshot second = await ReadAsync(client, "2002");

		// Assert
		Assert.NotEqual(first.Sha256, second.Sha256);
	}

	/// <summary>
	/// Verifies that a volatile-line rule makes the hash of its device type ignore the line, that the text of the snapshot still holds the line as the device printed it, and that the hash of a text without
	/// the line is the one of a text with it.
	/// </summary>
	[Fact]
	public async Task GetConfigAsync_WithAVolatileRule_HashIgnoresTheLineButTheTextKeepsIt()
	{
		// Arrange
		ServiceCollection services = NewServices();
		_ = AddRules(services.AddNetTillerWithDefaultDrivers(Domain()).UseSshLikeProtocol(), [(STAMP_PATTERN, "linux")], []);
		ServiceProvider provider = Build(services);
		INetTillerClient client = provider.GetRequiredService<INetTillerClient>();

		// Act
		ConfigSnapshot first = await ReadAsync(client, "1001");
		ConfigSnapshot second = await ReadAsync(client, "2002");

		// Assert
		Assert.Equal(first.Sha256, second.Sha256);
		Assert.Contains("rotating-stamp 1001", first.Text, StringComparison.Ordinal);
		Assert.Contains("rotating-stamp 2002", second.Text, StringComparison.Ordinal);
		Assert.Equal(ConfigHash.ComputeNormalized("mode = fast\nvendor-seed zx81qq77", "linux", provider.GetRequiredService<ConfigNormalizer>()), first.Sha256);
	}

	/// <summary>
	/// Verifies that a rule scoped to another device type leaves the hash of this one as it was.
	/// </summary>
	[Fact]
	public async Task GetConfigAsync_WithARuleForAnotherDeviceType_KeepsTheHashOfThisOne()
	{
		// Arrange
		ServiceCollection services = NewServices();
		_ = AddRules(services.AddNetTillerWithDefaultDrivers(Domain()).UseSshLikeProtocol(), [(STAMP_PATTERN, "vendor_x")], []);
		INetTillerClient client = Build(services).GetRequiredService<INetTillerClient>();

		// Act
		ConfigSnapshot first = await ReadAsync(client, "1001");
		ConfigSnapshot second = await ReadAsync(client, "2002");

		// Assert
		Assert.NotEqual(first.Sha256, second.Sha256);
		Assert.Equal(ConfigHash.ComputeNormalized("mode = fast\nrotating-stamp 1001\nvendor-seed zx81qq77", "linux", HostNormalizer.Instance), first.Sha256);
	}

	/// <summary>
	/// Verifies that a rule is shared by every credential domain: one added through a keyed domain changes the hash that the client of the default domain makes, and the client of the keyed domain makes the same hash.
	/// </summary>
	[Fact]
	public async Task GetConfigAsync_WithARuleFromAKeyedDomain_AppliesToEveryDomain()
	{
		// Arrange
		ServiceCollection services = NewServices();
		_ = services.AddNetTillerWithDefaultDrivers(Domain()).UseSshLikeProtocol();
		_ = AddRules(services.AddNetTiller(Domain(), "lab").UseSshLikeProtocol(), [(STAMP_PATTERN, "linux")], []);
		ServiceProvider provider = Build(services);

		// Act
		ConfigSnapshot defaultFirst = await ReadAsync(provider.GetRequiredService<INetTillerClient>(), "1001");
		ConfigSnapshot defaultSecond = await ReadAsync(provider.GetRequiredService<INetTillerClient>(), "2002");
		ConfigSnapshot labSnapshot = await ReadAsync(provider.GetRequiredKeyedService<INetTillerClient>("lab"), "3003");

		// Assert
		Assert.Equal(defaultFirst.Sha256, defaultSecond.Sha256);
		Assert.Equal(defaultFirst.Sha256, labSnapshot.Sha256);
	}

	/// <summary>
	/// Verifies that the same rules added from several credential domains, with new rule objects each time, leave one rule of each kind in the registry, and that the hash is made once over it.
	/// </summary>
	[Fact]
	public async Task AddRules_FromSeveralDomains_RegistersEachRuleOnce()
	{
		// Arrange
		ServiceCollection services = NewServices();
		_ = AddRules(services.AddNetTillerWithDefaultDrivers(Domain()).UseSshLikeProtocol(), [(STAMP_PATTERN, "linux")], [SEED_PATTERN]);
		_ = AddRules(services.AddNetTiller(Domain(), "lab").UseSshLikeProtocol(), [(STAMP_PATTERN, "linux")], [SEED_PATTERN]);
		_ = AddRules(services.AddNetTiller(Domain(), "prod").UseSshLikeProtocol(), [(STAMP_PATTERN, "linux")], [SEED_PATTERN]);
		ServiceProvider provider = Build(services);

		// Act
		ConfigRuleRegistry registry = ConfigRuleRegistry.For(services);
		ConfigSnapshot first = await ReadAsync(provider.GetRequiredKeyedService<INetTillerClient>("prod"), "1001");
		ConfigSnapshot second = await ReadAsync(provider.GetRequiredKeyedService<INetTillerClient>("prod"), "2002");

		// Assert
		_ = Assert.Single(registry.VolatileRules);
		_ = Assert.Single(registry.SecretRules);
		Assert.Equal(1, services.Count(static descriptor => descriptor.ServiceType == typeof(ConfigRuleRegistry)));
		Assert.Equal(first.Sha256, second.Sha256);
	}

	/// <summary>
	/// Verifies that the same rule added twice leaves it once.
	/// </summary>
	[Fact]
	public void AddRules_TwiceWithTheSameRule_RegistersItOnce()
	{
		// Arrange
		ServiceCollection services = NewServices();
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers(Domain()).UseSshLikeProtocol();

		// Act
		_ = AddRules(builder, [(STAMP_PATTERN, "linux")], [SEED_PATTERN]);
		_ = AddRules(builder, [(STAMP_PATTERN, "LINUX")], [SEED_PATTERN]);

		// Assert
		ConfigRuleRegistry registry = ConfigRuleRegistry.For(services);
		_ = Assert.Single(registry.VolatileRules);
		_ = Assert.Single(registry.SecretRules);
	}

	/// <summary>
	/// Verifies that a normalizer the host registered wins end to end: the client hashes through it, so the volatile-line rule has no effect, while the secret-line rule still masks the text.
	/// </summary>
	[Fact]
	public async Task GetConfigAsync_WithAHostNormalizer_UsesItAndStillAppliesSecretRules()
	{
		// Arrange
		ServiceCollection services = NewServices();
		ConfigNormalizer hostNormalizer = new();
		_ = services.AddSingleton(hostNormalizer);
		_ = AddRules(services.AddNetTillerWithDefaultDrivers(Domain()).UseSshLikeProtocol(), [(STAMP_PATTERN, "linux")], [SEED_PATTERN]);
		ServiceProvider provider = Build(services);
		INetTillerClient client = provider.GetRequiredService<INetTillerClient>();

		// Act
		ConfigSnapshot first = await ReadAsync(client, "1001");
		ConfigSnapshot second = await ReadAsync(client, "2002");

		// Assert
		Assert.Same(hostNormalizer, provider.GetRequiredService<ConfigNormalizer>());
		Assert.NotEqual(first.Sha256, second.Sha256);
		Assert.DoesNotContain("zx81qq77", first.Text, StringComparison.Ordinal);
	}

	#endregion

	#region Secret-line rules

	/// <summary>
	/// Verifies that a secret-line rule masks its secret in the text of the snapshot and does not change the hash, which covers the unredacted text: the hash is the one a client without the rule makes.
	/// </summary>
	[Fact]
	public async Task GetConfigAsync_WithASecretRule_MasksTheTextAndKeepsTheHash()
	{
		// Arrange
		ServiceCollection withRule = NewServices();
		_ = AddRules(withRule.AddNetTillerWithDefaultDrivers(Domain()).UseSshLikeProtocol(), [], [SEED_PATTERN]);
		ServiceCollection without = NewServices();
		_ = without.AddNetTillerWithDefaultDrivers(Domain()).UseSshLikeProtocol();
		INetTillerClient ruled = Build(withRule).GetRequiredService<INetTillerClient>();
		INetTillerClient plain = Build(without).GetRequiredService<INetTillerClient>();

		// Act
		ConfigSnapshot masked = await ReadAsync(ruled, "1001");
		ConfigSnapshot unmasked = await ReadAsync(plain, "1001");

		// Assert
		Assert.DoesNotContain("zx81qq77", masked.Text, StringComparison.Ordinal);
		Assert.Contains("vendor-seed " + ConfigRedactor.MASK, masked.Text, StringComparison.Ordinal);
		Assert.Contains("zx81qq77", unmasked.Text, StringComparison.Ordinal);
		Assert.Equal(unmasked.Sha256, masked.Sha256);
	}

	/// <summary>
	/// Verifies that the secret-line rules and the <see cref="NetTillerOptions.SecretLinePatterns"/> of the domain apply together.
	/// </summary>
	[Fact]
	public async Task GetConfigAsync_WithASecretRuleAndOptionPatterns_AppliesBoth()
	{
		// Arrange
		ServiceCollection services = NewServices();
		_ = AddRules(services.AddNetTillerWithDefaultDrivers(Domain(static options => options.SecretLinePatterns.Add(@"^mode\s*=\s*(?<secret>\S+)$"))).UseSshLikeProtocol(), [], [SEED_PATTERN]);
		INetTillerClient client = Build(services).GetRequiredService<INetTillerClient>();

		// Act
		ConfigSnapshot snapshot = await ReadAsync(client, "1001");

		// Assert
		Assert.DoesNotContain("zx81qq77", snapshot.Text, StringComparison.Ordinal);
		Assert.DoesNotContain("fast", snapshot.Text, StringComparison.Ordinal);
		Assert.Contains("rotating-stamp 1001", snapshot.Text, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a domain that switched redaction off still returns the text as the device printed it: a secret-line rule is a redaction rule, not a switch.
	/// </summary>
	[Fact]
	public async Task GetConfigAsync_WithASecretRuleAndRedactionOff_ReturnsTheRawText()
	{
		// Arrange
		ServiceCollection services = NewServices();
		_ = AddRules(services.AddNetTillerWithDefaultDrivers(Domain(static options => options.RedactConfigSecrets = false)).UseSshLikeProtocol(), [], [SEED_PATTERN]);
		INetTillerClient client = Build(services).GetRequiredService<INetTillerClient>();

		// Act
		ConfigSnapshot snapshot = await ReadAsync(client, "1001");

		// Assert
		Assert.False(snapshot.IsRedacted);
		Assert.Contains("vendor-seed zx81qq77", snapshot.Text, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a secret-line rule is shared by every credential domain: a rule added through a keyed builder masks the snapshot of the default domain.
	/// </summary>
	[Fact]
	public async Task GetConfigAsync_WithASecretRuleFromAKeyedDomain_MasksTheSnapshotOfTheDefaultDomain()
	{
		// Arrange
		ServiceCollection services = NewServices();
		_ = services.AddNetTillerWithDefaultDrivers(Domain()).UseSshLikeProtocol();
		_ = AddRules(services.AddNetTiller(Domain(), "lab").UseSshLikeProtocol(), [], [SEED_PATTERN]);
		INetTillerClient client = Build(services).GetRequiredService<INetTillerClient>();

		// Act
		ConfigSnapshot snapshot = await ReadAsync(client, "1001");

		// Assert
		Assert.DoesNotContain("zx81qq77", snapshot.Text, StringComparison.Ordinal);
	}

	#endregion

	#region A rule that is refused

	/// <summary>
	/// Verifies that adding a rule that is refused fails the call with the fixed text, as any programming error does, and that the rules added before are kept.
	/// </summary>
	[Fact]
	public void AddVolatileLineRule_WithARefusedRule_ThrowsTheFixedTextAndKeepsEarlierRules()
	{
		// Arrange
		ServiceCollection services = NewServices();
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers(Domain()).UseSshLikeProtocol();

		// Act
		ArgumentException exception = Assert.Throws<ArgumentException>(() => AddRules(builder, [(STAMP_PATTERN, "linux"), ("^zqmarker(?=x)", "linux")], []));

		// Assert
		Assert.Contains(ConfigBuilderExtensions.NOT_LINEAR_TIME_MESSAGE, exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("zqmarker", exception.Message, StringComparison.Ordinal);
		_ = Assert.Single(ConfigRuleRegistry.For(services).VolatileRules);
	}

	#endregion

	// The verbs of a package that teaches the client about the lines of a vendor: new rule objects on every call, as a verb that is called once for each credential domain creates them.
	private static INetTillerBuilder AddRules(INetTillerBuilder builder, IReadOnlyList<(string Pattern, string? DeviceType)> volatileRules, IReadOnlyList<string> secretPatterns)
	{
		foreach ((string pattern, string? deviceType) in volatileRules)
		{
			_ = builder.ConfigureConfigRules(rules => rules.AddVolatileLineRule(new VolatileLineRule(pattern, deviceType, "A line the vendor rewrites on every read.")));
		}

		foreach (string pattern in secretPatterns)
		{
			_ = builder.ConfigureConfigRules(rules => rules.AddSecretLineRule(new SecretLineRule(pattern, "A secret the vendor prints in the clear.")));
		}

		return builder;
	}
}
