// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Cisco;

/// <summary>
/// Tests of the verbs of the Cisco package on the drivers scope: what a host holds without them, what the four add verbs put in the registry (the keys <c>cisco_ios</c> with its aliases <c>cisco_xe</c> and <c>cisco_ioswlc</c>, <c>cisco_xr</c>, <c>cisco_nxos</c> and
/// <c>cisco_asa</c>) and in the feature log (the driver, the file-transfer command set of IOS, the rules and the switches of the config family), what the four remove verbs take out again (each withdraws the rules of its own family and leaves the switches), how the
/// verbs that add and remove all four relate to the single verbs, and how the verbs treat a second call, a missing driver, a key that another owner holds and a missing argument.
/// </summary>
/// <remarks>
/// <para>
/// The model that the drivers scope keeps is internal to NetTiller.Core, so the tests read the result through public surfaces only: the driver registry that a host builds with <c>AddNetTiller</c>, and the feature catalog of its container. Every expected key, owner, group,
/// count and text is a literal written out here, so a change of one of them is a deliberate change of a test. The command set of the IOS file transfer is added through the public verb of NetTiller.Core, so the feature log names that package as its owner; the rules and the
/// switches of the config families are recorded under it for the same reason.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class CiscoVerbTests
{
	private const string IOS = "cisco_ios";

	private const string XE = "cisco_xe";

	private const string WLC = "cisco_ioswlc";

	private const string XR = "cisco_xr";

	private const string NXOS = "cisco_nxos";

	private const string ASA = "cisco_asa";

	private const string ASSEMBLY_NAME = "GoldBull.NetTiller.Drivers.Cisco";

	private const string GROUP_NAME = "Cisco";

	private const string HOST_OWNER = "Acme.Host";

	private const string CORE_OWNER = "GoldBull.NetTiller.Core";

	private const string PROFILES_OWNER = "GoldBull.NetTiller.Profiles";

	private const string COMMAND_SET_KEY = "command-set.cisco_ios";

	private const string KEY = "lab";

	// The fixed text of the problem that a second owner on one driver key gets, written out here so that a change of the wording is a deliberate change of this test.
	private const string ADDED_TEXT = "The item was added before by another package, so this call changed nothing. Add it from one package only.";

	// The fixed text of the problem that a driver whose platform name or alias is taken by another driver or alias gets.
	private const string NAME_TAKEN_TEXT = "A name of the driver is taken by another driver or by an alias, so the driver was not added.";

	// The fixed text of the problem that a profile added for a platform whose description holds one gets.
	private const string HELD_TEXT = "The description of the platform holds an entry under this key, so this call changed nothing. Update the extension to replace the entry.";

	// The fixed text of the information that the removal of the last driver that names a command set writes about the command set.
	private const string COMMAND_SET_WENT_TEXT = "The file-transfer command set was named only by a driver that was removed, so it was removed with it.";

	private static readonly string[] _allKeys = [IOS, XE, WLC, XR, NXOS, ASA];

	/// <summary>
	/// Verifies that a port-state profile added for the platform of a driver while the driver is registered is a start-up problem and changes nothing, because the description of the platform already holds a profile, and that the update verb of the profiles package replaces
	/// the profile without a problem: the one finding, unfiltered, is the problem with the fixed text under the owner of the profiles package for the key of the platform, the options of the container refuse to start with its text, and the profile read from the registry stays
	/// the one of the driver; with the update verb there is no finding and the read profile is the replacement. The four platforms are tried.
	/// </summary>
	/// <param name="key">The key of the platform.</param>
	[Theory]
	[InlineData("cisco_ios")]
	[InlineData("cisco_xr")]
	[InlineData("cisco_nxos")]
	[InlineData("cisco_asa")]
	public void AddPortStateProfile_ForThePlatformsOfTheDrivers_IsAStartupProblemAndTheUpdateVerbReplacesTheProfile(string key)
	{
		// Arrange
		PortStateProfile replacement = ProfileOf(key) with { EmptyReplyIsNotFound = true };
		ServiceCollection added = new();
		_ = added.AddNetTiller().ConfigureDrivers(drivers => drivers.AddCiscoDrivers().AddPortStateProfile(key, replacement));
		ServiceCollection updated = new();
		_ = updated.AddNetTiller().ConfigureDrivers(drivers => drivers.AddCiscoDrivers().UpdatePortStateProfile(key, replacement));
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
	/// Verifies that the port-state profile is part of the description of each platform and goes with the driver: a host that added the drivers reads the profile entry from each of the six keys, a host that did not add them has none, and a host that removed them again has
	/// none.
	/// </summary>
	[Fact]
	public void PortStateProfile_OfTheDrivers_IsOnTheDescriptionOfAHostThatAddedThemAndOnlyThere()
	{
		// Act
		HostView added = Build(static drivers => drivers.AddCiscoDrivers());
		HostView never = Build(null);
		HostView removed = Build(static drivers => drivers.AddCiscoDrivers().RemoveCiscoDrivers());

		// Assert
		Assert.All(_allKeys, key => Assert.True(added.HasPortStateProfile(key)));
		Assert.All(_allKeys, key => Assert.False(never.HasPortStateProfile(key)));
		Assert.All(_allKeys, key => Assert.False(removed.HasPortStateProfile(key)));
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
			Assert.Throws<ArgumentNullException>(static () => CiscoDriverExtensions.AddCiscoIosDriver(null!)).ParamName,
			Assert.Throws<ArgumentNullException>(static () => CiscoDriverExtensions.RemoveCiscoIosDriver(null!)).ParamName,
			Assert.Throws<ArgumentNullException>(static () => CiscoDriverExtensions.AddCiscoXrDriver(null!)).ParamName,
			Assert.Throws<ArgumentNullException>(static () => CiscoDriverExtensions.RemoveCiscoXrDriver(null!)).ParamName,
			Assert.Throws<ArgumentNullException>(static () => CiscoDriverExtensions.AddCiscoNxosDriver(null!)).ParamName,
			Assert.Throws<ArgumentNullException>(static () => CiscoDriverExtensions.RemoveCiscoNxosDriver(null!)).ParamName,
			Assert.Throws<ArgumentNullException>(static () => CiscoDriverExtensions.AddCiscoAsaDriver(null!)).ParamName,
			Assert.Throws<ArgumentNullException>(static () => CiscoDriverExtensions.RemoveCiscoAsaDriver(null!)).ParamName,
			Assert.Throws<ArgumentNullException>(static () => CiscoDriverExtensions.AddCiscoDrivers(null!)).ParamName,
			Assert.Throws<ArgumentNullException>(static () => CiscoDriverExtensions.RemoveCiscoDrivers(null!)).ParamName,
		];

		// Assert
		Assert.Equal(10, names.Length);
		Assert.All(names, static name => Assert.Equal("drivers", name));
	}

	private static IDriversBuilder AddByName(IDriversBuilder drivers, string verb) => verb switch
	{
		"AddCiscoIosDriver" => drivers.AddCiscoIosDriver(),
		"AddCiscoXrDriver" => drivers.AddCiscoXrDriver(),
		"AddCiscoNxosDriver" => drivers.AddCiscoNxosDriver(),
		"AddCiscoAsaDriver" => drivers.AddCiscoAsaDriver(),
		"AddCiscoDrivers" => drivers.AddCiscoDrivers(),
		_ => throw new ArgumentOutOfRangeException(nameof(verb), verb, "Unknown add verb."),
	};

	private static IDriversBuilder RemoveByName(IDriversBuilder drivers, string verb) => verb switch
	{
		"RemoveCiscoIosDriver" => drivers.RemoveCiscoIosDriver(),
		"RemoveCiscoXrDriver" => drivers.RemoveCiscoXrDriver(),
		"RemoveCiscoNxosDriver" => drivers.RemoveCiscoNxosDriver(),
		"RemoveCiscoAsaDriver" => drivers.RemoveCiscoAsaDriver(),
		"RemoveCiscoDrivers" => drivers.RemoveCiscoDrivers(),
		_ => throw new ArgumentOutOfRangeException(nameof(verb), verb, "Unknown remove verb."),
	};

	private static bool IsFamilyRule(FeatureRecord record) =>
		record.Seam == FeatureSeams.CONFIG_RULE && record.Key.StartsWith("family-volatile-line.", StringComparison.Ordinal);

	private static bool IsPrefixSwitch(FeatureRecord record) =>
		record.Seam == FeatureSeams.CONFIG_RULE && record.Key.StartsWith("family-prefix.", StringComparison.Ordinal);

	private static bool IsNameSwitch(FeatureRecord record) =>
		record.Seam == FeatureSeams.CONFIG_RULE && record.Key.StartsWith("family-name.", StringComparison.Ordinal);

	private static bool IsCommandSet(FeatureRecord record) =>
		record.Seam == FeatureSeams.PLATFORM_DATA && record.Key == COMMAND_SET_KEY;

	private static DriverDefinition ForeignDriver(string key) => key switch
	{
		IOS => new DriverDefinition("Edge", CiscoIosPlatform.Descriptor, static _ => new CiscoIosDriver()),
		XR => new DriverDefinition("Edge", CiscoXrPlatform.Descriptor, static _ => new CiscoXrDriver()),
		NXOS => new DriverDefinition("Edge", CiscoNxosPlatform.Descriptor, static _ => new CiscoNxosDriver()),
		ASA => new DriverDefinition("Edge", CiscoAsaPlatform.Descriptor, static _ => new CiscoAsaDriver()),
		_ => throw new ArgumentOutOfRangeException(nameof(key), key, "Unknown key."),
	};

	private static PortStateProfile ProfileOf(string key)
	{
		DeviceDriverRegistry registry = RegistryOf(static drivers => drivers.AddCiscoDrivers());
		Assert.True(registry.TryGetPlatform(key, out PlatformDescriptor? platform));
		Assert.True(platform.TryGetExtension("port-state", out PortStateProfile? profile));
		return profile;
	}

	private static DeviceDriverRegistry RegistryOf(Action<IDriversBuilder> configure)
	{
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureDrivers(configure);
		using ServiceProvider provider = services.BuildServiceProvider();
		return provider.GetRequiredService<DeviceDriverRegistry>();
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
		Dictionary<string, KeyView> keys = [];
		Dictionary<string, bool> profiles = [];
		foreach (string type in _allKeys)
		{
			keys[type] = KeyOf(registry, type);
			profiles[type] = registry.TryGetPlatform(type, out PlatformDescriptor? platform) && platform.Extensions.ContainsKey("port-state");
		}

		return new HostView(
			[.. registry.DeviceTypes.Order(StringComparer.Ordinal)],
			keys,
			profiles,
			registry.TryGetFileTransferCommandSet("cisco_ios", out _),
			[.. catalog.History],
			[.. catalog.Effective],
			[.. catalog.Findings]);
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
		IReadOnlyDictionary<string, KeyView> Keys,
		IReadOnlyDictionary<string, bool> PortStateProfiles,
		bool HasCommandSet,
		IReadOnlyList<FeatureRecord> History,
		IReadOnlyList<FeatureRecord> Effective,
		IReadOnlyList<FeatureFinding> Findings)
	{
		public IReadOnlyList<string> CiscoTypes => [.. DeviceTypes.Where(static type => type.StartsWith("cisco", StringComparison.Ordinal))];

		public KeyView Key(string key) => Keys[key];

		public bool HasPortStateProfile(string key) => PortStateProfiles[key];
	}
}
