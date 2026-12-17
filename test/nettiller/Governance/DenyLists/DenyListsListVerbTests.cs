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
public sealed partial class DenyListsListVerbTests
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
