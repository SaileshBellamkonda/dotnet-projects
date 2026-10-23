// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the registry of every driver for the Cisco NX-OS, IOS-XR and ASA platforms and for Arista EOS, which their driver packages supply: no key outside the documented grammar
/// (<c>&lt;vendor&gt;_&lt;os&gt;[_&lt;transport&gt;]</c>) resolves, the documented keys are listed, and the descriptions of the platforms hold the documented settings. The resolution of the documented keys to the driver of
/// each package is the test of the vendor families.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class Wave1DriverRegistryTests
{
	#region Resolution

	/// <summary>
	/// Verifies that variants outside the supported keys are rejected: there are no keys with a protocol suffix, no serial keys and no keys without the platform name.
	/// </summary>
	/// <param name="deviceType">A device type.</param>
	[Theory]
	[InlineData("cisco_asa_telnet")]
	[InlineData("cisco_nxos_telnet")]
	[InlineData("cisco_xr_ssh")]
	[InlineData("arista_eos_ssh")]
	[InlineData("cisco_nxos_serial")]
	[InlineData("cisco_xr_serial")]
	[InlineData("arista_eos_serial")]
	[InlineData("cisco_nxos_ssh_ssh")]
	[InlineData("cisco_xr_ssh_telnet")]
	[InlineData("arista")]
	[InlineData("cisco_nx_os")]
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
	/// Verifies that each resolution creates a new driver instance, so drivers can keep per-session state.
	/// </summary>
	/// <param name="deviceType">A device type.</param>
	[Theory]
	[InlineData("cisco_nxos")]
	[InlineData("cisco_xr")]
	[InlineData("cisco_asa")]
	[InlineData("arista_eos")]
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
	/// Verifies that the registry lists every key of these four families and no key with a protocol suffix.
	/// </summary>
	[Fact]
	public void DeviceTypes_ListsEveryWave1CiscoAndAristaKey()
	{
		// Arrange
		string[] expected =
		[
			"arista_eos",
			"cisco_asa",
			"cisco_nxos",
			"cisco_xr",
		];

		// Act
		IReadOnlyList<string> deviceTypes = AllDrivers.Registry.DeviceTypes;

		// Assert
		Assert.All(expected, key => Assert.Contains(key, deviceTypes));
		Assert.DoesNotContain("cisco_asa_telnet", deviceTypes);
		Assert.DoesNotContain("cisco_nxos_ssh", deviceTypes);
		Assert.DoesNotContain("arista_eos_telnet", deviceTypes);
	}

	/// <summary>
	/// Verifies that a host can replace the driver of one of these families, which a driver package supplies, without touching the registry it started from, and that the built-in default never held the key.
	/// </summary>
	[Fact]
	public void Add_ReplacingAWave1Type_LeavesTheRegistryItStartedFromUnchanged()
	{
		// Arrange
		DeviceDriverRegistryBuilder builder = AllDrivers.Registry.ToBuilder();

		// Act
		DeviceDriverRegistry custom = builder.Add("cisco_xr", static () => new TerminalServerDriver()).Build();

		// Assert
		Assert.IsType<TerminalServerDriver>(custom.Resolve("cisco_xr"));
		Assert.Equal("CiscoXrDriver", AllDrivers.Registry.Resolve("cisco_xr").GetType().Name);
		Assert.False(DeviceDriverRegistry.Default.IsSupported("cisco_xr"));
	}

	#endregion

	#region Driver profiles

	/// <summary>
	/// Verifies the command strings and capability flags each driver takes from the platform it describes.
	/// </summary>
	/// <remarks>
	/// The rows are device commands from the vendor command references: <c>terminal length</c> and <c>terminal width</c> for NX-OS and IOS XR, <c>terminal pager</c> and <c>write memory</c> for ASA, and
	/// <c>terminal length</c> for Arista EOS.
	/// </remarks>
	/// <param name="deviceType">A device type.</param>
	/// <param name="disablePaging">The paging command.</param>
	/// <param name="terminalWidth">The width command.</param>
	/// <param name="saveCommand">The save command.</param>
	/// <param name="supportsCommit">Whether the platform has a commit model.</param>
	/// <param name="supportsEnable">Whether the platform has an enable mode.</param>
	[Theory]
	[InlineData("cisco_nxos", "terminal length 0", "terminal width 511", "copy running-config startup-config", false, true)]
	[InlineData("cisco_xr", "terminal length 0", "terminal width 511", null, true, false)]
	[InlineData("cisco_asa", "terminal pager 0", "", "write mem", false, true)]
	[InlineData("arista_eos", "terminal length 0", "terminal width 511", "copy running-config startup-config", false, true)]
	public void Driver_Profile_HasTheDocumentedSettings(string deviceType, string disablePaging, string terminalWidth, string? saveCommand, bool supportsCommit, bool supportsEnable)
	{
		// Arrange
		DeviceDriver driver = AllDrivers.Registry.Resolve(deviceType);

		// Act & Assert
		Assert.Equal(disablePaging, driver.Platform.Setup.Single(static step => step.Role == SetupStepRole.Paging).Command);
		Assert.Equal(terminalWidth, driver.Platform.Setup.SingleOrDefault(static step => step.Role == SetupStepRole.Width)?.Command ?? string.Empty);
		Assert.Equal(saveCommand, driver.Platform.Save?.Command);
		Assert.Equal(supportsCommit, driver.SupportsCommit);
		Assert.Equal(supportsEnable, driver.SupportsEnableMode);
		Assert.True(driver.SupportsConfigMode);
	}

	/// <summary>
	/// Verifies the Enter key, the prompt terminator, and the configuration commands that the platforms share with the Cisco family. The first terminator is the hash, a configuration prompt is the one the configuration rule
	/// matches and the prompt of the privileged mode is not. What is specific to a platform (the one terminator of <c>vtysh</c>, the pending-session prompt of EOS) is asserted by the tests of that platform.
	/// </summary>
	/// <param name="deviceType">A device type.</param>
	[Theory]
	[InlineData("cisco_nxos")]
	[InlineData("cisco_xr")]
	[InlineData("cisco_asa")]
	[InlineData("arista_eos")]
	[InlineData("frr")]
	public void Driver_CiscoDefaults_AreInherited(string deviceType)
	{
		// Arrange
		DeviceDriver driver = AllDrivers.Registry.Resolve(deviceType);

		// Act & Assert
		Assert.Equal("\n", driver.Platform.Terminal.EnterSequence);
		Assert.Equal("#", driver.Platform.Prompt.Terminators[0]);
		Assert.Equal("configure terminal", driver.Platform.Config!.EnterCommand);
		Assert.Equal("end", driver.Platform.Config.ExitCommand);
		Assert.Equal("exit", driver.Platform.Terminal.LogoutCommand);
		Assert.Equal("show running-config", driver.GetConfigCommand(ConfigSource.Running));
		Assert.Contains(driver.Platform.Prompt.Modes, static rule => rule.Mode == PlatformMode.Config && Regex.IsMatch("host(config)# ", rule.Pattern, RegexOptions.None, TimeSpan.FromSeconds(1)));
		Assert.DoesNotContain(driver.Platform.Prompt.Modes, static rule => rule.Mode == PlatformMode.Config && Regex.IsMatch("host# ", rule.Pattern, RegexOptions.None, TimeSpan.FromSeconds(1)));
	}

	#endregion
}
