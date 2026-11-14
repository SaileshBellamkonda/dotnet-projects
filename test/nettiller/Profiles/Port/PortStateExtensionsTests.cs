// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.NetTiller.Profiles.Port.PortProfileSamples;

namespace GoldBull.NetTiller.Profiles.Port;

/// <summary>
/// Tests of the reader <see cref="PortStateExtensions.GetPortStateProfile"/>: which source answers (an attachment or the entry of the descriptor, and nothing else), how a device type finds its platform, which
/// device types a profile leaves out, and the flags that the reader derives from the descriptor of the platform. The profile of every platform of a vendor package is carried on its description.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PortStateExtensionsTests
{
	/// <summary>
	/// Verifies that the reader refuses a registry that is <see langword="null"/>.
	/// </summary>
	[Fact]
	public void GetPortStateProfile_WithANullRegistry_Throws()
	{
		// Act & Assert
		Assert.Throws<ArgumentNullException>("registry", () => PortStateExtensions.GetPortStateProfile(null!, "cisco_ios"));
	}

	/// <summary>
	/// Verifies that a device type that is <see langword="null"/>, empty or white space names no platform and so has no profile.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("   ")]
	[InlineData("\t")]
	public void GetPortStateProfile_WithABlankDeviceType_ReturnsNull(string? deviceType)
	{
		// Act
		ResolvedPortStateProfile? resolved = AllDrivers.Registry.GetPortStateProfile(deviceType);

		// Assert
		Assert.Null(resolved);
	}

	/// <summary>
	/// Verifies that a device type that no driver is registered under has no profile.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	[Theory]
	[InlineData("no_such_platform")]
	[InlineData("linux_serial")]
	[InlineData("linux_ssh_telnet")]
	public void GetPortStateProfile_ForAnUnregisteredDeviceType_ReturnsNull(string deviceType)
	{
		// Act
		ResolvedPortStateProfile? resolved = AllDrivers.Registry.GetPortStateProfile(deviceType);

		// Assert
		Assert.Null(resolved);
	}

	/// <summary>
	/// Verifies that the reader finds the platform of a device type the way the registry does: the name, an alias, the letter case and the white space
	/// around the key do not matter, and the answer is the profile that the description of that platform carries.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	/// <param name="platform">The name of the platform it stands for.</param>
	[Theory]
	[InlineData("cisco_ios", "cisco_ios")]
	[InlineData("CISCO_IOS", "cisco_ios")]
	[InlineData("  cisco_ios \t", "cisco_ios")]
	[InlineData("cisco_xe", "cisco_ios")]
	[InlineData("cisco_nxos", "cisco_nxos")]
	[InlineData("cisco_asa", "cisco_asa")]
	[InlineData("vyos", "vyos")]
	[InlineData("VYOS", "vyos")]
	[InlineData("  vyos \t", "vyos")]
	[InlineData("linux", "linux")]
	[InlineData("vyatta_vyos", "vyos")]
	[InlineData("brocade_vyos", "vyos")]
	public void GetPortStateProfile_FindsThePlatformOfTheDeviceType_AndAnswersTheProfileOfItsDescription(string deviceType, string platform)
	{
		// Arrange
		Assert.True(AllDrivers.Registry.TryGetPlatform(platform, out PlatformDescriptor? descriptor));
		Assert.True(descriptor.TryGetExtension(PortStateProfile.KEY, out PortStateProfile? expected));

		// Act
		ResolvedPortStateProfile? resolved = AllDrivers.Registry.GetPortStateProfile(deviceType);

		// Assert
		Assert.NotNull(resolved);
		Assert.Same(expected, resolved.Profile);
	}

	/// <summary>
	/// Verifies that an alias answers the very profile of its platform, so the keys of a platform share one instance.
	/// </summary>
	[Fact]
	public void GetPortStateProfile_OfAnAlias_IsTheProfileOfThePlatform()
	{
		// Arrange
		DeviceDriverRegistry registry = AllDrivers.Registry;

		// Act
		ResolvedPortStateProfile? platform = registry.GetPortStateProfile("vyos");
		ResolvedPortStateProfile? alias = registry.GetPortStateProfile("vyatta_vyos");

		// Assert
		Assert.NotNull(platform);
		Assert.NotNull(alias);
		Assert.Same(platform.Profile, alias.Profile);
		Assert.Equal(platform, alias);
	}

	/// <summary>
	/// Verifies that an alias of a platform whose profile is carried on its description answers the very profile of its platform, so the keys of that platform share one instance too.
	/// </summary>
	/// <param name="platformName">The name of the platform.</param>
	/// <param name="aliasName">An alias of the platform.</param>
	[Theory]
	[InlineData("huawei", "huawei_vrp")]
	[InlineData("cisco_ios", "cisco_xe")]
	public void GetPortStateProfile_OfTheAliasOfAPlatformThatCarriesItsProfile_IsTheProfileOfThePlatform(string platformName, string aliasName)
	{
		// Arrange
		DeviceDriverRegistry registry = AllDrivers.Registry;

		// Act
		ResolvedPortStateProfile? platform = registry.GetPortStateProfile(platformName);
		ResolvedPortStateProfile? alias = registry.GetPortStateProfile(aliasName);

		// Assert
		Assert.NotNull(platform);
		Assert.NotNull(alias);
		Assert.Same(platform.Profile, alias.Profile);
		Assert.Equal(platform, alias);
	}

	/// <summary>
	/// Verifies that the profile of Linux is carried on the description of the platform in the Linux package, so that it exists with the Linux driver only: the registry of the umbrella verbs answers it, the core-only registry
	/// answers nothing for <c>linux</c>.
	/// </summary>
	[Fact]
	public void GetPortStateProfile_OfLinux_IsCarriedByTheDescriptionAndExistsOnlyWithTheDriver()
	{
		// Act
		ResolvedPortStateProfile? withTheDriver = AllDrivers.Registry.GetPortStateProfile("linux");
		ResolvedPortStateProfile? withoutTheDriver = DeviceDriverRegistry.Default.GetPortStateProfile("linux");

		// Assert
		Assert.NotNull(withTheDriver);
		Assert.Equal("ip link show {interface}", withTheDriver.Profile.StatusCommand);
		Assert.Equal(["ip link set dev {interface} down"], withTheDriver.Profile.ShutdownCommands);
		Assert.Equal(["ip link set dev {interface} up"], withTheDriver.Profile.NoShutdownCommands);
		Assert.True(withTheDriver.Profile.RequiresExplicitAllow);
		Assert.False(withTheDriver.CommitAfter);
		Assert.False(withTheDriver.SharedCandidate);
		Assert.Null(withoutTheDriver);
	}

	/// <summary>
	/// Verifies that the profile of FRRouting is carried on the description of the platform in the Frr package, so that it exists with the Frr driver only: the registry of the umbrella verbs answers it, the core-only registry
	/// answers nothing for <c>frr</c>, and a registry that holds the Frr driver and nothing else answers it too.
	/// </summary>
	[Fact]
	public void GetPortStateProfile_OfFrr_IsCarriedByTheDescriptionAndExistsOnlyWithTheDriver()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureDrivers(static drivers => drivers.AddFrrDriver());
		using ServiceProvider provider = services.BuildServiceProvider();
		DeviceDriverRegistry onlyFrr = provider.GetRequiredService<DeviceDriverRegistry>();

		// Act
		ResolvedPortStateProfile? withTheDriver = AllDrivers.Registry.GetPortStateProfile("frr");
		ResolvedPortStateProfile? withoutTheDriver = DeviceDriverRegistry.Default.GetPortStateProfile("frr");
		ResolvedPortStateProfile? byTheVerb = onlyFrr.GetPortStateProfile("frr");

		// Assert
		Assert.NotNull(withTheDriver);
		Assert.Equal("show interface {interface}", withTheDriver.Profile.StatusCommand);
		Assert.Equal(["interface {interface}", "shutdown"], withTheDriver.Profile.ShutdownCommands);
		Assert.Equal(["interface {interface}", "no shutdown"], withTheDriver.Profile.NoShutdownCommands);
		Assert.False(withTheDriver.Profile.RequiresExplicitAllow);
		Assert.True(withTheDriver.Profile.SupportsRemediation);
		Assert.False(withTheDriver.CommitAfter);
		Assert.False(withTheDriver.SharedCandidate);
		Assert.Null(withoutTheDriver);
		Assert.NotNull(byTheVerb);
		Assert.Equal(withTheDriver.Profile, byTheVerb.Profile);
	}

	/// <summary>
	/// Verifies that the profile of VyOS is carried on the description of the platform in the Vyos package, so that it exists with the Vyos driver only: the registry of the umbrella verbs answers it for the platform and for both aliases,
	/// which share one profile, the core-only registry answers nothing for the three names, and a registry that holds the Vyos driver and nothing else answers it too.
	/// </summary>
	[Fact]
	public void GetPortStateProfile_OfVyos_IsCarriedByTheDescriptionAndExistsOnlyWithTheDriver()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureDrivers(static drivers => drivers.AddVyosDriver());
		using ServiceProvider provider = services.BuildServiceProvider();
		DeviceDriverRegistry onlyVyos = provider.GetRequiredService<DeviceDriverRegistry>();

		// Act
		ResolvedPortStateProfile? withTheDriver = AllDrivers.Registry.GetPortStateProfile("vyos");
		ResolvedPortStateProfile? vyattaAlias = AllDrivers.Registry.GetPortStateProfile("vyatta_vyos");
		ResolvedPortStateProfile? brocadeAlias = AllDrivers.Registry.GetPortStateProfile("brocade_vyos");
		ResolvedPortStateProfile? byTheVerb = onlyVyos.GetPortStateProfile("vyos");

		// Assert
		Assert.NotNull(withTheDriver);
		Assert.Equal("show interfaces ethernet {interface}", withTheDriver.Profile.StatusCommand);
		Assert.Equal(["set interfaces ethernet {interface} disable"], withTheDriver.Profile.ShutdownCommands);
		Assert.Equal(["delete interfaces ethernet {interface} disable"], withTheDriver.Profile.NoShutdownCommands);
		Assert.False(withTheDriver.Profile.RequiresExplicitAllow);
		Assert.True(withTheDriver.Profile.SupportsRemediation);
		Assert.True(withTheDriver.CommitAfter);
		Assert.False(withTheDriver.SharedCandidate);
		Assert.NotNull(vyattaAlias);
		Assert.NotNull(brocadeAlias);
		Assert.Same(withTheDriver.Profile, vyattaAlias.Profile);
		Assert.Same(withTheDriver.Profile, brocadeAlias.Profile);
		Assert.All((string[])["vyos", "vyatta_vyos", "brocade_vyos"], static name => Assert.Null(DeviceDriverRegistry.Default.GetPortStateProfile(name)));
		Assert.NotNull(byTheVerb);
		Assert.Equal(withTheDriver.Profile, byTheVerb.Profile);
	}

	/// <summary>
	/// Verifies that the wireless controller, which resolves to the platform of Cisco IOS, is left out by the exclusion of the profile, whatever the letter case and the white space, while another
	/// alias of the platform is not.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	/// <param name="expected">Whether the profile applies.</param>
	[Theory]
	[InlineData("cisco_ioswlc", false)]
	[InlineData("CISCO_IOSWLC", false)]
	[InlineData("  cisco_ioswlc  ", false)]
	[InlineData("cisco_xe", true)]
	[InlineData("cisco_ios", true)]
	public void GetPortStateProfile_OfTheWirelessController_IsNull(string deviceType, bool expected)
	{
		// Act
		ResolvedPortStateProfile? resolved = AllDrivers.Registry.GetPortStateProfile(deviceType);

		// Assert
		Assert.Equal(expected, resolved is not null);
		Assert.True(AllDrivers.Registry.TryGetPlatform(deviceType, out PlatformDescriptor? platform));
		Assert.Equal("cisco_ios", platform!.Name);
	}

	/// <summary>
	/// Verifies that the generic platform and its aliases, which have no profile by design, answer nothing although the registry knows them.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	[Theory]
	[InlineData("generic")]
	[InlineData("generic_termserver")]
	[InlineData("terminal_server")]
	public void GetPortStateProfile_OfTheGenericPlatform_IsNull(string deviceType)
	{
		// Act
		ResolvedPortStateProfile? resolved = AllDrivers.Registry.GetPortStateProfile(deviceType);

		// Assert
		Assert.Null(resolved);
		Assert.True(AllDrivers.Registry.TryGetPlatform(deviceType, out _));
	}

	/// <summary>
	/// Verifies that a registry that the host built from the default drivers answers the profile that the description of a vendor platform carries, and that a platform the host added answers nothing until it carries
	/// a profile.
	/// </summary>
	[Fact]
	public void GetPortStateProfile_OnAHostRegistry_AnswersTheProfileOfAVendorPlatformAndNullForANewPlatform()
	{
		// Arrange
		DeviceDriverRegistry registry = TestRegistries.Build(static drivers => AddPlatforms(drivers, Platform("acme_os", "acme_legacy")));

		// Act
		ResolvedPortStateProfile? vendor = registry.GetPortStateProfile("cisco_nxos");
		ResolvedPortStateProfile? added = registry.GetPortStateProfile("acme_os");
		ResolvedPortStateProfile? alias = registry.GetPortStateProfile("acme_legacy");

		// Assert
		Assert.NotNull(vendor);
		Assert.Equal(AllDrivers.Registry.GetPortStateProfile("cisco_nxos")!.Profile, vendor.Profile);
		Assert.Null(added);
		Assert.Null(alias);
	}

	/// <summary>
	/// Verifies that the platform name is not the identity of a profile: a driver that a host registers under the name of a platform of a vendor package, with no profile on its description, answers nothing, because the
	/// descriptor entry is the only source and there is no name to fall back to.
	/// </summary>
	[Fact]
	public void GetPortStateProfile_OfAReplacementDriverWithTheNameOfAVendorPlatform_ReturnsNull()
	{
		// Arrange
		DeviceDriverRegistry registry = RegistryOf(Platform("cisco_nxos"));

		// Act
		ResolvedPortStateProfile? replaced = registry.GetPortStateProfile("cisco_nxos");

		// Assert
		Assert.Null(replaced);
		Assert.NotNull(AllDrivers.Registry.GetPortStateProfile("cisco_nxos"));
	}

	/// <summary>
	/// Verifies that the profile a descriptor holds is read as it is, for a platform that no package knows, and that the flags come from the descriptor of the platform.
	/// </summary>
	[Fact]
	public void GetPortStateProfile_OfAPlatformWithItsOwnEntry_AnswersThatEntry()
	{
		// Arrange
		PortStateProfile own = Valid();
		DeviceDriverRegistry registry = RegistryOf(Platform("acme_os", "acme_legacy").WithExtension(own));

		// Act
		ResolvedPortStateProfile? byName = registry.GetPortStateProfile("acme_os");
		ResolvedPortStateProfile? byAlias = registry.GetPortStateProfile("ACME_LEGACY");

		// Assert
		Assert.NotNull(byName);
		Assert.Same(own, byName.Profile);
		Assert.False(byName.CommitAfter);
		Assert.False(byName.SharedCandidate);
		Assert.Equal(byName, byAlias);
	}

	/// <summary>
	/// Verifies that the entry of the description of a replacement driver is read as it is and is not merged with the profile of the vendor package whose platform has the same name: nothing of that profile shows in the answer.
	/// </summary>
	[Fact]
	public void GetPortStateProfile_OfAReplacementDriverWithTheNameOfAVendorPlatformAndItsOwnEntry_AnswersTheOwnEntryOnly()
	{
		// Arrange
		PortStateProfile own = Valid() with { RequiresExplicitAllow = true, SupportsRemediation = true };
		DeviceDriverRegistry registry = RegistryOf(Platform("cisco_nxos").WithExtension(own));
		ResolvedPortStateProfile? vendor = AllDrivers.Registry.GetPortStateProfile("cisco_nxos");
		Assert.NotNull(vendor);
		Assert.False(vendor.Profile.RequiresExplicitAllow);

		// Act
		ResolvedPortStateProfile? resolved = registry.GetPortStateProfile("cisco_nxos");

		// Assert
		Assert.NotNull(resolved);
		Assert.Same(own, resolved.Profile);
		Assert.NotEqual(vendor.Profile, resolved.Profile);
		Assert.True(resolved.Profile.RequiresExplicitAllow);
	}

	/// <summary>
	/// Verifies that the exclusion of the entry of a descriptor is applied the way that of the profile of a vendor package is: the device types it lists answer nothing, and the others do.
	/// </summary>
	[Fact]
	public void GetPortStateProfile_OfAnOwnEntryThatExcludesAnAlias_AnswersNullForThatAliasOnly()
	{
		// Arrange
		DeviceDriverRegistry registry = RegistryOf(Platform("acme_os", "acme_legacy", "acme_new").WithExtension(Valid() with { ExceptDeviceTypes = ["acme_legacy"] }));

		// Act & Assert
		Assert.Null(registry.GetPortStateProfile("acme_legacy"));
		Assert.Null(registry.GetPortStateProfile("acme_legacy"));
		Assert.NotNull(registry.GetPortStateProfile("acme_new"));
		Assert.NotNull(registry.GetPortStateProfile("acme_os"));
	}

	/// <summary>
	/// Verifies that an update beats the entry of the descriptor, which an add leaves alone: a profile added to a platform whose descriptor holds one is a problem that says to update and changes nothing.
	/// </summary>
	[Fact]
	public void GetPortStateProfile_WithAnUpdate_AnswersTheUpdateOverTheOwnEntry()
	{
		// Arrange
		PortStateProfile own = Valid();
		PortStateProfile attached = Valid() with { StatusCommand = "show interface {interface}", DiagnosticCommands = ["show interface {interface}"] };
		(DeviceDriverRegistry added, FeatureCatalog addedCatalog) = Resolve(drivers => AddPlatforms(drivers, Platform("acme_os").WithExtension(own)).AddPortStateProfile("acme_os", attached));
		(DeviceDriverRegistry updated, FeatureCatalog updatedCatalog) = Resolve(drivers => AddPlatforms(drivers, Platform("acme_os").WithExtension(own)).UpdatePortStateProfile("acme_os", attached));

		// Act
		ResolvedPortStateProfile? kept = added.GetPortStateProfile("acme_os");
		ResolvedPortStateProfile? resolved = updated.GetPortStateProfile("acme_os");

		// Assert
		Assert.NotNull(kept);
		Assert.Same(own, kept.Profile);
		Assert.Equal(FeatureSeverity.Problem, Assert.Single(addedCatalog.Findings).Severity);
		Assert.NotNull(resolved);
		Assert.Same(attached, resolved.Profile);
		Assert.Empty(updatedCatalog.Findings);
		Assert.Empty(updated.VerifyExtensions());
	}

	/// <summary>
	/// Verifies that an update of the profile of a vendor platform beats the profile that the description of the platform carries, for every key of the platform, and that the registry it was applied to is the only one that shows it.
	/// </summary>
	[Fact]
	public void GetPortStateProfile_WithAnUpdateOfAVendorPlatform_BeatsTheProfileOfItsDescriptionOnThatRegistryOnly()
	{
		// Arrange
		PortStateProfile attached = Valid();
		DeviceDriverRegistry registry = TestRegistries.Build(drivers => drivers.UpdatePortStateProfile("vyatta_vyos", attached));

		// Act
		ResolvedPortStateProfile? byName = registry.GetPortStateProfile("vyos");
		ResolvedPortStateProfile? byAlias = registry.GetPortStateProfile("vyatta_vyos");
		ResolvedPortStateProfile? defaultRegistry = AllDrivers.Registry.GetPortStateProfile("vyos");

		// Assert
		Assert.NotNull(byName);
		Assert.Same(attached, byName.Profile);
		Assert.Same(attached, byAlias!.Profile);
		Assert.NotNull(defaultRegistry);
		Assert.NotSame(attached, defaultRegistry.Profile);
	}

	/// <summary>
	/// Verifies that the last update wins over the profile that was added and over an earlier update, as the registry decides, and that the reader answers what the registry holds.
	/// </summary>
	[Fact]
	public void GetPortStateProfile_WithSeveralUpdates_AnswersTheLastUpdate()
	{
		// Arrange
		PortStateProfile added = Valid() with { NamePattern = null };
		PortStateProfile firstUpdate = Valid() with { RequiresExplicitAllow = true };
		PortStateProfile lastUpdate = Valid() with { SupportsRemediation = false, ShutdownCommands = [], NoShutdownCommands = [] };
		DeviceDriverRegistry registry = TestRegistries.Build(drivers => AddPlatforms(drivers, Platform("acme_os"))
			.AddPortStateProfile("acme_os", added)
			.UpdatePortStateProfile("acme_os", firstUpdate)
			.UpdatePortStateProfile("acme_os", lastUpdate));

		// Act
		ResolvedPortStateProfile? resolved = registry.GetPortStateProfile("acme_os");

		// Assert
		Assert.NotNull(resolved);
		Assert.Same(lastUpdate, resolved.Profile);
	}

	/// <summary>
	/// Verifies that updating a platform that holds no profile, neither added nor in its description, is a problem and attaches nothing, so the platform keeps answering nothing.
	/// </summary>
	[Fact]
	public void GetPortStateProfile_AfterAnUpdateOfAPlatformThatHoldsNoProfile_ReturnsNullAndReportsAProblem()
	{
		// Arrange
		(DeviceDriverRegistry registry, FeatureCatalog catalog) = Resolve(static drivers => drivers.UpdatePortStateProfile(GENERIC, Valid()));

		// Act
		ResolvedPortStateProfile? resolved = registry.GetPortStateProfile(GENERIC);

		// Assert
		Assert.Null(resolved);
		FeatureFinding finding = Assert.Single(catalog.Findings);
		Assert.Equal(FeatureSeverity.Problem, finding.Severity);
		Assert.Equal("extension.generic.port-state", finding.Key);
	}

	/// <summary>
	/// Verifies that an entry of another type under the key of the port-state profile answers nothing, even for the name of a platform that carries a profile in a vendor package: the entry is not read as a profile and
	/// nothing else is consulted behind it.
	/// </summary>
	[Fact]
	public void GetPortStateProfile_WithAnEntryOfAnotherType_ReturnsNull()
	{
		// Arrange
		DeviceDriverRegistry registry = RegistryOf(Platform("vyos", "vyatta_vyos").WithExtension(new ForeignExtension(PortStateProfile.KEY)));

		// Act
		ResolvedPortStateProfile? byName = registry.GetPortStateProfile("vyos");
		ResolvedPortStateProfile? byAlias = registry.GetPortStateProfile("vyatta_vyos");

		// Assert
		Assert.Null(byName);
		Assert.Null(byAlias);
	}

	/// <summary>
	/// Verifies that an attachment of another type under the key of the port-state profile answers nothing either, for a platform that carries no profile on its description, and that the registry is not changed otherwise.
	/// </summary>
	[Fact]
	public void GetPortStateProfile_WithAnAttachmentOfAnotherType_ReturnsNull()
	{
		// Arrange
		DeviceDriverRegistry registry = TestRegistries.Build(static drivers => AddPlatforms(drivers, Platform("acme_os")).AddPlatformExtension("acme_os", new ForeignExtension(PortStateProfile.KEY)));

		// Act & Assert
		Assert.Null(registry.GetPortStateProfile("acme_os"));
		Assert.NotNull(registry.GetPortStateProfile("cisco_nxos"));
		Assert.NotNull(registry.GetPortStateProfile("linux"));
		Assert.NotNull(registry.GetPortStateProfile("frr"));
		Assert.NotNull(registry.GetPortStateProfile("vyos"));
		Assert.NotNull(AllDrivers.Registry.GetPortStateProfile("cisco_nxos"));
	}

	/// <summary>
	/// Verifies that the entries of other keys on a platform are not the port-state profile: the profile that the description carries still answers for a platform that holds an extension of another key as well.
	/// </summary>
	[Fact]
	public void GetPortStateProfile_WithAnExtensionUnderAnotherKey_StillAnswersTheProfileOfTheDescription()
	{
		// Arrange
		DeviceDriverRegistry registry = TestRegistries.Build(static drivers => drivers.AddPlatformExtension("cisco_nxos", new ForeignExtension("acme.other")));
		Assert.True(AllDrivers.Registry.TryGetPlatform("cisco_nxos", out PlatformDescriptor? vendor));
		Assert.True(vendor.TryGetExtension(PortStateProfile.KEY, out PortStateProfile? carried));

		// Act
		ResolvedPortStateProfile? resolved = registry.GetPortStateProfile("cisco_nxos");

		// Assert
		Assert.NotNull(resolved);
		Assert.Equal(carried, resolved.Profile);
	}

	/// <summary>
	/// Verifies that a registry customized with a profile for a platform that carries none answers that profile for each key of the platform.
	/// </summary>
	[Fact]
	public void GetPortStateProfile_WithAProfileAttachedToANewPlatform_AnswersItForEveryKey()
	{
		// Arrange
		PortStateProfile attached = Valid();
		DeviceDriverRegistry registry = TestRegistries.Build(drivers => AddPlatforms(drivers, Platform("acme_os", "acme_legacy")).AddPortStateProfile("acme_legacy", attached));

		// Act & Assert
		Assert.Same(attached, registry.GetPortStateProfile("acme_os")!.Profile);
		Assert.Same(attached, registry.GetPortStateProfile("acme_os")!.Profile);
		Assert.Same(attached, registry.GetPortStateProfile("acme_legacy")!.Profile);
	}

	/// <summary>
	/// Verifies that the flags of the answer come from the commit model of the platform the answer is for, whatever the source of the profile: an attachment to a platform with a shared candidate is a shared
	/// candidate, and one to a platform that commits at once is not.
	/// </summary>
	[Fact]
	public void GetPortStateProfile_DerivesTheFlagsFromThePlatformOfTheAttachment()
	{
		// Arrange
		PortStateProfile attached = Valid();
		DeviceDriverRegistry registry = TestRegistries.Build(drivers => drivers
			.UpdatePortStateProfile("juniper_junos", attached)
			.UpdatePortStateProfile("cisco_xr", attached)
			.UpdatePortStateProfile("cisco_ios", attached));

		// Act
		ResolvedPortStateProfile? shared = registry.GetPortStateProfile("juniper");
		ResolvedPortStateProfile? session = registry.GetPortStateProfile("cisco_xr");
		ResolvedPortStateProfile? immediate = registry.GetPortStateProfile("cisco_ios");

		// Assert
		Assert.Equal(new ResolvedPortStateProfile(attached, CommitAfter: true, SharedCandidate: true), shared);
		Assert.Equal(new ResolvedPortStateProfile(attached, CommitAfter: true, SharedCandidate: false), session);
		Assert.Equal(new ResolvedPortStateProfile(attached, CommitAfter: false, SharedCandidate: false), immediate);
	}

	/// <summary>
	/// Verifies the shape of the answer: the profile and the two flags, compared by value.
	/// </summary>
	[Fact]
	public void ResolvedPortStateProfile_IsCompared_ByTheProfileAndTheFlags()
	{
		// Arrange
		PortStateProfile profile = Valid();

		// Act
		ResolvedPortStateProfile first = new(profile, CommitAfter: true, SharedCandidate: false);
		ResolvedPortStateProfile same = new(Valid(), CommitAfter: true, SharedCandidate: false);
		ResolvedPortStateProfile otherFlag = first with { SharedCandidate = true };

		// Assert
		Assert.Same(profile, first.Profile);
		Assert.True(first.CommitAfter);
		Assert.False(first.SharedCandidate);
		Assert.Equal(first, same);
		Assert.NotEqual(first, otherFlag);
	}
}
