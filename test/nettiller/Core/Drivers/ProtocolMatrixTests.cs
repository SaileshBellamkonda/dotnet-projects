// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Characterization tests that pin the protocol matrix of the built-in registry: which session protocols each device type accepts, by the way the protocol logs in. The matrix has 24 device types, every one of which accepts a
/// protocol that authenticates in the transport (SSH logs in so) (24), and 14 of which also accept a protocol whose login is a dialog in the session (Telnet logs in so); the dialog is accepted exactly when the platform has a
/// dialog login or is the generic family, and the Huawei VRPv8 platform accepts the transport login only.
/// </summary>
/// <remarks>
/// The tests state what the tree does now and are not a design claim: they are the yardstick for a change to how a platform declares the way it is logged in to, which must leave every row of this matrix as it is. The call
/// side asks the registry the question that every call asks (<see cref="DeviceDriverRegistry.RequireProtocol"/>); the expected side is a literal of this class or the dialog login of the platform, never the list the match reads.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ProtocolMatrixTests
{
	private const string NOT_SUPPORTED = "The driver of this device type does not support the session protocol of this credential domain. Select a protocol that the driver supports with the matching Use...Protocol verb, or use another device type.";

	private const string GENERIC_PLATFORM = "generic";

	private const string HUAWEI_PLATFORM_DEVICE_TYPE = "huawei";

	private const string HUAWEI_VRPV8_DEVICE_TYPE = "huawei_vrpv8";

	/// <summary>Gets every device type of the built-in registry.</summary>
	public static TheoryData<string> Keys => [.. AllDrivers.Registry.DeviceTypes];

	/// <summary>Gets every device type of the built-in registry whose platform has a shell.</summary>
	public static TheoryData<string> ShellKeys => [.. AllDrivers.Registry.DeviceTypes.Where(static key => key != "endpoint_only")];

	/// <summary>
	/// Verifies the size of the matrix: 25 device types, 24 (all but the one without a shell) accepting a protocol that authenticates in the transport, and 14 accepting a protocol whose login is a dialog in the session.
	/// </summary>
	[Fact]
	public void Registry_HoldsTwentyFiveDeviceTypes_TwentyFourAcceptTheTransportLogin_AndFourteenAcceptTheDialogLogin()
	{
		// Arrange
		DeviceDriverRegistry registry = AllDrivers.Registry;

		// Act
		IReadOnlyList<string> deviceTypes = registry.DeviceTypes;
		int transportLogin = deviceTypes.Count(key => Accepts(registry, key, TransportDescriptor.ForSshLike()));
		int dialogLogin = deviceTypes.Count(key => Accepts(registry, key, TransportDescriptor.ForTelnetLike()));

		// Assert
		Assert.Equal(25, deviceTypes.Count);
		Assert.Equal(24, transportLogin);
		Assert.Equal(14, dialogLogin);
	}

	/// <summary>
	/// Verifies that every device type of a platform with a shell accepts a protocol that authenticates in the transport, both when the registry is asked and as the description of its platform lists the login style.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	[Theory]
	[MemberData(nameof(ShellKeys))]
	public void DeviceType_AcceptsAProtocolThatAuthenticatesInTheTransport(string deviceType)
	{
		// Arrange
		DeviceDriverRegistry registry = AllDrivers.Registry;

		// Act
		bool registryAccepts = Accepts(registry, deviceType, TransportDescriptor.ForSshLike());
		bool platformLists = registry.Resolve(deviceType).Platform.AcceptedLogins.Contains(TransportLoginStyle.TransportAuthenticated);

		// Assert
		Assert.True(registryAccepts);
		Assert.True(platformLists);
	}

	/// <summary>
	/// Verifies that a protocol whose login is a dialog in the session is accepted exactly when the platform of the device type has a dialog login or is the generic family (the generic platform and its aliases, which are
	/// reached raw), both when the registry is asked and as the description of its platform lists the login style.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	[Theory]
	[MemberData(nameof(Keys))]
	public void DeviceType_AcceptsAProtocolWithALoginDialogExactlyWhenItsPlatformHasADialogLoginOrIsTheGenericFamily(string deviceType)
	{
		// Arrange
		DeviceDriverRegistry registry = AllDrivers.Registry;
		PlatformDescriptor platform = registry.Resolve(deviceType).Platform;
		bool expected = platform.DialogLogin is not null || string.Equals(platform.Name, GENERIC_PLATFORM, StringComparison.Ordinal);

		// Act
		bool registryAccepts = Accepts(registry, deviceType, TransportDescriptor.ForTelnetLike());
		bool platformLists = platform.AcceptedLogins.Contains(TransportLoginStyle.InBandDialog);

		// Assert
		Assert.Equal(expected, registryAccepts);
		Assert.Equal(expected, platformLists);
	}

	/// <summary>
	/// Verifies that the Huawei VRPv8 platform accepts the transport login only and has no dialog login, so that a protocol with a login dialog is refused with the fixed text, while the other Huawei platform accepts it.
	/// </summary>
	[Fact]
	public void HuaweiVrpv8_AcceptsTheTransportLoginOnly_AndHasNoDialogLogin()
	{
		// Arrange
		DeviceDriverRegistry registry = AllDrivers.Registry;

		// Act
		DeviceDriver vrpv8 = registry.Resolve(HUAWEI_VRPV8_DEVICE_TYPE);
		DeviceUnsupportedException refusal = Assert.Throws<DeviceUnsupportedException>(() => registry.RequireProtocol(HUAWEI_VRPV8_DEVICE_TYPE, TransportDescriptor.ForTelnetLike()));

		// Assert
		Assert.Equal([TransportLoginStyle.TransportAuthenticated], vrpv8.Platform.AcceptedLogins);
		Assert.Null(vrpv8.Platform.DialogLogin);
		Assert.Equal(NOT_SUPPORTED, refusal.Message);
		Assert.True(Accepts(registry, HUAWEI_PLATFORM_DEVICE_TYPE, TransportDescriptor.ForTelnetLike()));
	}

	private static bool Accepts(DeviceDriverRegistry registry, string deviceType, TransportDescriptor protocol) =>
		Record.Exception(() => registry.RequireProtocol(deviceType, protocol)) is null;
}
