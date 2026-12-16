// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Huawei;

/// <summary>
/// Tests of the verbs of the Huawei package on the drivers scope: what a host holds without them, what the three add verbs put in the registry (the keys <c>huawei</c> and its alias <c>huawei_vrp</c> for the driver of VRP, the key <c>huawei_vrpv8</c> for the driver of
/// VRPv8) and in the feature log, what the three remove verbs take out again, how the two configuration rules of the vendor come and go (every add verb puts them in force, the verbs that remove one driver leave them, only the verb that removes both withdraws them), and how
/// the verbs treat a second call, a missing driver, a key that another owner holds and a missing argument.
/// </summary>
/// <remarks>
/// <para>
/// The model that the drivers scope keeps is internal to NetTiller.Core, so the tests read the result through public surfaces only: the driver registry that a host builds with <c>AddNetTiller</c>, and the feature catalog of its container. Every expected key, owner,
/// group and text is a literal written out here, so a change of one of them is a deliberate change of a test.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class HuaweiVerbTests
{
	private const string VRP = "huawei";

	private const string ALIAS = "huawei_vrp";

	private const string VRPV8 = "huawei_vrpv8";

	private const string ASSEMBLY_NAME = "GoldBull.NetTiller.Drivers.Huawei";

	private const string GROUP_NAME = "Huawei";

	private const string HOST_OWNER = "Acme.Host";

	private const string CORE_OWNER = "GoldBull.NetTiller.Core";

	private const string PROFILES_OWNER = "GoldBull.NetTiller.Profiles";

	private const string FINGERPRINT_COMMAND = "display version";

	private const string KEY = "lab";

	// The fixed text of the problem that a second owner on one driver key gets, written out here so that a change of the wording is a deliberate change of this test.
	private const string ADDED_TEXT = "The item was added before by another package, so this call changed nothing. Add it from one package only.";

	// The fixed text of the problem that a driver whose platform name or alias is taken by another driver or alias gets.
	private const string NAME_TAKEN_TEXT = "A name of the driver is taken by another driver or by an alias, so the driver was not added.";

	// The fixed text of the problem that a profile added for a platform whose description holds one gets.
	private const string HELD_TEXT = "The description of the platform holds an entry under this key, so this call changed nothing. Update the extension to replace the entry.";

	/// <summary>
	/// Verifies that a host that calls no driver verb holds no Huawei platform under any of the three keys: the platforms come with the package of the drivers and with nothing else.
	/// </summary>
	[Fact]
	public void AddNetTiller_WithoutAnyDriverVerb_HoldsNoHuaweiPlatform()
	{
		// Act
		HostView plain = Build(null);

		// Assert
		Assert.DoesNotContain(VRP, plain.DeviceTypes);
		Assert.DoesNotContain(ALIAS, plain.DeviceTypes);
		Assert.DoesNotContain(VRPV8, plain.DeviceTypes);
		Assert.False(plain.Vrp.HasPlatform);
		Assert.False(plain.Alias.HasPlatform);
		Assert.False(plain.Vrpv8.HasPlatform);
		Assert.Contains("generic", plain.DeviceTypes);
	}

	/// <summary>
	/// Verifies that the add verb of VRP puts the driver of this package in the registry under both keys, the platform and its alias, and the driver of VRPv8 under neither: the type of the driver is defined in the assembly of this package, and the platform is the one
	/// the driver describes whichever key is asked for.
	/// </summary>
	[Fact]
	public void AddHuaweiDriver_OnAHost_ResolvesTheVrpDriverUnderBothKeysAndNotTheVrpv8Driver()
	{
		// Act
		HostView host = Build(static drivers => drivers.AddHuaweiDriver());

		// Assert
		Assert.Contains(VRP, host.DeviceTypes);
		Assert.Contains(ALIAS, host.DeviceTypes);
		Assert.Equal(new KeyView(true, "huawei", ASSEMBLY_NAME, "HuaweiDriver"), host.Vrp);
		Assert.Equal(new KeyView(true, "huawei", ASSEMBLY_NAME, "HuaweiDriver"), host.Alias);
		Assert.Equal(new KeyView(false, null, null, null), host.Vrpv8);
	}

	/// <summary>
	/// Verifies that the add verb of VRP adds exactly the two keys of the platform and its alias: the registry of a host that added the driver holds the keys of a host that did not and <c>huawei</c> and <c>huawei_vrp</c>, and no other.
	/// </summary>
	[Fact]
	public void AddHuaweiDriver_OnAHost_AddsExactlyTheTwoKeys()
	{
		// Arrange
		HostView plain = Build(null);

		// Act
		HostView host = Build(static drivers => drivers.AddHuaweiDriver());

		// Assert
		Assert.Equal(plain.DeviceTypes.Count + 2, host.DeviceTypes.Count);
		Assert.Equal([.. plain.DeviceTypes.Concat([ALIAS, VRP]).Order(StringComparer.Ordinal)], host.DeviceTypes);
		Assert.Equal(["huawei", "huawei_vrp"], host.DeviceTypes.Where(static type => type.StartsWith("huawei", StringComparison.Ordinal)));
	}

	/// <summary>
	/// Verifies that the add verb of VRPv8 puts the driver of this package in the registry under its one key, which has no alias, and the driver of VRP under neither of its keys.
	/// </summary>
	[Fact]
	public void AddHuaweiVrpv8Driver_OnAHost_ResolvesTheVrpv8DriverUnderItsOneKeyOnly()
	{
		// Arrange
		HostView plain = Build(null);

		// Act
		HostView host = Build(static drivers => drivers.AddHuaweiVrpv8Driver());

		// Assert
		Assert.Equal(new KeyView(true, "huawei_vrpv8", ASSEMBLY_NAME, "HuaweiVrpv8Driver"), host.Vrpv8);
		Assert.Equal(new KeyView(false, null, null, null), host.Vrp);
		Assert.Equal(new KeyView(false, null, null, null), host.Alias);
		Assert.Equal(plain.DeviceTypes.Count + 1, host.DeviceTypes.Count);
		Assert.Equal(["huawei_vrpv8"], host.DeviceTypes.Where(static type => type.StartsWith("huawei", StringComparison.Ordinal)));
	}

	/// <summary>
	/// Verifies that the verb that adds both drivers puts the driver of VRP under <c>huawei</c> and <c>huawei_vrp</c> and the driver of VRPv8 under <c>huawei_vrpv8</c>, three keys and no other, each resolving to the driver of its platform.
	/// </summary>
	[Fact]
	public void AddHuaweiDrivers_OnAHost_ResolvesEachDriverUnderItsKeys()
	{
		// Arrange
		HostView plain = Build(null);

		// Act
		HostView host = Build(static drivers => drivers.AddHuaweiDrivers());

		// Assert
		Assert.Equal(plain.DeviceTypes.Count + 3, host.DeviceTypes.Count);
		Assert.Equal(["huawei", "huawei_vrp", "huawei_vrpv8"], host.DeviceTypes.Where(static type => type.StartsWith("huawei", StringComparison.Ordinal)));
		Assert.Equal(new KeyView(true, "huawei", ASSEMBLY_NAME, "HuaweiDriver"), host.Vrp);
		Assert.Equal(new KeyView(true, "huawei", ASSEMBLY_NAME, "HuaweiDriver"), host.Alias);
		Assert.Equal(new KeyView(true, "huawei_vrpv8", ASSEMBLY_NAME, "HuaweiVrpv8Driver"), host.Vrpv8);
	}

	/// <summary>
	/// Verifies that each add verb records one Added entry on the driver seam per driver, under the key of the platform and the owner of this package, so the feature log tells which package supplied the driver; the alias gets no entry of its own and no finding is written.
	/// </summary>
	/// <param name="verb">The name of the verb, for the failure text.</param>
	/// <param name="keyList">The keys of the platforms that the verb adds, separated by commas.</param>
	[Theory]
	[InlineData("AddHuaweiDriver", "huawei")]
	[InlineData("AddHuaweiVrpv8Driver", "huawei_vrpv8")]
	[InlineData("AddHuaweiDrivers", "huawei,huawei_vrpv8")]
	public void TheAddVerbs_OnAHost_RecordTheAddUnderTheOwnerOfThePackage(string verb, string keyList)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(keyList);
		string[] keys = keyList.Split(',');

		// Act
		HostView host = Build(drivers => AddByName(drivers, verb));

		// Assert
		FeatureRecord[] added = [.. host.History.Where(static record => record.Seam == FeatureSeams.DRIVER && record.Action == FeatureAction.Added)];
		Assert.Equal(keys, added.Select(static record => record.Key));
		Assert.All(added, static record =>
		{
			Assert.Equal(ASSEMBLY_NAME, record.Owner);
			Assert.Equal(FeatureScope.Container, record.Scope);
		});
		Assert.Empty(host.Findings);
	}

	/// <summary>
	/// Verifies that every add verb puts the two configuration rules of the vendor in force, the verb of VRPv8 as well as the verb of VRP: the feature log of a host that called the verb holds two Added entries on the configuration-rule seam under the family-rule keys that the
	/// host without the driver does not hold, both are effective items, and the add writes no finding.
	/// </summary>
	/// <param name="verb">The name of the verb.</param>
	[Theory]
	[InlineData("AddHuaweiDriver")]
	[InlineData("AddHuaweiVrpv8Driver")]
	[InlineData("AddHuaweiDrivers")]
	public void TheAddVerbs_OnAHost_PutTheTwoFamilyRulesInForce(string verb)
	{
		// Arrange
		HostView plain = Build(null);

		// Act
		HostView host = Build(drivers => AddByName(drivers, verb));

		// Assert
		Assert.DoesNotContain(plain.History, IsFamilyRule);
		FeatureRecord[] added = [.. host.History.Where(static record => IsFamilyRule(record) && record.Action == FeatureAction.Added)];
		Assert.Equal(2, added.Length);
		Assert.Equal(2, added.Select(static record => record.Key).Distinct(StringComparer.Ordinal).Count());
		Assert.Equal(2, host.Effective.Count(IsFamilyRule));
		Assert.Empty(host.Findings);
	}

	/// <summary>
	/// Verifies that a second call of an add verb changes nothing and says nothing: the definition it adds is the same object every time and the rules are put in force once, so the registry and the feature log are those of one call, with one Added entry for each platform
	/// and one for each of the two rules.
	/// </summary>
	/// <param name="verb">The name of the verb.</param>
	[Theory]
	[InlineData("AddHuaweiDriver")]
	[InlineData("AddHuaweiVrpv8Driver")]
	[InlineData("AddHuaweiDrivers")]
	public void TheAddVerbs_CalledTwice_ChangeNothingTheSecondTimeAndWriteNoFinding(string verb)
	{
		// Arrange
		HostView once = Build(drivers => AddByName(drivers, verb));

		// Act
		HostView twice = Build(drivers => AddByName(AddByName(drivers, verb), verb));

		// Assert
		Assert.Equal(once.DeviceTypes, twice.DeviceTypes);
		Assert.Equal(once.History, twice.History);
		Assert.Equal(2, twice.History.Count(static record => IsFamilyRule(record) && record.Action == FeatureAction.Added));
		Assert.Empty(twice.Findings);
	}

	/// <summary>
	/// Verifies that the verb that adds both drivers is the two single verbs and nothing more: the feature log of the host that called it equals, entry for entry, the log of a host that called the single verbs one after the other, and the two rules are recorded once, not
	/// once per driver.
	/// </summary>
	[Fact]
	public void AddHuaweiDrivers_OnAHost_IsTheSingleAddsOneAfterTheOther()
	{
		// Act
		HostView both = Build(static drivers => drivers.AddHuaweiDrivers());
		HostView single = Build(static drivers => drivers.AddHuaweiDriver().AddHuaweiVrpv8Driver());

		// Assert
		Assert.Equal(single.DeviceTypes, both.DeviceTypes);
		Assert.Equal(single.History, both.History);
		Assert.Equal(single.Effective, both.Effective);
		Assert.Equal(2, both.History.Count(static record => IsFamilyRule(record) && record.Action == FeatureAction.Added));
		Assert.Equal(2, both.History.Count(static record => record.Seam == FeatureSeams.DRIVER && record.Action == FeatureAction.Added));
	}

	/// <summary>
	/// Verifies that the registry makes a new driver for every session: the driver keeps the state of its login dialogue, so two resolutions of a key give two objects of the driver of its platform, and one object is never shared, whichever key is asked for.
	/// </summary>
	/// <param name="key">The key.</param>
	/// <param name="typeName">The simple name of the driver type that the key resolves to.</param>
	[Theory]
	[InlineData("huawei", "HuaweiDriver")]
	[InlineData("huawei_vrp", "HuaweiDriver")]
	[InlineData("huawei_vrpv8", "HuaweiVrpv8Driver")]
	public void TheDrivers_OnAHost_AreMadeAnewForEveryResolution(string key, string typeName)
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureDrivers(static drivers => drivers.AddHuaweiDrivers());
		using ServiceProvider provider = services.BuildServiceProvider();
		DeviceDriverRegistry registry = provider.GetRequiredService<DeviceDriverRegistry>();

		// Act
		DeviceDriver first = registry.Resolve(key);
		DeviceDriver second = registry.Resolve(key);

		// Assert
		Assert.NotSame(first, second);
		Assert.Equal(typeName, first.GetType().Name);
		Assert.Equal(typeName, second.GetType().Name);
	}

	/// <summary>
	/// Verifies that a port-state profile added for the platform of a driver while the driver is registered is a start-up problem and changes nothing, because the description of the platform already holds a profile, and that the update verb of the profiles package replaces
	/// the profile without a problem: the one finding, unfiltered, is the problem with the fixed text under the owner of the profiles package for the key of the platform, the options of the container refuse to start with its text, and the profile read from the registry stays
	/// the one of the driver; with the update verb there is no finding and the read profile is the replacement. Both platforms are tried.
	/// </summary>
	/// <param name="key">The key of the platform.</param>
	[Theory]
	[InlineData("huawei")]
	[InlineData("huawei_vrpv8")]
	public void AddPortStateProfile_ForThePlatformsOfTheDrivers_IsAStartupProblemAndTheUpdateVerbReplacesTheProfile(string key)
	{
		// Arrange
		PortStateProfile replacement = ProfileOf(key) with { EmptyReplyIsNotFound = true };
		ServiceCollection added = new();
		_ = added.AddNetTiller().ConfigureDrivers(drivers => drivers.AddHuaweiDrivers().AddPortStateProfile(key, replacement));
		ServiceCollection updated = new();
		_ = updated.AddNetTiller().ConfigureDrivers(drivers => drivers.AddHuaweiDrivers().UpdatePortStateProfile(key, replacement));
		using ServiceProvider addedProvider = added.BuildServiceProvider();
		using ServiceProvider updatedProvider = updated.BuildServiceProvider();
		FeatureCatalog addedCatalog = addedProvider.GetRequiredService<FeatureCatalog>();
		FeatureCatalog updatedCatalog = updatedProvider.GetRequiredService<FeatureCatalog>();

		// Act
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => addedProvider.GetRequiredService<IOptions<NetTillerOptions>>().Value);
		_ = updatedProvider.GetRequiredService<IOptions<NetTillerOptions>>().Value;

		// Assert
		FeatureFinding problem = new(FeatureSeams.PLATFORM_DATA, $"extension.{key}.port-state", null, FeatureSeverity.Problem, HELD_TEXT, PROFILES_OWNER);
		Assert.Equal([problem], addedCatalog.Findings);
		Assert.Equal([problem], addedCatalog.OpenProblems);
		Assert.Equal([$"NetTiller feature problem on the seam 'platform-data' (key 'extension.{key}.port-state'): " + HELD_TEXT], failure.Failures);
		Assert.False(addedProvider.GetRequiredService<DeviceDriverRegistry>().GetPortStateProfile(key)!.Profile.EmptyReplyIsNotFound);
		Assert.Empty(updatedCatalog.Findings);
		Assert.Empty(updatedCatalog.OpenProblems);
		Assert.True(updatedProvider.GetRequiredService<DeviceDriverRegistry>().GetPortStateProfile(key)!.Profile.EmptyReplyIsNotFound);
	}

	/// <summary>
	/// Verifies that every verb checks its argument first and names it.
	/// </summary>
	[Fact]
	public void TheVerbs_OnANullBuilder_ThrowAndNameTheBuilder()
	{
		// Act
		string?[] names =
		[
			Assert.Throws<ArgumentNullException>(static () => HuaweiDriverExtensions.AddHuaweiDriver(null!)).ParamName,
			Assert.Throws<ArgumentNullException>(static () => HuaweiDriverExtensions.RemoveHuaweiDriver(null!)).ParamName,
			Assert.Throws<ArgumentNullException>(static () => HuaweiDriverExtensions.AddHuaweiVrpv8Driver(null!)).ParamName,
			Assert.Throws<ArgumentNullException>(static () => HuaweiDriverExtensions.RemoveHuaweiVrpv8Driver(null!)).ParamName,
			Assert.Throws<ArgumentNullException>(static () => HuaweiDriverExtensions.AddHuaweiDrivers(null!)).ParamName,
			Assert.Throws<ArgumentNullException>(static () => HuaweiDriverExtensions.RemoveHuaweiDrivers(null!)).ParamName,
		];

		// Assert
		Assert.Equal(6, names.Length);
		Assert.All(names, static name => Assert.Equal("drivers", name));
	}

	private static IDriversBuilder AddByName(IDriversBuilder drivers, string verb) => verb switch
	{
		"AddHuaweiDriver" => drivers.AddHuaweiDriver(),
		"AddHuaweiVrpv8Driver" => drivers.AddHuaweiVrpv8Driver(),
		"AddHuaweiDrivers" => drivers.AddHuaweiDrivers(),
		_ => throw new ArgumentOutOfRangeException(nameof(verb), verb, "Unknown add verb."),
	};

	private static IDriversBuilder RemoveByName(IDriversBuilder drivers, string verb) => verb switch
	{
		"RemoveHuaweiDriver" => drivers.RemoveHuaweiDriver(),
		"RemoveHuaweiVrpv8Driver" => drivers.RemoveHuaweiVrpv8Driver(),
		"RemoveHuaweiDrivers" => drivers.RemoveHuaweiDrivers(),
		_ => throw new ArgumentOutOfRangeException(nameof(verb), verb, "Unknown remove verb."),
	};

	private static bool IsFamilyRule(FeatureRecord record) =>
		record.Seam == FeatureSeams.CONFIG_RULE && record.Key.StartsWith("family-volatile-line.", StringComparison.Ordinal);

	private static KeyView KeyOf(HostView host, string key) => key switch
	{
		VRP => host.Vrp,
		ALIAS => host.Alias,
		VRPV8 => host.Vrpv8,
		_ => throw new ArgumentOutOfRangeException(nameof(key), key, "Unknown key."),
	};

	private static PortStateProfile ProfileOf(string key)
	{
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureDrivers(static drivers => drivers.AddHuaweiDrivers());
		using ServiceProvider provider = services.BuildServiceProvider();
		DeviceDriverRegistry registry = provider.GetRequiredService<DeviceDriverRegistry>();
		Assert.True(registry.TryGetPlatform(key, out PlatformDescriptor? platform));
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
		string[] detectionHolders = [.. registry.DeviceTypes.Where(type => registry.TryGetPlatform(type, out PlatformDescriptor? described) && described.Detection.Any(static signature => string.Equals(signature.Command, FINGERPRINT_COMMAND, StringComparison.Ordinal))).Order(StringComparer.Ordinal)];
		Dictionary<string, bool> profiles = [];
		foreach (string type in (string[])[VRP, ALIAS, VRPV8])
		{
			profiles[type] = registry.TryGetPlatform(type, out PlatformDescriptor? platform) && platform.Extensions.ContainsKey("port-state");
		}

		return new HostView(
			[.. registry.DeviceTypes.Order(StringComparer.Ordinal)],
			KeyOf(registry, VRP),
			KeyOf(registry, ALIAS),
			KeyOf(registry, VRPV8),
			profiles,
			[.. catalog.History],
			[.. catalog.Effective],
			[.. catalog.Findings],
			detectionHolders);
	}

	private static KeyView KeyOf(DeviceDriverRegistry registry, string deviceType)
	{
		bool has = registry.TryGetPlatform(deviceType, out PlatformDescriptor? platform);
		DeviceDriver? driver = has ? registry.Resolve(deviceType) : null;
		return new KeyView(has, platform?.Name, driver?.GetType().Assembly.GetName().Name, driver?.GetType().Name);
	}

	private sealed record KeyView(bool HasPlatform, string? PlatformName, string? DriverAssembly, string? DriverTypeName);

	private sealed record HostView(
		IReadOnlyList<string> DeviceTypes,
		KeyView Vrp,
		KeyView Alias,
		KeyView Vrpv8,
		IReadOnlyDictionary<string, bool> PortStateProfiles,
		IReadOnlyList<FeatureRecord> History,
		IReadOnlyList<FeatureRecord> Effective,
		IReadOnlyList<FeatureFinding> Findings,
		IReadOnlyList<string> DetectionHolders)
	{
		public bool HasPortStateProfile(string key) => PortStateProfiles[key];
	}
}
