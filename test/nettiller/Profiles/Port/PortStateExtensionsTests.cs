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
public sealed partial class PortStateExtensionsTests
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
}
