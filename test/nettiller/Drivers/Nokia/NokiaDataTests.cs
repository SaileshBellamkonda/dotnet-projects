// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Nokia;

/// <summary>
/// Tests of the data that travels with the Nokia driver: the detection fingerprints, the port-state profile of the platform, the configuration family that the platform applies (every family, so the driver adds no rule), and the fact that each of them
/// is in force exactly when the verb that adds the driver was called and is gone, or never was there, when it was not.
/// </summary>
/// <remarks>
/// <para>
/// Every expectation is a fixed literal. The fingerprints and the patterns of the profile are those that the platform was written from (captures of a real SR Linux 26.7.2), so a change to one of them is a change to what the platform recognizes and must be made on purpose.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NokiaDataTests
{
	private const string DEVICE_TYPE = "nokia_srl";

	// A configuration that holds a line that every platform shares (an uptime comment) and a line of the SR Linux text, which no pattern drops.
	private const string MIXED_CONFIG = "# uptime 12 days\nset / system name host-name srl1\nend";

	private const string MIXED_CONFIG_NORMALIZED = "set / system name host-name srl1\nend";

	// An SR Linux device as a generic session sees it: the welcome banner (only when asked for), the two-line prompt, the table of show version, and the parse error that every other command gets.
	private const string SRL_BANNER = "Last login: Sun Oct 25 04:43:32 2026 from 192.0.2.1\r\n\r\nWelcome to the Nokia SR Linux CLI.\r\n\r\n";

	private const string SRL_PROMPT = "\r\n--{ running }--[  ]--\r\nA:admin@n1# ";

	private const string SRL_VERSION = "-------------------------------------------------------------------------------\r\nHostname             : n1\r\nChassis Type         : 7220 IXR-D2L\r\nOS                   : SR Linux\r\nSoftware Version     : v26.7.2\r\n-------------------------------------------------------------------------------";

	// The fixed text of the problem that a profile added for a platform whose description holds one gets.
	private const string HELD_TEXT = "The description of the platform holds an entry under this key, so this call changed nothing. Update the extension to replace the entry.";

	private const string SRL_UNKNOWN = "Parsing error: Unknown token 'x'. Options are ['!', '#', '..', '/', 'acl', 'back', 'bash', 'bfd']";

	private readonly ManualTimeProvider _time = new();

	/// <summary>
	/// Verifies the fingerprints of the platform with fixed literals: the welcome line of the CLI, read from the login text with the default options, and the operating system line of <c>show version</c>, read line by line, both at the priority of a fingerprint that
	/// only the platform prints.
	/// </summary>
	[Fact]
	public void Detection_OfThePlatform_HoldsTheWelcomeLineAndTheOperatingSystemLine()
	{
		// Arrange
		DeviceDriverRegistry registry = RegistryOf(static drivers => drivers.AddNokiaDriver());

		// Act
		bool described = registry.TryGetPlatform(DEVICE_TYPE, out PlatformDescriptor? platform);

		// Assert
		Assert.True(described);
		Assert.Equal(2, platform!.Detection.Count);

		DetectionSignature welcome = platform.Detection[0];
		Assert.Equal(DetectionSource.LoginText, welcome.Source);
		Assert.Equal(string.Empty, welcome.Command);
		Assert.Equal("Welcome to the Nokia SR Linux CLI", welcome.Pattern);
		Assert.Equal(RegexOptions.IgnoreCase, welcome.Options);
		Assert.Equal(90, welcome.Priority);

		DetectionSignature version = platform.Detection[1];
		Assert.Equal(DetectionSource.Command, version.Source);
		Assert.Equal("show version", version.Command);
		Assert.Equal(@"^OS\s*:\s*SR Linux", version.Pattern);
		Assert.Equal(RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Multiline, version.Options);
		Assert.Equal(90, version.Priority);
	}

	/// <summary>
	/// Verifies that the description of the platform names it <c>nokia_srl</c>, gives it no alias and leaves its configuration family at every family: the platform has no family rule of its own, so no rule travels with the driver.
	/// </summary>
	[Fact]
	public void Descriptor_OfThePlatform_HasNoAliasAndTheFamilyOfEveryPlatform()
	{
		// Arrange
		DeviceDriverRegistry registry = RegistryOf(static drivers => drivers.AddNokiaDriver());

		// Act
		bool described = registry.TryGetPlatform(DEVICE_TYPE, out PlatformDescriptor? platform);

		// Assert
		Assert.True(described);
		Assert.Equal(DEVICE_TYPE, platform!.Name);
		Assert.Empty(platform.Aliases);
		Assert.Equal(ConfigFamilyId.All, platform.ConfigFamily);
		Assert.Equal([TransportLoginStyle.TransportAuthenticated], platform.AcceptedLogins);
	}

	/// <summary>
	/// Verifies that the driver changes no configuration text: the normalizer of a host that added the driver, the normalizer of a host that did not and the normalizer that is made with its public constructor give the same text for the device type of the platform, and
	/// each of them drops the uptime comment that every platform shares.
	/// </summary>
	[Fact]
	public void Normalize_OfTheDeviceTypeOfThePlatform_IsTheSameWithAndWithoutTheDriver()
	{
		// Act
		string with = NormalizerOf(static drivers => drivers.AddNokiaDriver()).Normalize(MIXED_CONFIG, DEVICE_TYPE);
		string without = NormalizerOf(null).Normalize(MIXED_CONFIG, DEVICE_TYPE);
		string removed = NormalizerOf(static drivers => drivers.AddNokiaDriver().RemoveNokiaDriver()).Normalize(MIXED_CONFIG, DEVICE_TYPE);
		string publicConstructor = new ConfigNormalizer().Normalize(MIXED_CONFIG, DEVICE_TYPE);

		// Assert
		Assert.Equal(MIXED_CONFIG_NORMALIZED, with);
		Assert.Equal(MIXED_CONFIG_NORMALIZED, without);
		Assert.Equal(MIXED_CONFIG_NORMALIZED, removed);
		Assert.Equal(MIXED_CONFIG_NORMALIZED, publicConstructor);
	}

	/// <summary>
	/// Verifies that the verbs add and take out no configuration rule: the feature log of a host that added the driver holds no record on the configuration rule seam that the host without it does not hold.
	/// </summary>
	[Fact]
	public void AddNokiaDriver_OnAHost_WritesNoConfigRule()
	{
		// Act
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureDrivers(static drivers => drivers.AddNokiaDriver());
		using ServiceProvider provider = services.BuildServiceProvider();
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();
		ServiceCollection plain = new();
		_ = plain.AddNetTiller();
		using ServiceProvider plainProvider = plain.BuildServiceProvider();
		FeatureCatalog plainCatalog = plainProvider.GetRequiredService<FeatureCatalog>();

		// Assert
		Assert.Contains(plainCatalog.Effective, static record => record.Seam == FeatureSeams.CONFIG_RULE);
		Assert.Equal(
			[.. plainCatalog.Effective.Where(static record => record.Seam == FeatureSeams.CONFIG_RULE).Select(static record => record.Key)],
			[.. catalog.Effective.Where(static record => record.Seam == FeatureSeams.CONFIG_RULE).Select(static record => record.Key)]);
		Assert.Equal(plainCatalog.History.Count(static record => record.Seam == FeatureSeams.CONFIG_RULE), catalog.History.Count(static record => record.Seam == FeatureSeams.CONFIG_RULE));
	}

	/// <summary>
	/// Verifies that the port-state profile of the platform comes with the driver: a host that added the driver reads it from the registry, with the commands, the patterns and the flags that the Port/Down flow relies on, and a host that did not add the driver, or
	/// removed it again, has none. The pattern that reads the name of the port is the one the profile holds as its own copy, pinned here as a literal.
	/// </summary>
	[Fact]
	public void PortStateProfile_OfTheDriver_IsInTheRegistryOfAHostThatAddedItAndOnlyThere()
	{
		// Act
		ResolvedPortStateProfile? added = RegistryOf(static drivers => drivers.AddNokiaDriver()).GetPortStateProfile(DEVICE_TYPE);
		ResolvedPortStateProfile? never = RegistryOf(null).GetPortStateProfile(DEVICE_TYPE);
		ResolvedPortStateProfile? removed = RegistryOf(static drivers => drivers.AddNokiaDriver().RemoveNokiaDriver()).GetPortStateProfile(DEVICE_TYPE);

		// Assert
		Assert.NotNull(added);
		Assert.Equal("show interface {interface}", added.Profile.StatusCommand);
		Assert.Equal(@"^(?<name>\S+) is (?:up|down)\b", added.Profile.NamePattern);
		Assert.Equal(["set / interface {interface} admin-state disable"], added.Profile.ShutdownCommands);
		Assert.Equal(["set / interface {interface} admin-state enable"], added.Profile.NoShutdownCommands);
		Assert.Equal([@"^\S+ is down, reason port-admin-disabled\b"], added.Profile.AdminDownPatterns);
		Assert.Equal([@"^\S+ is up\b"], added.Profile.OperUpPatterns);
		Assert.Equal([@"^\S+ is down\b"], added.Profile.OperDownPatterns);
		Assert.Equal([@"\A\s*=+\s*=+\s*\z", @"^Parsing error:", @"^Error: Failed to parse value"], added.Profile.NotFoundPatterns);
		Assert.Equal([@"^(?:mgmt|system)0(?:\.\d+)?$"], added.Profile.ManagementInterfacePatterns);
		Assert.True(added.CommitAfter);
		Assert.False(added.SharedCandidate);
		Assert.Null(never);
		Assert.Null(removed);
	}

	/// <summary>
	/// Verifies that the profile is part of the description of the platform and not an attachment of the verb: the description holds the entry under the key of the port-state profile, so a host that replaces the profile with the update verb of the profiles package
	/// finds one to replace.
	/// </summary>
	[Fact]
	public void PortStateProfile_OfTheDriver_IsAnEntryOfTheDescriptionOfThePlatform()
	{
		// Arrange
		DeviceDriverRegistry registry = RegistryOf(static drivers => drivers.AddNokiaDriver());

		// Act
		bool described = registry.TryGetPlatform(DEVICE_TYPE, out PlatformDescriptor? platform);

		// Assert
		Assert.True(described);
		Assert.True(platform!.Extensions.ContainsKey("port-state"));
		Assert.True(platform.TryGetExtension("port-state", out PortStateProfile? profile));
		Assert.Equal("show interface {interface}", profile.StatusCommand);
	}

	/// <summary>
	/// Verifies that a host that adds a port-state profile for the platform while the driver is registered gets a start-up problem and no change, because the description of the platform already holds a profile, and that the update verb of the profiles package replaces
	/// the profile without a problem: the one finding, unfiltered, is the problem with the fixed text under the owner of the profiles package, it is the one open problem, the options of the container refuse to start with its text, and the profile read from the registry
	/// stays the one of the driver; with the update verb there is no finding and the read profile is the replacement.
	/// </summary>
	[Fact]
	public void AddPortStateProfile_ForThePlatformOfTheDriver_IsAStartupProblemAndTheUpdateVerbReplacesTheProfile()
	{
		// Arrange
		PortStateProfile held = ProfileOfTheDriver();
		PortStateProfile replacement = held with { ManagementInterfacePatterns = [] };
		ServiceCollection added = new();
		_ = added.AddNetTiller().ConfigureDrivers(drivers => drivers.AddNokiaDriver().AddPortStateProfile(DEVICE_TYPE, replacement));
		ServiceCollection updated = new();
		_ = updated.AddNetTiller().ConfigureDrivers(drivers => drivers.AddNokiaDriver().UpdatePortStateProfile(DEVICE_TYPE, replacement));
		using ServiceProvider addedProvider = added.BuildServiceProvider();
		using ServiceProvider updatedProvider = updated.BuildServiceProvider();
		FeatureCatalog addedCatalog = addedProvider.GetRequiredService<FeatureCatalog>();
		FeatureCatalog updatedCatalog = updatedProvider.GetRequiredService<FeatureCatalog>();

		// Act
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => addedProvider.GetRequiredService<IOptions<NetTillerOptions>>().Value);
		_ = updatedProvider.GetRequiredService<IOptions<NetTillerOptions>>().Value;

		// Assert
		FeatureFinding problem = new(FeatureSeams.PLATFORM_DATA, "extension.nokia_srl.port-state", null, FeatureSeverity.Problem, HELD_TEXT, "GoldBull.NetTiller.Profiles");
		Assert.Equal([problem], addedCatalog.Findings);
		Assert.Equal([problem], addedCatalog.OpenProblems);
		Assert.Equal(["NetTiller feature problem on the seam 'platform-data' (key 'extension.nokia_srl.port-state'): " + HELD_TEXT], failure.Failures);
		Assert.Equal([@"^(?:mgmt|system)0(?:\.\d+)?$"], addedProvider.GetRequiredService<DeviceDriverRegistry>().GetPortStateProfile(DEVICE_TYPE)!.Profile.ManagementInterfacePatterns);
		Assert.Empty(updatedCatalog.Findings);
		Assert.Empty(updatedCatalog.OpenProblems);
		Assert.Empty(updatedProvider.GetRequiredService<DeviceDriverRegistry>().GetPortStateProfile(DEVICE_TYPE)!.Profile.ManagementInterfacePatterns);
	}

	/// <summary>
	/// Verifies the detection end to end, with the welcome banner and with the commands alone: the registry of a host that added the driver reports SR Linux for the device at the accuracy of a fingerprint that only the platform prints, and the registry of a host
	/// that did not add it reports no such platform, because the detector reads the fingerprints from the descriptions of the registry only.
	/// </summary>
	/// <param name="withBanner">Whether the device prints its welcome banner at login.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task Detect_AnSrLinuxDevice_IsReportedOnlyByAHostThatAddedTheDriver(bool withBanner)
	{
		// Arrange
		DeviceDriverRegistry with = RegistryOf(static drivers => drivers.AddNokiaDriver());
		DeviceDriverRegistry without = RegistryOf(null);

		// Act
		DeviceTypeDetectionResult found = await DetectAsync(with, withBanner);
		DeviceTypeDetectionResult missed = await DetectAsync(without, withBanner);

		// Assert
		Assert.Equal(DEVICE_TYPE, found.BestMatch);
		Assert.Equal(90, found.BestAccuracy);
		Assert.Contains(found.Candidates, static candidate => candidate.DeviceType == DEVICE_TYPE);
		Assert.NotEqual(DEVICE_TYPE, missed.BestMatch);
		Assert.DoesNotContain(missed.Candidates, static candidate => candidate.DeviceType == DEVICE_TYPE);
	}

	private static PortStateProfile ProfileOfTheDriver()
	{
		DeviceDriverRegistry registry = RegistryOf(static drivers => drivers.AddNokiaDriver());
		Assert.True(registry.TryGetPlatform(DEVICE_TYPE, out PlatformDescriptor? platform));
		Assert.True(platform.TryGetExtension("port-state", out PortStateProfile? profile));
		return profile;
	}

	private async Task<DeviceTypeDetectionResult> DetectAsync(DeviceDriverRegistry registry, bool withBanner)
	{
		ScriptedDeviceTransport transport = TestSessions.NewTransport(_time, SRL_PROMPT);
		_ = transport.Emit((withBanner ? SRL_BANNER : string.Empty) + SRL_PROMPT);
		transport.Responder = static write =>
		{
			string command = write.TrimEnd('\r', '\n');
			string output = command == "show version" ? SRL_VERSION : SRL_UNKNOWN;
			return [new ScriptChunk(command + "\r\n" + output + "\r\n" + SRL_PROMPT)];
		};

		await using DeviceSession session = await TestSessions.OpenAsync("generic", transport, _time);
		SignatureDeviceTypeDetector detector = new(registry, _time);
		return await detector.DetectAsync(session, null, new DeviceTypeDetectionOptions(), TestSessions.Token);
	}

	private static ConfigNormalizer NormalizerOf(Action<IDriversBuilder>? configure)
	{
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTiller();
		if (configure is not null)
		{
			_ = builder.ConfigureDrivers(configure);
		}

		using ServiceProvider provider = services.BuildServiceProvider();
		return provider.GetRequiredService<ConfigNormalizer>();
	}

	private static DeviceDriverRegistry RegistryOf(Action<IDriversBuilder>? configure)
	{
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTiller();
		if (configure is not null)
		{
			_ = builder.ConfigureDrivers(configure);
		}

		using ServiceProvider provider = services.BuildServiceProvider();
		return provider.GetRequiredService<DeviceDriverRegistry>();
	}
}
