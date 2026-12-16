// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Vyos;

/// <summary>
/// Tests of the verbs of the Vyos package on the drivers scope: what a host holds without them, what the add verb puts in the registry (the key <c>vyos</c> and its two aliases <c>vyatta_vyos</c> and <c>brocade_vyos</c>), in the feature log and in the configuration rules (the two
/// config family switches of the aliases), what the remove verb takes out again and what it leaves, and how the verbs treat a second call, a missing driver, a key that another owner holds, the verbs of the drivers scope that remove or change the driver, and a missing argument. The
/// package has no update verb and no file-transfer command set, so there is none to test.
/// </summary>
/// <remarks>
/// <para>
/// The model that the drivers scope keeps is internal to NetTiller.Core, so the tests read the result through public surfaces only: the driver registry that a host builds with <c>AddNetTiller</c>, the feature catalog of its container and the configuration normalizer it resolves.
/// Every expected key, owner, group and text is a literal written out here, so a change of one of them is a deliberate change of a test. A host that holds no driver verb is a plain <c>AddNetTiller()</c> container: the helpers of the test kit add the default drivers, which include
/// this package, so they are not used for the side that must not hold the driver.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class VyosVerbTests
{
	private const string KEY = "vyos";

	private const string VYATTA = "vyatta_vyos";

	private const string BROCADE = "brocade_vyos";

	private const string ASSEMBLY_NAME = "GoldBull.NetTiller.Drivers.Vyos";

	private const string GROUP_NAME = "Vyos";

	private const string HOST_OWNER = "Acme.Host";

	private const string CORE_OWNER = "GoldBull.NetTiller.Core";

	private const string PROFILES_OWNER = "GoldBull.NetTiller.Profiles";

	private const string DOMAIN = "lab";

	private const string GREETING_PATTERN = "Welcome to VyOS!";

	// The fixed text of the problem that a second owner on one driver key gets, written out here so that a change of the wording is a deliberate change of this test.
	private const string ADDED_TEXT = "The item was added before by another package, so this call changed nothing. Add it from one package only.";

	// The fixed text of the problem that a driver whose name or alias is taken by another driver or by an alias gets.
	private const string NAME_TAKEN_TEXT = "A name of the driver is taken by another driver or by an alias, so the driver was not added.";

	// The fixed text of the information that a second add of a driver that was changed in the meantime gets.
	private const string ADDED_BEFORE_TEXT = "The driver was added before by the same package, so this call changed nothing. Update it to change it.";

	// The fixed text of the problem that a profile added for a platform whose description holds one gets.
	private const string HELD_TEXT = "The description of the platform holds an entry under this key, so this call changed nothing. Update the extension to replace the entry.";

	private static readonly string[] _threeKeys = [BROCADE, VYATTA, KEY];

	/// <summary>
	/// Verifies that a host that calls no driver verb holds no VyOS platform: the platform, its two aliases, its fingerprints, its port-state profile and the switches of its aliases come with the package of the driver and with nothing else.
	/// </summary>
	[Fact]
	public void AddNetTiller_WithoutAnyDriverVerb_HoldsNoVyosKeyAndNoSwitch()
	{
		// Act
		HostView plain = Build(null);

		// Assert
		Assert.DoesNotContain(KEY, plain.DeviceTypes);
		Assert.DoesNotContain(VYATTA, plain.DeviceTypes);
		Assert.DoesNotContain(BROCADE, plain.DeviceTypes);
		Assert.All(_threeKeys, key => Assert.False(plain.Keys[key].HasPlatform));
		Assert.All(_threeKeys, key => Assert.False(plain.HasPortStateProfile(key)));
		Assert.Empty(plain.DetectionHolders);
		Assert.DoesNotContain(plain.History, IsAliasSwitch);
		Assert.Contains("generic", plain.DeviceTypes);
	}

	/// <summary>
	/// Verifies that the add verb puts the driver of this package in the registry under the three keys: the type of the driver is defined in the assembly of this package, and every key resolves to the platform <c>vyos</c> that the driver describes.
	/// </summary>
	[Fact]
	public void AddVyosDriver_OnAHost_ResolvesTheVyosDriverUnderItsThreeKeys()
	{
		// Act
		HostView host = Build(static drivers => drivers.AddVyosDriver());

		// Assert
		Assert.All(_threeKeys, key => Assert.Contains(key, host.DeviceTypes));
		Assert.All(_threeKeys, key => Assert.Equal(new KeyView(true, "vyos", ASSEMBLY_NAME, "VyosDriver"), host.Keys[key]));
	}

	/// <summary>
	/// Verifies that the add verb adds exactly the three keys and no other: the registry of a host that added the driver holds the keys of a host that did not and <c>brocade_vyos</c>, <c>vyatta_vyos</c> and <c>vyos</c>, and no key with a protocol suffix.
	/// </summary>
	[Fact]
	public void AddVyosDriver_OnAHost_AddsExactlyTheThreeKeys()
	{
		// Arrange
		HostView plain = Build(null);

		// Act
		HostView host = Build(static drivers => drivers.AddVyosDriver());

		// Assert
		Assert.Equal(plain.DeviceTypes.Count + 3, host.DeviceTypes.Count);
		Assert.Equal([.. plain.DeviceTypes.Concat(_threeKeys).Order(StringComparer.Ordinal)], host.DeviceTypes);
		Assert.Equal(_threeKeys, host.DeviceTypes.Where(static type => type.Contains("vyos", StringComparison.Ordinal)));
	}

	/// <summary>
	/// Verifies that the add verb records one Added entry on the driver seam under the key of the platform and the owner of this package, and no entry for the aliases and no finding: the feature log tells which package supplied the driver.
	/// </summary>
	[Fact]
	public void AddVyosDriver_OnAHost_RecordsOneAddUnderTheOwnerOfThePackageAndNoFinding()
	{
		// Arrange
		HostView plain = Build(null);

		// Act
		HostView host = Build(static drivers => drivers.AddVyosDriver());

		// Assert
		FeatureRecord added = Assert.Single(host.History, static record => record.Seam == FeatureSeams.DRIVER && record.Action == FeatureAction.Added && record.Key.Contains("vyos", StringComparison.Ordinal));
		Assert.Equal(KEY, added.Key);
		Assert.Equal(ASSEMBLY_NAME, added.Owner);
		Assert.Equal(FeatureScope.Container, added.Scope);
		Assert.Equal(plain.History.Count(static record => record.Seam == FeatureSeams.DRIVER) + 1, host.History.Count(static record => record.Seam == FeatureSeams.DRIVER));
		Assert.Empty(host.Findings);
	}

	/// <summary>
	/// Verifies that the add verb puts the config family switches of the two aliases in force: the feature log of a host that called the verb holds two Added entries on the configuration-rule seam under the family-name keys, recorded under the owner of the core (the verb
	/// of the configuration-rules scope that makes them is a verb of the core), that the host without the driver does not hold, both are effective items, and the add writes no finding.
	/// </summary>
	[Fact]
	public void AddVyosDriver_OnAHost_PutsTheTwoAliasSwitchesInForce()
	{
		// Arrange
		HostView plain = Build(null);

		// Act
		HostView host = Build(static drivers => drivers.AddVyosDriver());

		// Assert
		Assert.DoesNotContain(plain.History, IsAliasSwitch);
		FeatureRecord[] added = [.. host.History.Where(static record => IsAliasSwitch(record) && record.Action == FeatureAction.Added)];
		Assert.Equal(2, added.Length);
		Assert.Equal(2, added.Select(static record => record.Key).Distinct(StringComparer.Ordinal).Count());
		Assert.All(added, static record => Assert.Equal(CORE_OWNER, record.Owner));
		Assert.Equal(2, host.Effective.Count(IsAliasSwitch));
		Assert.Empty(host.Findings);
	}

	/// <summary>
	/// Verifies that a second call of the add verb changes nothing and says nothing: the definition it adds is the same object every time and the switches are put in force once, so the registry and the feature log are those of one call, with one Added entry for the driver
	/// and one for each of the two switches.
	/// </summary>
	[Fact]
	public void AddVyosDriver_CalledTwice_ChangesNothingTheSecondTimeAndWritesNoFinding()
	{
		// Arrange
		HostView once = Build(static drivers => drivers.AddVyosDriver());

		// Act
		HostView twice = Build(static drivers => drivers.AddVyosDriver().AddVyosDriver());

		// Assert
		Assert.Equal(once.DeviceTypes, twice.DeviceTypes);
		Assert.Equal(once.History, twice.History);
		Assert.Equal(once.Effective, twice.Effective);
		Assert.Equal(2, twice.History.Count(static record => IsAliasSwitch(record) && record.Action == FeatureAction.Added));
		Assert.Equal(1, twice.History.Count(static record => record.Seam == FeatureSeams.DRIVER && record.Key == KEY && record.Action == FeatureAction.Added));
		Assert.Empty(twice.Findings);
	}

	/// <summary>
	/// Verifies that the registry makes a new driver for every session: two resolutions of a key give two objects of the driver of the platform, and an object is never shared between sessions, whichever of the three keys is resolved.
	/// </summary>
	/// <param name="key">The key that is resolved.</param>
	[Theory]
	[InlineData("vyos")]
	[InlineData("vyatta_vyos")]
	[InlineData("brocade_vyos")]
	public void TheDriver_OnAHost_IsMadeAnewForEveryResolution(string key)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(key);
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureDrivers(static drivers => drivers.AddVyosDriver());
		using ServiceProvider provider = services.BuildServiceProvider();
		DeviceDriverRegistry registry = provider.GetRequiredService<DeviceDriverRegistry>();

		// Act
		DeviceDriver first = registry.Resolve(key);
		DeviceDriver second = registry.Resolve(key);

		// Assert
		Assert.NotSame(first, second);
		Assert.Equal("VyosDriver", first.GetType().Name);
		Assert.Equal("VyosDriver", second.GetType().Name);
	}

	/// <summary>
	/// Verifies that the add verb from the builder of a credential domain writes one piece of information about the driver, which applies to every domain, once, and nothing else: the two switches are put in force for the whole container through the scope of the default domain, so
	/// they add no finding of their own. The default builder writes none (see the test of the add record).
	/// </summary>
	[Fact]
	public void AddVyosDriver_OnAKeyedBuilder_RecordsOneInformationThatItAppliesToEveryDomain()
	{
		// Act
		HostView keyed = Build(static drivers => drivers.AddVyosDriver(), DOMAIN);

		// Assert
		FeatureFinding finding = Assert.Single(keyed.Findings);
		Assert.Equal(FeatureSeverity.Information, finding.Severity);
		Assert.Equal(FeatureSeams.DRIVER, finding.Seam);
		Assert.Equal(KEY, finding.Key);
		Assert.Equal(DOMAIN, finding.Domain);
		Assert.Equal(ASSEMBLY_NAME, finding.Owner);
		Assert.Contains("every credential domain", finding.Text, StringComparison.Ordinal);
		Assert.All(_threeKeys, key => Assert.Contains(key, keyed.DeviceTypes));
		Assert.Equal(2, keyed.Effective.Count(IsAliasSwitch));
	}

	/// <summary>
	/// Verifies the same for the pair of verbs: the add and the remove from the builder of a credential domain write one piece of information each, both about the driver.
	/// </summary>
	[Fact]
	public void AddAndRemoveVyosDriver_OnAKeyedBuilder_RecordOneInformationEach()
	{
		// Act
		HostView keyed = Build(static drivers => drivers.AddVyosDriver().RemoveVyosDriver(), DOMAIN);

		// Assert
		Assert.Equal(2, keyed.Findings.Count);
		Assert.All(keyed.Findings, static finding =>
		{
			Assert.Equal(FeatureSeverity.Information, finding.Severity);
			Assert.Equal(FeatureSeams.DRIVER, finding.Seam);
			Assert.Equal(KEY, finding.Key);
		});
		Assert.DoesNotContain(keyed.DeviceTypes, static type => type.Contains("vyos", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that a port-state profile added for the platform of the driver while the driver is registered is a start-up problem and changes nothing, because the description of the platform already holds a profile, and that the update verb of the profiles package replaces the
	/// profile without a problem: the one finding is the problem with the fixed text under the owner of the profiles package for the key of the platform, the options of the container refuse to start with its text, and the profile read from the registry stays the one of the driver;
	/// with the update verb there is no finding and the read profile is the replacement, under all three keys.
	/// </summary>
	[Fact]
	public void AddPortStateProfile_ForThePlatformOfTheDriver_IsAStartupProblemAndTheUpdateVerbReplacesTheProfile()
	{
		// Arrange
		PortStateProfile replacement = ProfileOf() with { EmptyReplyIsNotFound = true };
		ServiceCollection added = new();
		_ = added.AddNetTiller().ConfigureDrivers(drivers => drivers.AddVyosDriver().AddPortStateProfile(KEY, replacement));
		ServiceCollection updated = new();
		_ = updated.AddNetTiller().ConfigureDrivers(drivers => drivers.AddVyosDriver().UpdatePortStateProfile(KEY, replacement));
		using ServiceProvider addedProvider = added.BuildServiceProvider();
		using ServiceProvider updatedProvider = updated.BuildServiceProvider();
		FeatureCatalog addedCatalog = addedProvider.GetRequiredService<FeatureCatalog>();
		FeatureCatalog updatedCatalog = updatedProvider.GetRequiredService<FeatureCatalog>();

		// Act
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => addedProvider.GetRequiredService<IOptions<NetTillerOptions>>().Value);
		_ = updatedProvider.GetRequiredService<IOptions<NetTillerOptions>>().Value;

		// Assert
		FeatureFinding problem = new(FeatureSeams.PLATFORM_DATA, "extension.vyos.port-state", null, FeatureSeverity.Problem, HELD_TEXT, PROFILES_OWNER);
		Assert.Equal([problem], addedCatalog.Findings);
		Assert.Equal([problem], addedCatalog.OpenProblems);
		Assert.Equal(["NetTiller feature problem on the seam 'platform-data' (key 'extension.vyos.port-state'): " + HELD_TEXT], failure.Failures);
		Assert.All(_threeKeys, key => Assert.False(addedProvider.GetRequiredService<DeviceDriverRegistry>().GetPortStateProfile(key)!.Profile.EmptyReplyIsNotFound));
		Assert.Empty(updatedCatalog.Findings);
		Assert.Empty(updatedCatalog.OpenProblems);
		Assert.All(_threeKeys, key => Assert.True(updatedProvider.GetRequiredService<DeviceDriverRegistry>().GetPortStateProfile(key)!.Profile.EmptyReplyIsNotFound));
	}

	/// <summary>
	/// Verifies, as observed, what a port-state profile added for the platform of a host that did not add the driver does: the feature log records the add and no problem, the options of the container refuse to start with the fixed message of the registry that no driver is
	/// registered under the platform, and the registry holds no profile for the key.
	/// </summary>
	[Fact]
	public void AddPortStateProfile_ForThePlatformWithoutTheDriver_IsRefusedWhenTheOptionsStart()
	{
		// Arrange
		PortStateProfile profile = ProfileOf();
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureDrivers(drivers => drivers.AddPortStateProfile(KEY, profile));
		using ServiceProvider provider = services.BuildServiceProvider();
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();

		// Act
		OptionsValidationException? failure = Record.Exception(() => provider.GetRequiredService<IOptions<NetTillerOptions>>().Value) as OptionsValidationException;

		// Assert
		Assert.NotNull(failure);
		Assert.Equal(["The extension 'port-state' is attached to the platform 'vyos', which no driver of the registry is registered under."], failure.Failures);
		Assert.Empty(catalog.Findings);
		Assert.Empty(catalog.OpenProblems);
		Assert.Contains(catalog.History, static record => record.Seam == FeatureSeams.PLATFORM_DATA && record.Key == "extension.vyos.port-state" && record.Action == FeatureAction.Added && record.Owner == PROFILES_OWNER);
		Assert.Null(provider.GetRequiredService<DeviceDriverRegistry>().GetPortStateProfile(KEY));
	}

	/// <summary>
	/// Verifies that every verb checks its argument first and names it.
	/// </summary>
	[Fact]
	public void TheVerbs_OnAMissingBuilder_ThrowAndNameTheBuilder()
	{
		// Act
		ArgumentNullException add = Assert.Throws<ArgumentNullException>(static () => VyosDriverExtensions.AddVyosDriver(null!));
		ArgumentNullException remove = Assert.Throws<ArgumentNullException>(static () => VyosDriverExtensions.RemoveVyosDriver(null!));

		// Assert
		Assert.Equal("drivers", add.ParamName);
		Assert.Equal("drivers", remove.ParamName);
	}

	/// <summary>
	/// Verifies that each verb returns the builder it was given, so the calls chain.
	/// </summary>
	[Fact]
	public void TheVerbs_Return_TheBuilderTheyWereGiven()
	{
		// Arrange
		ServiceCollection services = new();
		bool ran = false;
		_ = services.AddNetTiller().ConfigureDrivers(drivers =>
		{
			Assert.Same(drivers, drivers.AddVyosDriver());
			Assert.Same(drivers, drivers.RemoveVyosDriver());
			ran = true;
		});
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		_ = provider.GetRequiredService<DeviceDriverRegistry>();

		// Assert
		Assert.True(ran);
	}

	/// <summary>
	/// Verifies that the internal function that puts the switches in force checks its argument first and names it, and that it returns the scope it was given.
	/// </summary>
	[Fact]
	public void TheSwitchData_OnAMissingScope_ThrowsAndNamesTheScope()
	{
		// Act
		ArgumentNullException failure = Assert.Throws<ArgumentNullException>(static () => VyosConfigData.AddSwitches(null!));

		// Assert
		Assert.Equal("rules", failure.ParamName);
	}

	/// <summary>
	/// Verifies the aliases that the switches are made for with literals: exactly the two aliases of the platform, in the order they are switched.
	/// </summary>
	[Fact]
	public void TheSwitchData_NamesTheTwoAliasesOfThePlatform()
	{
		// Assert
		Assert.Equal(["vyatta_vyos", "brocade_vyos"], VyosConfigData.EveryFamilyAliases);
		Assert.Equal(["vyatta_vyos", "brocade_vyos"], VyosPlatform.Descriptor.Aliases);
	}

	private static bool IsAliasSwitch(FeatureRecord record) =>
		record.Seam == FeatureSeams.CONFIG_RULE && record.Key.StartsWith("family-name.", StringComparison.Ordinal);

	private static PortStateProfile ProfileOf()
	{
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureDrivers(static drivers => drivers.AddVyosDriver());
		using ServiceProvider provider = services.BuildServiceProvider();
		DeviceDriverRegistry registry = provider.GetRequiredService<DeviceDriverRegistry>();
		Assert.True(registry.TryGetPlatform(KEY, out PlatformDescriptor? platform));
		Assert.True(platform.TryGetExtension("port-state", out PortStateProfile? profile));
		return profile;
	}

	private static HostView Build(Action<IDriversBuilder>? configure, string? serviceKey = null)
	{
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTiller(configure: null, serviceKey: serviceKey);
		if (configure is not null)
		{
			_ = builder.ConfigureDrivers(configure);
		}

		using ServiceProvider provider = services.BuildServiceProvider();
		DeviceDriverRegistry registry = provider.GetRequiredService<DeviceDriverRegistry>();
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();
		string[] detectionHolders = [.. registry.DeviceTypes.Where(type => registry.TryGetPlatform(type, out PlatformDescriptor? described) && described.Detection.Any(static signature => string.Equals(signature.Pattern, GREETING_PATTERN, StringComparison.Ordinal))).Order(StringComparer.Ordinal)];
		Dictionary<string, KeyView> keys = [];
		Dictionary<string, bool> profiles = [];
		foreach (string type in _threeKeys)
		{
			bool has = registry.TryGetPlatform(type, out PlatformDescriptor? platform);
			DeviceDriver? driver = has ? registry.Resolve(type) : null;
			keys[type] = new KeyView(has, platform?.Name, driver?.GetType().Assembly.GetName().Name, driver?.GetType().Name);
			profiles[type] = has && platform!.Extensions.ContainsKey("port-state");
		}

		return new HostView(
			[.. registry.DeviceTypes.Order(StringComparer.Ordinal)],
			keys,
			profiles,
			[.. catalog.History],
			[.. catalog.Effective],
			[.. catalog.Findings],
			detectionHolders);
	}

	private sealed record KeyView(bool HasPlatform, string? PlatformName, string? DriverAssembly, string? DriverTypeName);

	private sealed record HostView(
		IReadOnlyList<string> DeviceTypes,
		IReadOnlyDictionary<string, KeyView> Keys,
		IReadOnlyDictionary<string, bool> PortStateProfiles,
		IReadOnlyList<FeatureRecord> History,
		IReadOnlyList<FeatureRecord> Effective,
		IReadOnlyList<FeatureFinding> Findings,
		IReadOnlyList<string> DetectionHolders)
	{
		public bool HasPortStateProfile(string key) => PortStateProfiles[key];
	}
}
