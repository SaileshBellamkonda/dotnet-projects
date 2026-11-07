// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Hosting;

namespace GoldBull.NetTiller.Governance.DenyLists;

/// <summary>
/// Tests of what the verbs do to the lists of the drivers of a container: the lists they attach (to the platforms a driver answers to, and to no other, without a problem), the records and findings they write, the call order, the lists of the same
/// device type that disagree, the cascade of a driver that is removed, the removal and the update of the list of one device type, the checks of the arguments, and what a host that attaches an extension of its own to a platform that has no driver still hears.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DenyListsListVerbTests
{
	private const string PACKAGE = "GoldBull.NetTiller.Governance.DenyLists";

	private const string CORE = "GoldBull.NetTiller.Core";

	private const string KEY = "dangerous-commands";

	private const string EXTENSION_WENT = "The platform extension was attached to a driver that was removed, so it was removed with it.";

	private static readonly string[] _listed =
	[
		"arista_eos",
		"cisco_asa",
		"cisco_ios",
		"cisco_nxos",
		"cisco_xr",
		"fortinet",
		"huawei",
		"huawei_vrpv8",
		"juniper_junos",
		"linux",
		"mikrotik_routeros",
		"nokia_srl",
		"paloalto_panos",
		"vyos",
	];

	private static readonly PlatformDescriptor _acme = new() { Name = "acme_os", Aliases = ["acme_old"] };

	private static readonly DangerousCommandList _custom = new() { Commands = ["acme wipe", "acme halt"] };

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static ServiceCollection Services(Action<IDriversBuilder> configure, string? domain = null)
	{
		ServiceCollection services = new();
		_ = services.AddNetTiller(serviceKey: domain).ConfigureDrivers(drivers =>
		{
			_ = drivers.AddEveryDriver();
			configure(drivers);
		});
		return services;
	}

	private static DeviceDriverRegistry RegistryOf(IServiceCollection services)
	{
		using ServiceProvider provider = services.BuildServiceProvider();
		return provider.GetRequiredService<DeviceDriverRegistry>();
	}

	private static FeatureCatalog CatalogOf(IServiceCollection services)
	{
		using ServiceProvider provider = services.BuildServiceProvider();
		return provider.GetRequiredService<FeatureCatalog>();
	}

	private static DangerousCommandList? ListOf(DeviceDriverRegistry registry, string deviceType) =>
		registry.TryGetPlatform(deviceType, out PlatformDescriptor? platform) && platform.TryGetExtension(KEY, out DangerousCommandList? list) ? list : null;

	private static string ListKey(string platform) => $"extension.{platform}.{KEY}";

	private static string[] PlatformsWithAList(DeviceDriverRegistry registry) =>
		[
			.. registry.DeviceTypes
				.Select(key => registry.TryGetPlatform(key, out PlatformDescriptor? platform) && platform.Extensions.ContainsKey(KEY) ? platform.Name : null)
				.OfType<string>()
				.Distinct(StringComparer.Ordinal)
				.Order(StringComparer.Ordinal),
		];

	private static void Acme(IDriversBuilder drivers) => _ = drivers.AddDriver(_acme, static () => new DescriptorDriver(_acme));

	private static string[] OthersThan(string platform) =>
		[.. AllDrivers.Registry.DeviceTypes.Select(static key => AllDrivers.Registry.TryGetPlatform(key, out PlatformDescriptor? description) ? description.Name : string.Empty).Distinct(StringComparer.Ordinal).Where(name => name != platform && name != "generic")];

	private static void KeepLinuxOnly(IDriversBuilder drivers, bool listsFirst)
	{
		_ = drivers.AddEveryDriver();
		if (listsFirst)
		{
			_ = drivers.AddDangerousCommandLists();
		}

		foreach (string platform in OthersThan("linux"))
		{
			_ = drivers.RemoveDriver(platform);
		}

		if (!listsFirst)
		{
			_ = drivers.AddDangerousCommandLists();
		}
	}

	private static NetTillerOptions OptionsOf(IServiceCollection services)
	{
		using ServiceProvider provider = services.BuildServiceProvider();
		return provider.GetRequiredService<IOptions<NetTillerOptions>>().Value;
	}

	#region The lists of the library

	/// <summary>
	/// Verifies that adding the lists attaches the list of the library to each of the 14 platforms that has one, and to no other: the generic platform has none, and an alias answers with the list of its platform.
	/// </summary>
	[Fact]
	public void AddDangerousCommandLists_AttachesTheLibraryListToEachPlatformThatHasOne()
	{
		// Arrange
		ServiceCollection services = Services(static drivers => drivers.AddDangerousCommandLists());

		// Act
		DeviceDriverRegistry registry = RegistryOf(services);

		// Assert
		Assert.Equal(_listed, PlatformsWithAList(registry));
		Assert.Null(ListOf(registry, "generic"));
		Assert.Equal(ListOf(registry, "cisco_ios"), ListOf(registry, "cisco_xe"));
		Assert.Equal(ListOf(registry, "cisco_ios"), ListOf(registry, "cisco_ioswlc"));
		Assert.Equal(["reload", "write erase", "erase startup-config", "erase nvram:", "erase flash:", "format", "delete /force"], ListOf(registry, "cisco_ios")!.Commands);
		Assert.True(ListOf(registry, "juniper")!.Denies("request system zeroize"));
		Assert.Empty(registry.VerifyExtensions());
		Assert.Null(Record.Exception(() => OptionsOf(services)));
	}

	/// <summary>
	/// Verifies that adding the lists records one addition for each list, under the key of the extension of its platform, for the whole container, with the full name of the assembly of the package as owner, and that nothing is a finding.
	/// </summary>
	[Fact]
	public void AddDangerousCommandLists_RecordsOneAdditionForEachListWithoutAFinding()
	{
		// Arrange
		ServiceCollection services = Services(static drivers => drivers.AddDangerousCommandLists());

		// Act
		FeatureCatalog catalog = CatalogOf(services);
		FeatureRecord[] records = [.. catalog.History.Where(static record => record.Owner == PACKAGE)];

		// Assert
		Assert.Equal([.. _listed.Select(ListKey)], [.. records.Select(static record => record.Key).Order(StringComparer.Ordinal)]);
		Assert.All(records, static record =>
		{
			Assert.Equal(FeatureSeams.PLATFORM_DATA, record.Seam);
			Assert.Equal(FeatureAction.Added, record.Action);
			Assert.Equal(FeatureScope.Container, record.Scope);
			Assert.Equal(typeof(DenyListsOptions).Assembly.GetName().Name, record.Owner);
		});
		Assert.Empty(catalog.Findings);
	}

	/// <summary>
	/// Verifies that a second call changes nothing: no record, no finding, and one policy, one validator and one binding of the options however often the lists are added.
	/// </summary>
	[Fact]
	public void AddDangerousCommandLists_CalledTwice_ChangesNothingTheSecondTime()
	{
		// Arrange
		ServiceCollection once = Services(static drivers => drivers.AddDangerousCommandLists());
		ServiceCollection twice = Services(static drivers => drivers.AddDangerousCommandLists().AddDangerousCommandLists());

		// Act
		FeatureCatalog catalog = CatalogOf(twice);

		// Assert
		Assert.Equal(CatalogOf(once).History.Count, catalog.History.Count);
		Assert.Empty(catalog.Findings);
		Assert.Equal(once.Count, twice.Count);
		Assert.Equal(1, twice.Count(static descriptor => descriptor.ServiceType == typeof(ICommandPolicy)));
		Assert.Equal(1, twice.Count(static descriptor => descriptor.ServiceType == typeof(IConfigureOptions<DenyListsOptions>)));
	}

	/// <summary>
	/// Verifies that a call from a keyed builder is information that the lists apply to every credential domain, once for each list, and never a problem, and that the lists are attached all the same.
	/// </summary>
	[Fact]
	public void AddDangerousCommandLists_FromAKeyedBuilder_SaysItAppliesToEveryDomainForEachList()
	{
		// Arrange
		ServiceCollection services = Services(static drivers => drivers.AddDangerousCommandLists(), domain: "lab");

		// Act
		FeatureCatalog catalog = CatalogOf(services);

		// Assert
		FeatureFinding[] own = [.. catalog.Findings.Where(static finding => finding.Owner == PACKAGE)];
		Assert.Equal([.. _listed.Select(ListKey)], [.. own.Select(static finding => finding.Key).Order(StringComparer.Ordinal)]);
		Assert.All(own, static finding =>
		{
			Assert.Equal(FeatureSeverity.Information, finding.Severity);
			Assert.Equal(PACKAGE, finding.Owner);
			Assert.Contains("applies to every credential domain", finding.Text, StringComparison.Ordinal);
		});
		Assert.Equal(_listed, PlatformsWithAList(RegistryOf(services)));
	}

	#endregion

	#region Call order

	/// <summary>
	/// Verifies that a list added for a device type before the driver of the device type is added is attached to the driver, with no problem, whether the call names the platform or one of its aliases.
	/// </summary>
	/// <param name="deviceType">The device type of the call.</param>
	[Theory]
	[InlineData("acme_os")]
	[InlineData("acme_old")]
	public void AddDangerousCommandLists_BeforeTheDriverIsAdded_AttachesToTheDriver(string deviceType)
	{
		// Arrange
		ServiceCollection services = Services(drivers =>
		{
			_ = drivers.AddDangerousCommandLists(deviceType, _custom);
			Acme(drivers);
		});

		// Act
		DeviceDriverRegistry registry = RegistryOf(services);

		// Assert
		Assert.Equal(_custom, ListOf(registry, "acme_os"));
		Assert.Equal(_custom, ListOf(registry, "acme_old"));
		Assert.Empty(registry.VerifyExtensions());
		Assert.Empty(CatalogOf(services).Findings);
	}

	/// <summary>
	/// Verifies that a list added for a device type after the driver of the device type is added is attached to the driver.
	/// </summary>
	[Fact]
	public void AddDangerousCommandLists_AfterTheDriverIsAdded_AttachesToTheDriver()
	{
		// Arrange
		ServiceCollection services = Services(static drivers =>
		{
			Acme(drivers);
			_ = drivers.AddDangerousCommandLists("acme_os", _custom);
		});

		// Act
		DeviceDriverRegistry registry = RegistryOf(services);

		// Assert
		Assert.Equal(_custom, ListOf(registry, "acme_os"));
		Assert.Empty(registry.VerifyExtensions());
	}

	/// <summary>
	/// Verifies that a second call that adds a list for a device type attaches it, after the call that adds the lists of the library has been made, and before it too: the first call does not stand in for the next one.
	/// </summary>
	/// <param name="libraryFirst">Whether the call that adds the lists of the library comes first.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void AddDangerousCommandLists_WithNewEntriesInASecondCall_AttachesThem(bool libraryFirst)
	{
		// Arrange
		ServiceCollection both = Services(drivers =>
		{
			Acme(drivers);
			if (libraryFirst)
			{
				_ = drivers.AddDangerousCommandLists().AddDangerousCommandLists("acme_os", _custom);
			}
			else
			{
				_ = drivers.AddDangerousCommandLists("acme_os", _custom).AddDangerousCommandLists();
			}
		});

		// Act
		DeviceDriverRegistry registry = RegistryOf(both);

		// Assert
		Assert.Equal([.. _listed.Append("acme_os").Order(StringComparer.Ordinal)], PlatformsWithAList(registry));
		Assert.Equal(_custom, ListOf(registry, "acme_os"));
		Assert.Equal(1, both.Count(static descriptor => descriptor.ServiceType == typeof(ICommandPolicy)));
		Assert.Empty(registry.VerifyExtensions());
	}

	/// <summary>
	/// Verifies that a host that holds the drivers of Linux only can add the lists of the library, which hold lists for the other vendors, without a start-up problem, whichever comes first, the removal of the other drivers or the call that adds the lists: the
	/// lists of the platforms that are not there are skipped (or go with their driver, as information), and the list of Linux is attached.
	/// </summary>
	/// <param name="listsFirst">Whether the call that adds the lists comes before the removal of the other drivers.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task AddDangerousCommandLists_ForAHostWithLinuxOnly_IsNoStartUpProblemWhateverTheOrder(bool listsFirst)
	{
		// Arrange
		using IHost host = Host.CreateDefaultBuilder()
			.ConfigureServices((_, services) => services.AddNetTiller("NetTiller", validateOptionsOnStart: true).ConfigureDrivers(drivers => KeepLinuxOnly(drivers, listsFirst)))
			.Build();

		// Act
		await host.StartAsync(Ct);
		DeviceDriverRegistry registry = host.Services.GetRequiredService<DeviceDriverRegistry>();
		FeatureCatalog catalog = host.Services.GetRequiredService<FeatureCatalog>();
		await host.StopAsync(Ct);

		// Assert
		Assert.Equal(["linux"], PlatformsWithAList(registry));
		Assert.Empty(registry.VerifyExtensions());
		Assert.Empty(catalog.OpenProblems);
		Assert.False(registry.IsSupported("cisco_ios"));
		Assert.All(catalog.Findings, static finding => Assert.Equal(FeatureSeverity.Information, finding.Severity));
	}

	#endregion

	#region The cascade of a driver that is removed

	/// <summary>
	/// Verifies that removing a driver takes out its list, reports it as information that names this package as the owner with the fixed text of the core, records the removal, leaves the lists of the other drivers and does not fail the validation at start.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task RemoveDriver_OfAPlatformThatHasAList_RemovesTheListAndReportsInformationNamingThePackage()
	{
		// Arrange
		using IHost host = Host.CreateDefaultBuilder()
			.ConfigureServices(static (_, services) => services
				.AddNetTiller("NetTiller", validateOptionsOnStart: true)
				.ConfigureDrivers(static drivers => drivers.AddEveryDriver().AddDangerousCommandLists().RemoveDriver("cisco_ios")))
			.Build();

		// Act
		await host.StartAsync(Ct);
		DeviceDriverRegistry registry = host.Services.GetRequiredService<DeviceDriverRegistry>();
		FeatureCatalog catalog = host.Services.GetRequiredService<FeatureCatalog>();
		await host.StopAsync(Ct);

		// Assert
		Assert.False(registry.IsSupported("cisco_ios"));
		Assert.False(registry.IsSupported("cisco_xe"));
		Assert.Equal(_listed.Where(static name => name != "cisco_ios"), PlatformsWithAList(registry));
		FeatureFinding finding = Assert.Single(catalog.Findings);
		Assert.Equal(new FeatureFinding(FeatureSeams.PLATFORM_DATA, ListKey("cisco_ios"), null, FeatureSeverity.Information, EXTENSION_WENT, PACKAGE), finding);
		Assert.Contains(new FeatureRecord(FeatureSeams.PLATFORM_DATA, ListKey("cisco_ios"), FeatureAction.Removed, FeatureScope.Container, null, CORE), catalog.History);
		Assert.Empty(catalog.OpenProblems);
	}

	/// <summary>
	/// Verifies that a driver that is added again after its removal has no list until a call adds it again, and that adding the lists again gives it one: the cascade is the cascade of every extension of a platform.
	/// </summary>
	[Fact]
	public void RemoveDriver_ThenAddedAgain_HasNoListUntilTheListsAreAddedAgain()
	{
		// Arrange
		ServiceCollection without = Services(static drivers =>
		{
			Acme(drivers);
			_ = drivers.AddDangerousCommandLists("acme_os", _custom).RemoveDriver("acme_os");
			Acme(drivers);
		});
		ServiceCollection with = Services(static drivers =>
		{
			Acme(drivers);
			_ = drivers.AddDangerousCommandLists("acme_os", _custom).RemoveDriver("acme_os");
			Acme(drivers);
			_ = drivers.AddDangerousCommandLists("acme_os", _custom);
		});

		// Act
		DeviceDriverRegistry absent = RegistryOf(without);
		DeviceDriverRegistry present = RegistryOf(with);

		// Assert
		Assert.True(absent.IsSupported("acme_os"));
		Assert.Null(ListOf(absent, "acme_os"));
		Assert.Equal(_custom, ListOf(present, "acme_os"));
	}

	#endregion

	#region Removing and updating a list

	/// <summary>
	/// Verifies that removing the list of one device type removes that list, records the removal for this package as the actor and leaves the driver, the other lists and the validation of the options as they were.
	/// </summary>
	[Fact]
	public void RemoveDangerousCommandLists_OfAListThatIsThere_RemovesItAndLeavesTheDriver()
	{
		// Arrange
		ServiceCollection services = Services(static drivers => drivers.AddDangerousCommandLists().RemoveDangerousCommandLists("cisco_ios"));

		// Act
		DeviceDriverRegistry registry = RegistryOf(services);
		FeatureCatalog catalog = CatalogOf(services);

		// Assert
		Assert.True(registry.IsSupported("cisco_ios"));
		Assert.Null(ListOf(registry, "cisco_ios"));
		Assert.Null(ListOf(registry, "cisco_xe"));
		Assert.Equal(_listed.Where(static name => name != "cisco_ios"), PlatformsWithAList(registry));
		Assert.Contains(new FeatureRecord(FeatureSeams.PLATFORM_DATA, ListKey("cisco_ios"), FeatureAction.Removed, FeatureScope.Container, null, PACKAGE), catalog.History);
		Assert.Empty(catalog.Findings);
		Assert.Null(Record.Exception(() => OptionsOf(services)));
	}

	/// <summary>
	/// Verifies that removing the list of a device type that has none is information that there was nothing to remove, never a problem, and records nothing, whether the platform is there or not.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	[Theory]
	[InlineData("cisco_ios")]
	[InlineData("generic")]
	[InlineData("acme_os")]
	public void RemoveDangerousCommandLists_OfAnAbsentList_IsInformationAndRecordsNothing(string deviceType)
	{
		// Arrange
		ServiceCollection services = Services(drivers => drivers.RemoveDangerousCommandLists(deviceType));

		// Act
		FeatureCatalog catalog = CatalogOf(services);

		// Assert
		FeatureFinding finding = Assert.Single(catalog.Findings);
		Assert.Equal(FeatureSeverity.Information, finding.Severity);
		Assert.Equal(PACKAGE, finding.Owner);
		Assert.Equal(ListKey(deviceType), finding.Key);
		Assert.Contains("nothing to remove", finding.Text, StringComparison.Ordinal);
		Assert.Empty(catalog.OpenProblems);
		Assert.DoesNotContain(catalog.History, static record => record.Key.EndsWith(KEY, StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that the removal of a list that was added for a device type that has no driver removes it, records the removal, and leaves a driver that is added afterwards with no list.
	/// </summary>
	[Fact]
	public void RemoveDangerousCommandLists_OfAListHeldForAnAbsentDriver_RemovesItBeforeTheDriverComes()
	{
		// Arrange
		ServiceCollection services = Services(static drivers =>
		{
			_ = drivers.AddDangerousCommandLists("acme_os", _custom).RemoveDangerousCommandLists("acme_os");
			Acme(drivers);
		});

		// Act
		DeviceDriverRegistry registry = RegistryOf(services);
		FeatureCatalog catalog = CatalogOf(services);

		// Assert
		Assert.Null(ListOf(registry, "acme_os"));
		Assert.Equal([FeatureAction.Added, FeatureAction.Removed], catalog.History.Where(static record => record.Key == ListKey("acme_os")).Select(static record => record.Action));
		Assert.Empty(catalog.Findings);
	}

	/// <summary>
	/// Verifies how the removal reads the device type: the letter case and the white space around it do not matter, an alias stands for its platform, and a name with a protocol suffix is no key, so it removes nothing and is information, and the list of the platform stays.
	/// </summary>
	/// <param name="deviceType">The device type as the call spells it.</param>
	/// <param name="removed">Whether the list of <c>cisco_ios</c> is gone afterwards.</param>
	[Theory]
	[InlineData("cisco_ios", true)]
	[InlineData(" Cisco_IOS\t", true)]
	[InlineData("cisco_xe", true)]
	[InlineData("cisco_ioswlc", true)]
	[InlineData("cisco_ios_ssh", false)]
	[InlineData("cisco_ios_telnet", false)]
	public void RemoveDangerousCommandLists_ReadsTheDeviceTypeAsTheDriversScopeReadsAPlatform(string deviceType, bool removed)
	{
		// Arrange
		ServiceCollection services = Services(drivers => drivers.AddDangerousCommandLists().RemoveDangerousCommandLists(deviceType));

		// Act
		DeviceDriverRegistry registry = RegistryOf(services);
		FeatureCatalog catalog = CatalogOf(services);

		// Assert
		Assert.Equal(removed, ListOf(registry, "cisco_ios") is null);
		Assert.Equal(removed ? 0 : 1, catalog.Findings.Count);
		Assert.Empty(catalog.OpenProblems);
	}

	/// <summary>
	/// Verifies that the removal also takes a list that the description of the platform holds or another package attached, and records this package as the actor.
	/// </summary>
	[Fact]
	public void RemoveDangerousCommandLists_OfAListAnotherPackageAttached_RemovesItAndNamesThisPackageAsTheActor()
	{
		// Arrange
		ServiceCollection services = Services(static drivers =>
		{
			_ = drivers.AddPlatformExtension("cisco_ios", _custom);
			_ = drivers.RemoveDangerousCommandLists("cisco_ios");
		});

		// Act
		DeviceDriverRegistry registry = RegistryOf(services);
		FeatureCatalog catalog = CatalogOf(services);

		// Assert
		Assert.Null(ListOf(registry, "cisco_ios"));
		Assert.Equal([(FeatureAction.Added, CORE), (FeatureAction.Removed, PACKAGE)], catalog.History.Where(static record => record.Key == ListKey("cisco_ios")).Select(static record => (record.Action, record.Owner)));
		Assert.Empty(catalog.Findings);
	}

	/// <summary>
	/// Verifies that updating the list of a device type replaces the list that is held, the library list included, keeps the owner and settles no finding, and that the registry answers the new list.
	/// </summary>
	[Fact]
	public void UpdateDangerousCommandLists_OfAListThatIsThere_ReplacesIt()
	{
		// Arrange
		DangerousCommandList replacement = new() { Commands = ["reload", "show tech-support"] };
		ServiceCollection services = Services(drivers => drivers.AddDangerousCommandLists().UpdateDangerousCommandLists("cisco_ios", replacement));

		// Act
		DeviceDriverRegistry registry = RegistryOf(services);
		FeatureCatalog catalog = CatalogOf(services);

		// Assert
		Assert.Equal(replacement, ListOf(registry, "cisco_ios"));
		Assert.Equal(replacement, ListOf(registry, "cisco_xe"));
		Assert.Equal(["reload", "write erase", "format"], ListOf(registry, "cisco_nxos")!.Commands);
		Assert.Contains(new FeatureRecord(FeatureSeams.PLATFORM_DATA, ListKey("cisco_ios"), FeatureAction.Updated, FeatureScope.Container, null, PACKAGE), catalog.History);
		Assert.Empty(catalog.Findings);
	}

	/// <summary>
	/// Verifies that updating the list of a device type that has none is a problem of the feature log for this package, never information, and attaches nothing, whether the platform is there or not.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	[Theory]
	[InlineData("cisco_ios")]
	[InlineData("acme_os")]
	public void UpdateDangerousCommandLists_OfAnAbsentList_IsAProblemAndAttachesNothing(string deviceType)
	{
		// Arrange
		ServiceCollection services = Services(drivers => drivers.UpdateDangerousCommandLists(deviceType, _custom));

		// Act
		FeatureCatalog catalog = CatalogOf(services);

		// Assert
		FeatureFinding problem = Assert.Single(catalog.Findings);
		Assert.Equal(FeatureSeverity.Problem, problem.Severity);
		Assert.Equal(PACKAGE, problem.Owner);
		Assert.Equal(ListKey(deviceType), problem.Key);
		Assert.Empty(PlatformsWithAList(RegistryOf(services)));
		Assert.DoesNotContain(catalog.History, static record => record.Key.EndsWith(KEY, StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that updating a list that was added for a device type that has no driver replaces the list that is held, and that the driver that comes later gets the new one.
	/// </summary>
	[Fact]
	public void UpdateDangerousCommandLists_OfAListHeldForAnAbsentDriver_ReplacesItAndTheDriverGetsTheNewOne()
	{
		// Arrange
		DangerousCommandList replacement = new() { Commands = ["acme erase"] };
		ServiceCollection services = Services(drivers =>
		{
			_ = drivers.AddDangerousCommandLists("acme_os", _custom).UpdateDangerousCommandLists("acme_os", replacement);
			Acme(drivers);
		});

		// Act
		DeviceDriverRegistry registry = RegistryOf(services);

		// Assert
		Assert.Equal(replacement, ListOf(registry, "acme_os"));
		Assert.Empty(registry.VerifyExtensions());
		Assert.Empty(CatalogOf(services).OpenProblems);
	}

	/// <summary>
	/// Verifies that adding a different list for a device type that holds one is a problem of the feature log for this package, that the list that was held stays, and that an equal list is no problem.
	/// </summary>
	[Fact]
	public void AddDangerousCommandLists_WithADifferentListForAHeldDeviceType_IsAProblemAndTheHeldListStays()
	{
		// Arrange
		DangerousCommandList held = new() { Commands = ["acme wipe"] };
		ServiceCollection services = Services(static drivers =>
		{
			Acme(drivers);
			_ = drivers.AddDangerousCommandLists("acme_os", new DangerousCommandList { Commands = ["acme wipe"] }).AddDangerousCommandLists("acme_os", new DangerousCommandList { Commands = ["acme wipe"] });
			_ = drivers.AddDangerousCommandLists("acme_os", new DangerousCommandList { Commands = ["acme halt"] });
		});

		// Act
		DeviceDriverRegistry registry = RegistryOf(services);
		FeatureCatalog catalog = CatalogOf(services);

		// Assert
		Assert.Equal(held, ListOf(registry, "acme_os"));
		FeatureFinding problem = Assert.Single(catalog.OpenProblems);
		Assert.Equal(PACKAGE, problem.Owner);
		Assert.Equal(ListKey("acme_os"), problem.Key);
		Assert.Single(catalog.History, static record => record.Key == ListKey("acme_os"));
	}

	/// <summary>
	/// Verifies that adding the lists of the library again after the list of one device type was replaced is one problem of the feature log, for that device type only, the data-item rule of the drivers scope, and that the list that replaced the library list
	/// stays: the lists of the other device types are not touched.
	/// </summary>
	[Fact]
	public void AddDangerousCommandLists_AgainAfterAnUpdate_IsAProblemForTheUpdatedDeviceTypeOnly()
	{
		// Arrange
		ServiceCollection services = Services(static drivers => drivers.AddDangerousCommandLists().UpdateDangerousCommandLists("cisco_ios", _custom).AddDangerousCommandLists());

		// Act
		DeviceDriverRegistry registry = RegistryOf(services);
		FeatureCatalog catalog = CatalogOf(services);

		// Assert
		Assert.Equal(_custom, ListOf(registry, "cisco_ios"));
		FeatureFinding problem = Assert.Single(catalog.OpenProblems);
		Assert.Equal(PACKAGE, problem.Owner);
		Assert.Equal(ListKey("cisco_ios"), problem.Key);
		Assert.Equal(_listed, PlatformsWithAList(registry));
		Assert.Equal(["reboot", "poweroff", "delete system image"], ListOf(registry, "vyos")!.Commands);
	}

	#endregion

	#region The device type of a list that a host adds

	/// <summary>
	/// Verifies that a list that a host adds for a device type that no driver answers to (a mistyped key) is a start-up problem like any extension that a host attaches to an absent platform: the registry reports it and the options fail, so that the typo is
	/// not a list that silently protects nothing, and that the lists of the library, which are attached if present, add no problem beside it.
	/// </summary>
	/// <param name="withTheLibraryLists">Whether the call that adds the lists of the library is made as well.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void AddDangerousCommandLists_ForADeviceTypeNoDriverIsRegisteredUnder_IsAnOrphanProblemAtStartUp(bool withTheLibraryLists)
	{
		// Arrange
		ServiceCollection services = Services(drivers =>
		{
			if (withTheLibraryLists)
			{
				_ = drivers.AddDangerousCommandLists();
			}

			_ = drivers.AddDangerousCommandLists("cisco_iso", _custom);
		});

		// Act
		IReadOnlyList<string> problems = RegistryOf(services).VerifyExtensions();
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => OptionsOf(services));

		// Assert
		string expected = "The extension 'dangerous-commands' is attached to the platform 'cisco_iso', which no driver of the registry is registered under.";
		Assert.Equal([expected], problems);
		Assert.Equal(expected, Assert.Single(failure.Failures));
	}

	#endregion

	#region What the drivers scope still says

	/// <summary>
	/// Verifies that an extension that a host attaches to a platform that no driver is registered under is still a problem, whether the lists of the library were added or not: the option that skips a platform that is not there is the option of the lists, not the default.
	/// </summary>
	[Fact]
	public void AddPlatformExtension_ByTheHostToAPlatformNoDriverIsRegisteredUnder_IsStillAnOrphanProblem()
	{
		// Arrange
		ServiceCollection services = Services(static drivers => drivers.AddDangerousCommandLists().AddPlatformExtension("acme_os", _custom));

		// Act
		IReadOnlyList<string> problems = RegistryOf(services).VerifyExtensions();
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => OptionsOf(services));

		// Assert
		string expected = "The extension 'dangerous-commands' is attached to the platform 'acme_os', which no driver of the registry is registered under.";
		Assert.Equal([expected], problems);
		Assert.Equal(expected, Assert.Single(failure.Failures));
	}

	#endregion

	#region The arguments

	/// <summary>
	/// Verifies that every verb refuses a missing scope, and that the verbs that take a list refuse a missing list and a blank device type, each with the name of its parameter.
	/// </summary>
	[Fact]
	public void Verbs_WithMissingOrBlankArguments_Throw()
	{
		// Arrange
		IDriversBuilder? none = null;
		ServiceCollection services = new();
		IDriversBuilder? scope = null;
		_ = services.AddNetTiller().ConfigureDrivers(drivers => scope = drivers);

		// Act
		string?[] names =
		[
			Assert.Throws<ArgumentNullException>(() => none!.AddDangerousCommandLists()).ParamName,
			Assert.Throws<ArgumentNullException>(() => none!.AddDangerousCommandLists("cisco_ios", _custom)).ParamName,
			Assert.Throws<ArgumentNullException>(() => none!.UpdateDangerousCommandLists("cisco_ios", _custom)).ParamName,
			Assert.Throws<ArgumentNullException>(() => none!.RemoveDangerousCommandLists("cisco_ios")).ParamName,
			Assert.Throws<ArgumentNullException>(() => scope!.AddDangerousCommandLists("cisco_ios", null!)).ParamName,
			Assert.Throws<ArgumentNullException>(() => scope!.UpdateDangerousCommandLists("cisco_ios", null!)).ParamName,
			Assert.Throws<ArgumentNullException>(() => scope!.AddDangerousCommandLists(null!, _custom)).ParamName,
			Assert.Throws<ArgumentNullException>(() => scope!.UpdateDangerousCommandLists(null!, _custom)).ParamName,
			Assert.Throws<ArgumentNullException>(() => scope!.RemoveDangerousCommandLists(null!)).ParamName,
			Assert.Throws<ArgumentException>(() => scope!.AddDangerousCommandLists(" ", _custom)).ParamName,
			Assert.Throws<ArgumentException>(() => scope!.UpdateDangerousCommandLists("", _custom)).ParamName,
			Assert.Throws<ArgumentException>(() => scope!.RemoveDangerousCommandLists("\t")).ParamName,
		];

		// Assert
		Assert.Equal(["builder", "builder", "builder", "builder", "list", "list", "deviceType", "deviceType", "deviceType", "deviceType", "deviceType", "deviceType"], names);
	}

	/// <summary>
	/// Verifies that a device type outside the grammar of a platform name is refused by the drivers scope, for every verb, with a message that is fixed text and never repeats the value, and that no limit of length of the package itself is applied: a device type of 64 characters is accepted.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	[Theory]
	[InlineData("acme os")]
	[InlineData("acme/os")]
	[InlineData("acme-os")]
	[InlineData("1acme")]
	[InlineData("_acme")]
	[InlineData("acmé")]
	public void Verbs_WithADeviceTypeOutsideTheGrammar_ThrowTheFixedMessageOfTheDriversScope(string deviceType)
	{
		// Arrange
		ServiceCollection services = new();
		IDriversBuilder? scope = null;
		_ = services.AddNetTiller().ConfigureDrivers(drivers => scope = drivers);
		const string EXPECTED = "A platform is lower case: letters, digits, and underscores, starting with a letter. (Parameter 'platform')";

		// Act
		string[] messages =
		[
			Assert.Throws<ArgumentException>(() => scope!.AddDangerousCommandLists(deviceType, _custom)).Message,
			Assert.Throws<ArgumentException>(() => scope!.UpdateDangerousCommandLists(deviceType, _custom)).Message,
			Assert.Throws<ArgumentException>(() => scope!.RemoveDangerousCommandLists(deviceType)).Message,
		];

		// Assert
		Assert.Equal([EXPECTED, EXPECTED, EXPECTED], messages);
	}

	/// <summary>
	/// Verifies that a device type that is written the way the drivers scope writes a platform (letter case and white space cut) is recorded under its lower-case key, and that a long device type, of 41 and of 64 characters, is accepted and recorded under a key of at most 64 characters.
	/// </summary>
	[Fact]
	public void AddDangerousCommandLists_WithTheDeviceTypeSpelledInAnotherWay_RecordsTheKeyOfItsNormalizedForm()
	{
		// Arrange
		string forty1 = new('a', 41);
		string sixty4 = new('b', 64);
		ServiceCollection services = Services(drivers => drivers.AddDangerousCommandLists(" Acme_OS\t", _custom).AddDangerousCommandLists(forty1, _custom).AddDangerousCommandLists(sixty4, _custom));

		// Act
		string[] keys = [.. CatalogOf(services).History.Where(static record => record.Owner == PACKAGE).Select(static record => record.Key)];

		// Assert
		Assert.Equal(3, keys.Length);
		Assert.Equal(ListKey("acme_os"), keys[0]);
		Assert.All(keys, static key => Assert.True(key.Length <= 64, key));
		Assert.StartsWith("extension.aaaaaaaa", keys[1], StringComparison.Ordinal);
		Assert.StartsWith("extension.bbbbbbbb", keys[2], StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a list that does not validate is refused by the verbs that take one, with the message of the drivers scope that names the path and the rule and never shows a command, and that nothing is registered or recorded for the call.
	/// </summary>
	[Fact]
	public void AddDangerousCommandLists_WithAListThatDoesNotValidate_ThrowsTheFixedMessageAndRegistersNothing()
	{
		// Arrange
		ServiceCollection services = new();
		IDriversBuilder? scope = null;
		_ = services.AddNetTiller().ConfigureDrivers(drivers => scope = drivers);
		int before = services.Count;
		DangerousCommandList invalid = new() { Commands = ["reload", "canary-4711\nformat"] };

		// Act
		ArgumentException failure = Assert.Throws<ArgumentException>(() => scope!.AddDangerousCommandLists("cisco_ios", invalid));
		ArgumentException update = Assert.Throws<ArgumentException>(() => scope!.UpdateDangerousCommandLists("cisco_ios", invalid));

		// Assert
		Assert.Equal("The extension is not valid: Extensions[dangerous-commands].Commands[1]: A dangerous command is one line of printable text. (Parameter 'extension')", failure.Message);
		Assert.Equal(failure.Message, update.Message);
		Assert.DoesNotContain("canary-4711", failure.ToString(), StringComparison.Ordinal);
		Assert.Equal(before, services.Count);
		Assert.DoesNotContain(CatalogOf(services).History, static record => record.Owner == PACKAGE);
	}

	#endregion
}
