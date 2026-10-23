// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the registrations of the drivers of the vendor packages (Cisco, Fortinet, Huawei, VyOS and Arista among them): every documented
/// device-type key (<c>&lt;vendor&gt;_&lt;os&gt;</c>) resolves, no key outside the documented set does (a key with a protocol suffix included), and the commit-model flag is consistent
/// across every built-in driver.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class Wave1VendorDriverRegistryTests
{
	#region Resolution

	/// <summary>
	/// Verifies that variants outside the supported keys are rejected: there are no keys with a protocol suffix, no
	/// serial keys, and the other Huawei and Juniper platforms are separate drivers.
	/// </summary>
	[Theory]
	[InlineData("fortinet_telnet")]
	[InlineData("fortinet_ssh")]
	[InlineData("huawei_ssh")]
	[InlineData("huawei_telnet")]
	[InlineData("juniper_junos_telnet")]
	[InlineData("paloalto_panos_ssh")]
	[InlineData("nokia_srl_ssh")]
	[InlineData("vyos_telnet")]
	[InlineData("vyatta_vyos_telnet")]
	[InlineData("brocade_vyos_telnet")]
	[InlineData("nokia_srl_telnet")]
	[InlineData("nokia_srl_serial")]
	[InlineData("juniper_telnet")]
	[InlineData("juniper_junos_serial")]
	[InlineData("paloalto_panos_serial")]
	[InlineData("huawei_vrp_telnet")]
	[InlineData("huawei_vrpv8_telnet")]
	[InlineData("huawei_smartax")]
	[InlineData("huawei_olt")]
	[InlineData("huawei_olt_telnet")]
	[InlineData("huawei_ont")]
	[InlineData("huawei_ont_telnet")]
	[InlineData("huawei_smartaxmmi")]
	[InlineData("juniper_screenos")]
	[InlineData("junos")]
	[InlineData("paloalto")]
	[InlineData("panos")]
	[InlineData("fortinet_ssh_ssh")]
	[InlineData("vyos_ssh_telnet")]
	public void Resolve_WithUnregisteredVariant_ThrowsDeviceUnsupportedException(string deviceType)
	{
		// Arrange
		DeviceDriverRegistry registry = AllDrivers.Registry;

		// Act
		Exception? failure = Record.Exception(() => registry.Resolve(deviceType));

		// Assert
		Assert.IsType<DeviceUnsupportedException>(failure);
		Assert.False(registry.IsSupported(deviceType));
	}

	/// <summary>
	/// Verifies that the device type of a platform that a vendor package supplies resolves, with its own spelling and with another case and surrounding white space, to the driver of that package: the driver type is not visible here, so the test names it
	/// and the assembly that defines it.
	/// </summary>
	/// <param name="deviceType">The device type, as a caller may spell it.</param>
	/// <param name="driverName">The name of the driver type.</param>
	/// <param name="assemblyName">The name of the assembly of the vendor package.</param>
	[Theory]
	[InlineData("nokia_srl", "NokiaSrlDriver", "GoldBull.NetTiller.Drivers.Nokia")]
	[InlineData("  Nokia_SRL ", "NokiaSrlDriver", "GoldBull.NetTiller.Drivers.Nokia")]
	[InlineData("paloalto_panos", "PaloAltoPanosDriver", "GoldBull.NetTiller.Drivers.PaloAlto")]
	[InlineData("  Paloalto_Panos  ", "PaloAltoPanosDriver", "GoldBull.NetTiller.Drivers.PaloAlto")]
	[InlineData("juniper_junos", "JuniperJunosDriver", "GoldBull.NetTiller.Drivers.Juniper")]
	[InlineData("juniper", "JuniperJunosDriver", "GoldBull.NetTiller.Drivers.Juniper")]
	[InlineData("JUNIPER_JUNOS", "JuniperJunosDriver", "GoldBull.NetTiller.Drivers.Juniper")]
	[InlineData("fortinet", "FortinetDriver", "GoldBull.NetTiller.Drivers.Fortinet")]
	[InlineData("  Fortinet  ", "FortinetDriver", "GoldBull.NetTiller.Drivers.Fortinet")]
	[InlineData("FORTINET", "FortinetDriver", "GoldBull.NetTiller.Drivers.Fortinet")]
	[InlineData("huawei", "HuaweiDriver", "GoldBull.NetTiller.Drivers.Huawei")]
	[InlineData("huawei_vrp", "HuaweiDriver", "GoldBull.NetTiller.Drivers.Huawei")]
	[InlineData("  Huawei_VRP  ", "HuaweiDriver", "GoldBull.NetTiller.Drivers.Huawei")]
	[InlineData("huawei_vrpv8", "HuaweiVrpv8Driver", "GoldBull.NetTiller.Drivers.Huawei")]
	[InlineData("HUAWEI_VRPV8", "HuaweiVrpv8Driver", "GoldBull.NetTiller.Drivers.Huawei")]
	[InlineData("linux", "LinuxDriver", "GoldBull.NetTiller.Drivers.Linux")]
	[InlineData("  LINUX  ", "LinuxDriver", "GoldBull.NetTiller.Drivers.Linux")]
	[InlineData("frr", "FrrDriver", "GoldBull.NetTiller.Drivers.Frr")]
	[InlineData("  FRR  ", "FrrDriver", "GoldBull.NetTiller.Drivers.Frr")]
	[InlineData("vyos", "VyosDriver", "GoldBull.NetTiller.Drivers.Vyos")]
	[InlineData("vyatta_vyos", "VyosDriver", "GoldBull.NetTiller.Drivers.Vyos")]
	[InlineData("brocade_vyos", "VyosDriver", "GoldBull.NetTiller.Drivers.Vyos")]
	[InlineData("Vyatta_VyOS", "VyosDriver", "GoldBull.NetTiller.Drivers.Vyos")]
	[InlineData("  VYOS  ", "VyosDriver", "GoldBull.NetTiller.Drivers.Vyos")]
	[InlineData("arista_eos", "AristaDriver", "GoldBull.NetTiller.Drivers.Arista")]
	[InlineData("  Arista_EOS  ", "AristaDriver", "GoldBull.NetTiller.Drivers.Arista")]
	[InlineData("cisco_ios", "CiscoIosDriver", "GoldBull.NetTiller.Drivers.Cisco")]
	[InlineData("cisco_xe", "CiscoIosDriver", "GoldBull.NetTiller.Drivers.Cisco")]
	[InlineData("cisco_ioswlc", "CiscoIosDriver", "GoldBull.NetTiller.Drivers.Cisco")]
	[InlineData("  Cisco_Ios  ", "CiscoIosDriver", "GoldBull.NetTiller.Drivers.Cisco")]
	[InlineData("cisco_xr", "CiscoXrDriver", "GoldBull.NetTiller.Drivers.Cisco")]
	[InlineData("CISCO_XR", "CiscoXrDriver", "GoldBull.NetTiller.Drivers.Cisco")]
	[InlineData("cisco_nxos", "CiscoNxosDriver", "GoldBull.NetTiller.Drivers.Cisco")]
	[InlineData("CISCO_NXOS", "CiscoNxosDriver", "GoldBull.NetTiller.Drivers.Cisco")]
	[InlineData("cisco_asa", "CiscoAsaDriver", "GoldBull.NetTiller.Drivers.Cisco")]
	[InlineData("Cisco_Asa", "CiscoAsaDriver", "GoldBull.NetTiller.Drivers.Cisco")]
	public void Resolve_WithTheDeviceTypeOfAVendorPackage_ReturnsTheDriverOfThatPackage(string deviceType, string driverName, string assemblyName)
	{
		// Arrange
		DeviceDriverRegistry registry = AllDrivers.Registry;

		// Act
		DeviceDriver driver = registry.Resolve(deviceType);

		// Assert
		Assert.Equal(driverName, driver.GetType().Name);
		Assert.Equal(assemblyName, driver.GetType().Assembly.GetName().Name);
		Assert.True(registry.IsSupported(deviceType));
	}

	/// <summary>
	/// Verifies that each resolution creates a new driver instance, so drivers can keep per-session state.
	/// </summary>
	[Theory]
	[InlineData("juniper_junos")]
	[InlineData("paloalto_panos")]
	[InlineData("fortinet")]
	[InlineData("huawei")]
	[InlineData("huawei_vrpv8")]
	[InlineData("linux")]
	[InlineData("frr")]
	[InlineData("cisco_ios")]
	[InlineData("cisco_xr")]
	[InlineData("cisco_nxos")]
	[InlineData("cisco_asa")]
	[InlineData("vyos")]
	[InlineData("nokia_srl")]
	[InlineData("mikrotik_routeros")]
	public void Resolve_CreatesANewDriverEachTime(string deviceType)
	{
		// Arrange
		DeviceDriverRegistry registry = AllDrivers.Registry;

		// Act
		DeviceDriver first = registry.Resolve(deviceType);
		DeviceDriver second = registry.Resolve(deviceType);

		// Assert
		Assert.NotSame(first, second);
	}

	/// <summary>
	/// Verifies that the registry lists every key of these five families and none of the unregistered variants.
	/// </summary>
	[Fact]
	public void DeviceTypes_ListsEveryKeyOfTheFiveFamilies()
	{
		// Arrange
		string[] expected =
		[
			"brocade_vyos",
			"fortinet",
			"huawei", "huawei_vrp", "huawei_vrpv8",
			"juniper", "juniper_junos",
			"paloalto_panos",
			"vyatta_vyos", "vyos",
			"nokia_srl",
			"mikrotik_routeros",
		];

		// Act
		IReadOnlyList<string> deviceTypes = AllDrivers.Registry.DeviceTypes;

		// Assert
		Assert.All(expected, key => Assert.Contains(key, deviceTypes));
		Assert.DoesNotContain("fortinet_telnet", deviceTypes);
		Assert.DoesNotContain("vyos_telnet", deviceTypes);
		Assert.DoesNotContain("nokia_srl_telnet", deviceTypes);
		Assert.DoesNotContain("mikrotik_routeros_telnet", deviceTypes);
		Assert.DoesNotContain("juniper_telnet", deviceTypes);
		Assert.DoesNotContain("huawei_ssh", deviceTypes);
		Assert.DoesNotContain("vyos_ssh", deviceTypes);
	}

	/// <summary>
	/// Verifies that a host can replace the driver of a vendor package under one of its keys without touching the registry it started from, that the other keys of the platform keep the driver of the package, and that the built-in default never held that platform.
	/// </summary>
	[Fact]
	public void Add_ReplacingAVendorType_LeavesTheRegistryItStartedFromUnchanged()
	{
		// Arrange
		DeviceDriverRegistryBuilder builder = AllDrivers.Registry.ToBuilder();

		// Act
		DeviceDriverRegistry custom = builder.Add("vyos", static () => new TerminalServerDriver()).Build();

		// Assert
		Assert.IsType<TerminalServerDriver>(custom.Resolve("vyos"));
		Assert.Equal("VyosDriver", custom.Resolve("vyatta_vyos").GetType().Name);
		Assert.Equal("VyosDriver", AllDrivers.Registry.Resolve("vyos").GetType().Name);
		Assert.False(DeviceDriverRegistry.Default.IsSupported("vyos"));
	}

	#endregion

	#region Driver profiles

	/// <summary>
	/// Verifies the command strings and capability flags each driver is documented to have.
	/// </summary>
	/// <remarks>
	/// The rows are device commands from the vendor documents: for Junos the <c>set cli</c> settings of "CLI environment settings" (Juniper), for PAN-OS the <c>set cli</c> commands of "Customize the CLI"
	/// (Palo Alto Networks), for Huawei <c>screen-length 0 temporary</c> of the command reference "screen-length" with <c>save</c> and the commit model of the two-stage configuration, and for VyOS the terminal
	/// settings of its operational mode.
	/// </remarks>
	/// <param name="deviceType">A device type.</param>
	/// <param name="disablePaging">The paging command.</param>
	/// <param name="terminalWidth">The width command.</param>
	/// <param name="saveCommand">The save command.</param>
	/// <param name="supportsCommit">Whether the platform has a commit model.</param>
	/// <param name="requiresCommit">Whether a candidate configuration needs a commit to persist.</param>
	/// <param name="supportsEnable">Whether the platform has an enable mode.</param>
	/// <param name="supportsConfig">Whether the platform has a configuration mode.</param>
	[Theory]
	[InlineData("juniper_junos", "set cli screen-length 0", "set cli screen-width 511", null, true, true, false, true)]
	[InlineData("paloalto_panos", "set cli pager off", "set cli terminal width 500", null, true, true, false, true)]
	[InlineData("huawei", "screen-length 0 temporary", "", "save", false, false, false, true)]
	[InlineData("huawei_vrpv8", "screen-length 0 temporary", "", "save", true, true, false, true)]
	[InlineData("vyos", "set terminal length 0", "set terminal width 512", "save", true, true, false, true)]
	public void Driver_Profile_HasTheDocumentedSettings(string deviceType, string disablePaging, string terminalWidth, string? saveCommand, bool supportsCommit, bool requiresCommit, bool supportsEnable, bool supportsConfig)
	{
		// Arrange
		DeviceDriver driver = AllDrivers.Registry.Resolve(deviceType);

		// Act & Assert
		Assert.Equal(disablePaging, driver.Platform.Setup.Single(static step => step.Role == SetupStepRole.Paging).Command);
		Assert.Equal(terminalWidth, driver.Platform.Setup.SingleOrDefault(static step => step.Role == SetupStepRole.Width)?.Command ?? string.Empty);
		Assert.Equal(saveCommand, driver.Platform.Save?.Command);
		Assert.Equal(supportsCommit, driver.SupportsCommit);
		Assert.Equal(requiresCommit, driver.RequiresCommitToPersist);
		Assert.Equal(supportsEnable, driver.SupportsEnableMode);
		Assert.Equal(supportsConfig, driver.SupportsConfigMode);
	}

	/// <summary>
	/// Verifies the Fortinet profile: no enable mode, no configuration mode, no save, no commit, and the prompt terminators
	/// <c>#</c> and <c>$</c>.
	/// </summary>
	[Fact]
	public void Driver_FortinetProfile_HasNoModesSaveOrCommit()
	{
		// Arrange
		DeviceDriver driver = AllDrivers.Registry.Resolve("fortinet");

		// Act & Assert
		Assert.False(driver.SupportsEnableMode);
		Assert.False(driver.SupportsConfigMode);
		Assert.False(driver.SupportsCommit);
		Assert.False(driver.RequiresCommitToPersist);
		Assert.Null(driver.Platform.Save);
		Assert.Equal(["#", "$"], driver.Platform.Prompt.Terminators);
	}

	/// <summary>
	/// Verifies the configuration mode commands and logout commands of each driver, as the vendor documents describe them: the Junos <c>configure</c> and <c>exit configuration-mode</c> ("Entering and
	/// Exiting Configuration Mode"), the PAN-OS <c>configure</c> and <c>exit</c> ("Change CLI modes"), and the Huawei <c>system-view</c> and <c>return</c> ("Entering command views").
	/// </summary>
	/// <param name="deviceType">A device type.</param>
	/// <param name="configCommand">The command that enters configuration mode.</param>
	/// <param name="exitConfigCommand">The command that leaves configuration mode.</param>
	/// <param name="cleanupCommand">The logout command.</param>
	[Theory]
	[InlineData("juniper_junos", "configure", "exit configuration-mode", "exit")]
	[InlineData("paloalto_panos", "configure", "exit", "exit")]
	[InlineData("huawei", "system-view", "return", "quit")]
	[InlineData("huawei_vrpv8", "system-view", "return", "quit")]
	[InlineData("vyos", "configure", "exit", "exit")]
	[InlineData("nokia_srl", "enter candidate private", "enter running", "quit")]
	public void Driver_ConfigModeProfile_HasTheDocumentedCommands(string deviceType, string configCommand, string exitConfigCommand, string cleanupCommand)
	{
		// Arrange
		DeviceDriver driver = AllDrivers.Registry.Resolve(deviceType);

		// Act & Assert
		Assert.Equal(configCommand, driver.Platform.Config!.EnterCommand);
		Assert.Equal(exitConfigCommand, driver.Platform.Config!.ExitCommand);
		Assert.Equal(cleanupCommand, driver.Platform.Terminal.LogoutCommand);
		Assert.Equal("\n", driver.Platform.Terminal.EnterSequence);
	}

	#endregion

	#region Commit model

	/// <summary>
	/// Verifies that the commit-model flag is set exactly for the drivers whose candidate configuration is inactive until
	/// it is committed (IOS-XR, Junos, PAN-OS, VyOS, Huawei VRPv8, and SR Linux), and that it implies commit support, for every
	/// built-in device type.
	/// </summary>
	[Fact]
	public void RequiresCommitToPersist_ForEveryBuiltInDeviceType_IsTrueOnlyForTheCommitModelDrivers()
	{
		// Arrange
		DeviceDriverRegistry registry = AllDrivers.Registry;

		// Act & Assert
		Assert.NotEmpty(registry.DeviceTypes);
		Assert.All(registry.DeviceTypes, deviceType =>
		{
			DeviceDriver driver = registry.Resolve(deviceType);
			bool commitModel = driver.Platform.Name is "cisco_xr" or "vyos" or "nokia_srl" or "paloalto_panos" or "juniper_junos" or "huawei_vrpv8";

			Assert.Equal(commitModel, driver.RequiresCommitToPersist);
			Assert.True(!driver.RequiresCommitToPersist || driver.SupportsCommit);
		});
	}

	/// <summary>
	/// Verifies that a driver that does not override the flag reports <see langword="false"/>.
	/// </summary>
	[Fact]
	public void RequiresCommitToPersist_ByDefault_IsFalse()
	{
		// Arrange
		DeviceDriver driver = AllDrivers.Registry.Resolve("generic");

		// Act & Assert
		Assert.False(driver.RequiresCommitToPersist);
	}

	#endregion
}
