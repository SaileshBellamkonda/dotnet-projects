// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests that the registry and the descriptions of the platforms agree about a login dialog, the login of Telnet: the registry accepts a protocol whose login is a dialog exactly when the platform accepts the in-band dialog login
/// style, eight platforms do, and the platforms that are reached raw are the ones that say so by having no login.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TelnetPlatformsTests
{
	private static readonly string[] _telnetPlatforms = ["arista_eos", "cisco_ios", "cisco_nxos", "cisco_xr", "generic", "huawei", "juniper_junos", "paloalto_panos"];

	/// <summary>Gets every key of the built-in registry.</summary>
	public static TheoryData<string> Keys => [.. AllDrivers.Registry.DeviceTypes];

	/// <summary>
	/// Verifies that the registry accepts a protocol whose login is a dialog for every key exactly when the description of its platform accepts the in-band dialog login style.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	[Theory]
	[MemberData(nameof(Keys))]
	public void Registry_AcceptsADialogLoginExactlyWhenThePlatformAcceptsTheInBandDialogStyle(string deviceType)
	{
		// Arrange
		DeviceDriverRegistry registry = AllDrivers.Registry;

		// Act
		bool platformAccepts = registry.Resolve(deviceType).Platform.AcceptedLogins.Contains(TransportLoginStyle.InBandDialog);
		bool registryAccepts = Record.Exception(() => registry.RequireProtocol(deviceType, TransportDescriptor.ForTelnetLike())) is null;

		// Assert
		Assert.Equal(platformAccepts, registryAccepts);
	}

	/// <summary>
	/// Verifies which platforms accept a login dialog next to the login of the transport: the eight the owner decided on, whatever alias the key is.
	/// </summary>
	[Fact]
	public void PlatformsThatAcceptTheDialogLogin_AreTheEightOfTheOwnerDecision()
	{
		// Arrange
		DeviceDriverRegistry registry = AllDrivers.Registry;

		// Act
		string[] platforms =
		[
			.. registry.DeviceTypes
				.Select(key => registry.Resolve(key).Platform)
				.Where(static platform => platform.AcceptedLogins.Contains(TransportLoginStyle.InBandDialog))
				.Select(static platform => platform.Name)
				.Distinct(StringComparer.Ordinal)
				.Order(StringComparer.Ordinal),
		];

		// Assert
		Assert.Equal(_telnetPlatforms, platforms);
	}

	/// <summary>
	/// Verifies which platforms are reached raw over Telnet: only the generic one and the terminal server, which have no login to run.
	/// </summary>
	[Fact]
	public void PlatformsWithoutADialogLogin_AreTheRawOnes()
	{
		// Arrange
		DeviceDriverRegistry registry = AllDrivers.Registry;

		// Act
		string[] raw =
		[
			.. registry.DeviceTypes
				.Select(key => registry.Resolve(key).Platform)
				.Where(static platform => platform.AcceptedLogins.Contains(TransportLoginStyle.InBandDialog) && platform.DialogLogin is null)
				.Select(static platform => platform.Name)
				.Distinct(StringComparer.Ordinal)
				.Order(StringComparer.Ordinal),
		];

		// Assert
		Assert.Equal(["generic"], raw);
	}

	/// <summary>
	/// Verifies that the Telnet variants are not registered, and that the platforms behind them accept a login dialog or not as their description says.
	/// </summary>
	/// <param name="deviceType">The device type with a Telnet suffix.</param>
	/// <param name="platform">The platform the base key names.</param>
	/// <param name="lists">Whether that platform accepts a protocol whose login is a dialog.</param>
	[Theory]
	[InlineData("huawei_vrp_telnet", "huawei_vrp", true)]
	[InlineData("juniper_telnet", "juniper", true)]
	[InlineData("terminal_server_telnet", "terminal_server", true)]
	[InlineData("huawei_vrpv8_telnet", "huawei_vrpv8", false)]
	[InlineData("fortinet_telnet", "fortinet", false)]
	[InlineData("vyos_telnet", "vyos", false)]
	[InlineData("nokia_srl_telnet", "nokia_srl", false)]
	[InlineData("frr_telnet", "frr", false)]
	[InlineData("linux_telnet", "linux", false)]
	public void TelnetVariant_IsNotRegistered_AndItsBaseKeyFollowsTheDescription(string deviceType, string platform, bool lists)
	{
		// Arrange
		DeviceDriverRegistry registry = AllDrivers.Registry;

		// Act
		bool supported = registry.IsSupported(deviceType);
		bool baseListsTelnet = Record.Exception(() => registry.RequireProtocol(platform, TransportDescriptor.ForTelnetLike())) is null;

		// Assert
		Assert.False(supported);
		Assert.Equal(lists, baseListsTelnet);
	}
}
