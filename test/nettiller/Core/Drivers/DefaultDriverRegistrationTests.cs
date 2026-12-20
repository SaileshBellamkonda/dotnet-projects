// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests that pin the whole built-in registry: every device type key, the driver class it resolves to, and the login styles its platform accepts. The keys are the names and the aliases of the descriptions of the platforms, so this table is
/// what shows that a change to a name, an alias or a login style of a description, changes no key, no driver and no accepted login style.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DefaultDriverRegistrationTests
{
	private const string BOTH = "TransportAuthenticated,InBandDialog";

	private const string ONE = "TransportAuthenticated";

	private static readonly (string Key, string Driver, string Logins)[] _expected =
	[
		("arista_eos", "AristaDriver", BOTH),
		("brocade_vyos", "VyosDriver", ONE),
		("cisco_asa", "CiscoAsaDriver", ONE),
		("cisco_ios", "CiscoIosDriver", BOTH),
		("cisco_ioswlc", "CiscoIosDriver", BOTH),
		("cisco_nxos", "CiscoNxosDriver", BOTH),
		("cisco_xe", "CiscoIosDriver", BOTH),
		("cisco_xr", "CiscoXrDriver", BOTH),
		("endpoint_only", "EndpointOnlyDriver", ""),
		("fortinet", "FortinetDriver", ONE),
		("frr", "FrrDriver", ONE),
		("generic", "TerminalServerDriver", BOTH),
		("generic_termserver", "TerminalServerDriver", BOTH),
		("huawei", "HuaweiDriver", BOTH),
		("huawei_vrp", "HuaweiDriver", BOTH),
		("huawei_vrpv8", "HuaweiVrpv8Driver", ONE),
		("juniper", "JuniperJunosDriver", BOTH),
		("juniper_junos", "JuniperJunosDriver", BOTH),
		("linux", "LinuxDriver", ONE),
		("mikrotik_routeros", "MikroTikDriver", ONE),
		("nokia_srl", "NokiaSrlDriver", ONE),
		("paloalto_panos", "PaloAltoPanosDriver", BOTH),
		("terminal_server", "TerminalServerDriver", BOTH),
		("vyatta_vyos", "VyosDriver", ONE),
		("vyos", "VyosDriver", ONE),
	];

	/// <summary>
	/// Verifies that the built-in registry holds exactly the device types of the table, in ordinal order, and no other.
	/// </summary>
	[Fact]
	public void DefaultRegistry_HoldsExactlyTheDeviceTypesOfTheTable()
	{
		// Arrange
		string[] expected = [.. _expected.Select(static row => row.Key).Order(StringComparer.Ordinal)];

		// Act
		IReadOnlyList<string> actual = AllDrivers.Registry.DeviceTypes;

		// Assert
		Assert.Equal(expected, actual);
	}

	/// <summary>Gets the table as theory data.</summary>
	/// <returns>One row per device type: the key, the name of the driver class, and the login styles the platform accepts, joined with a comma.</returns>
	public static TheoryData<string, string, string> Rows()
	{
		TheoryData<string, string, string> rows = [];
		foreach ((string key, string driver, string logins) in _expected)
		{
			rows.Add(key, driver, logins);
		}

		return rows;
	}

	/// <summary>
	/// Verifies, for each device type, the driver class it resolves to and the login styles that its platform accepts.
	/// </summary>
	/// <param name="key">The device type.</param>
	/// <param name="driverName">The simple name of the driver class.</param>
	/// <param name="logins">The login styles, joined with a comma.</param>
	[Theory]
	[MemberData(nameof(Rows))]
	public void DefaultRegistry_ResolvesEachDeviceTypeToItsDriverAndItsLoginStyles(string key, string driverName, string logins)
	{
		// Arrange
		DeviceDriverRegistry registry = AllDrivers.Registry;

		// Act
		DeviceDriver driver = registry.Resolve(key);

		// Assert
		Assert.Equal(driverName, driver.GetType().Name);
		Assert.Equal(logins, string.Join(',', driver.Platform.AcceptedLogins));
	}
}
