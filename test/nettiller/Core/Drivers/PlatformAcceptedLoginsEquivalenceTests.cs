// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the login styles that every platform of the built-in registry accepts, for both styles: the dialog in the session is accepted by the platforms that can log in over Telnet, and the style of a transport that
/// authenticates while it connects by all of them. The expected side is a table of this class, one row per device type, and not a value read from the descriptors.
/// </summary>
/// <remarks>
/// <see cref="PlatformDescriptor.AcceptedLogins"/> is what a session protocol is matched against, so the table here pins it for every platform, and the protocol matrix pins the outcome of the match.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PlatformAcceptedLoginsEquivalenceTests
{
	private static readonly TransportLoginStyle[] _authenticatedAndDialog = [TransportLoginStyle.TransportAuthenticated, TransportLoginStyle.InBandDialog];

	private static readonly TransportLoginStyle[] _authenticatedOnly = [TransportLoginStyle.TransportAuthenticated];

	private static readonly Dictionary<string, TransportLoginStyle[]> _expected = new(StringComparer.Ordinal)
	{
		["arista_eos"] = _authenticatedAndDialog,
		["brocade_vyos"] = _authenticatedOnly,
		["cisco_asa"] = _authenticatedOnly,
		["cisco_ios"] = _authenticatedAndDialog,
		["cisco_ioswlc"] = _authenticatedAndDialog,
		["cisco_nxos"] = _authenticatedAndDialog,
		["cisco_xe"] = _authenticatedAndDialog,
		["cisco_xr"] = _authenticatedAndDialog,
		["endpoint_only"] = [],
		["fortinet"] = _authenticatedOnly,
		["frr"] = _authenticatedOnly,
		["generic"] = _authenticatedAndDialog,
		["generic_termserver"] = _authenticatedAndDialog,
		["huawei"] = _authenticatedAndDialog,
		["huawei_vrp"] = _authenticatedAndDialog,
		["huawei_vrpv8"] = _authenticatedOnly,
		["juniper"] = _authenticatedAndDialog,
		["juniper_junos"] = _authenticatedAndDialog,
		["linux"] = _authenticatedOnly,
		["mikrotik_routeros"] = _authenticatedOnly,
		["nokia_srl"] = _authenticatedOnly,
		["paloalto_panos"] = _authenticatedAndDialog,
		["terminal_server"] = _authenticatedAndDialog,
		["vyatta_vyos"] = _authenticatedOnly,
		["vyos"] = _authenticatedOnly,
	};

	/// <summary>Gets every device type of the built-in registry.</summary>
	public static TheoryData<string> Keys => [.. AllDrivers.Registry.DeviceTypes];

	/// <summary>
	/// Verifies that the table names exactly the device types of the built-in registry, so a device type that is added or removed has to be decided here.
	/// </summary>
	[Fact]
	public void Table_NamesExactlyTheDeviceTypesOfTheBuiltInRegistry()
	{
		// Arrange
		string[] registered = [.. AllDrivers.Registry.DeviceTypes];

		// Act
		string[] tabled = [.. _expected.Keys.Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(25, registered.Length);
		Assert.Equal(registered, tabled);
	}

	/// <summary>
	/// Verifies that every built-in device type accepts the login styles the table lists for it, in that order.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	[Theory]
	[MemberData(nameof(Keys))]
	public void AcceptedLogins_OfEveryBuiltInPlatform_AreTheTabledStyles(string deviceType)
	{
		// Arrange
		PlatformDescriptor platform = AllDrivers.Registry.Resolve(deviceType).Platform;

		// Act
		IReadOnlyList<TransportLoginStyle> accepted = platform.AcceptedLogins;

		// Assert
		Assert.Equal(_expected[deviceType], accepted);
	}

	/// <summary>
	/// Verifies the size of the matrix in login styles: 24 of the 25 device types, all but the one without a shell, accept the style of a transport that authenticates while it connects, and 14 accept the dialog in the session as well.
	/// </summary>
	[Fact]
	public void Registry_AcceptsTheAuthenticatedStyleOnTwentyFourDeviceTypes_AndTheDialogOnFourteen()
	{
		// Arrange
		DeviceDriverRegistry registry = AllDrivers.Registry;
		PlatformDescriptor[] platforms = [.. registry.DeviceTypes.Select(key => registry.Resolve(key).Platform)];

		// Act
		int authenticated = platforms.Count(static platform => platform.AcceptedLogins.Contains(TransportLoginStyle.TransportAuthenticated));
		int dialog = platforms.Count(static platform => platform.AcceptedLogins.Contains(TransportLoginStyle.InBandDialog));

		// Assert
		Assert.Equal(25, platforms.Length);
		Assert.Equal(24, authenticated);
		Assert.Equal(14, dialog);
	}

	/// <summary>
	/// Verifies that the second Huawei platform accepts the style of a transport that authenticates while it connects and nothing else: it is derived from the first one, which accepts the dialog too, and states its own list
	/// instead of inheriting that one.
	/// </summary>
	[Fact]
	public void HuaweiVrpv8_AcceptsTheAuthenticatedStyleOnly_WhileHuaweiAcceptsTheDialogToo()
	{
		// Arrange
		DeviceDriverRegistry registry = AllDrivers.Registry;

		// Act
		PlatformDescriptor vrpv8 = registry.Resolve("huawei_vrpv8").Platform;
		PlatformDescriptor vrp = registry.Resolve("huawei").Platform;

		// Assert
		Assert.Equal([TransportLoginStyle.TransportAuthenticated], vrpv8.AcceptedLogins);
		Assert.Equal([TransportLoginStyle.TransportAuthenticated, TransportLoginStyle.InBandDialog], vrp.AcceptedLogins);
	}
}
