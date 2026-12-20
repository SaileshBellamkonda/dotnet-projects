// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the drivers that the library holds without any package: the static default registry and the registry of a container with <c>AddNetTiller</c> alone are the generic platform and nothing else, and the refusal of any other device
/// type names the verbs that add a driver and no vendor package.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DefaultDriverSetTests
{
	private const string REFUSAL_TAIL = " See DeviceDriverRegistry.DeviceTypes for the supported device types. Drivers beyond the generic one are registered with ConfigureDrivers, with the Add...Driver verbs or with AddDefaultDrivers. AddDefaultDrivers does not add the experimental drivers, which have Add verbs of their own.";

	/// <summary>Gets the device types of platforms that a package supplies, which the library alone refuses.</summary>
	/// <returns>One row per device type.</returns>
	public static TheoryData<string> VendorDeviceTypes() =>
		["cisco_ios", "cisco_xe", "cisco_xr", "cisco_nxos", "cisco_asa", "juniper_junos", "huawei_vrp", "mikrotik_routeros", "linux", "frr", "vyos", "arista_eos", "fortinet", "nokia_srl", "paloalto_panos"];

	/// <summary>Verifies that the static default registry holds the three keys of the generic platform, in ordinal order, and no other.</summary>
	[Fact]
	public void Default_HoldsTheGenericKeysAndTheShellLessOne()
	{
		// Arrange & Act
		IReadOnlyList<string> keys = DeviceDriverRegistry.Default.DeviceTypes;

		// Assert
		Assert.Equal(["endpoint_only", "generic", "generic_termserver", "terminal_server"], keys);
	}

	/// <summary>Verifies that every key of the static default registry, the shell-less one aside, resolves to the generic platform and its one driver class.</summary>
	[Fact]
	public void Default_ResolvesEveryKeyToTheGenericPlatform()
	{
		// Arrange
		DeviceDriverRegistry registry = DeviceDriverRegistry.Default;

		// Act
		DeviceDriver[] drivers = [.. registry.DeviceTypes.Where(static key => key != "endpoint_only").Select(registry.Resolve)];

		// Assert
		Assert.Equal(3, drivers.Length);
		Assert.All(drivers, static driver => Assert.Equal("generic", driver.Platform.Name));
		Assert.All(drivers, static driver => Assert.IsType<TerminalServerDriver>(driver));
	}

	/// <summary>Verifies that the registry of a container with <c>AddNetTiller</c> alone holds the same four keys.</summary>
	[Fact]
	public void BareContainer_HoldsTheGenericKeysAndTheShellLessOne()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTiller();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		DeviceDriverRegistry registry = provider.GetRequiredService<DeviceDriverRegistry>();

		// Assert
		Assert.Equal(["endpoint_only", "generic", "generic_termserver", "terminal_server"], registry.DeviceTypes);
	}

	/// <summary>Verifies that the static default registry refuses the device type of a platform that a package supplies, with the fixed text.</summary>
	/// <param name="deviceType">The device type.</param>
	[Theory]
	[MemberData(nameof(VendorDeviceTypes))]
	public void Default_WithTheDeviceTypeOfAVendorPlatform_RefusesItWithTheFixedText(string deviceType)
	{
		// Arrange
		DeviceDriverRegistry registry = DeviceDriverRegistry.Default;

		// Act
		bool supported = registry.IsSupported(deviceType);
		DeviceUnsupportedException failure = Assert.Throws<DeviceUnsupportedException>(() => registry.Resolve(deviceType));

		// Assert
		Assert.False(supported);
		Assert.Equal($"Unsupported device type '{deviceType}'." + REFUSAL_TAIL, failure.Message);
	}

	/// <summary>Verifies that the registry of a container with <c>AddNetTiller</c> alone refuses the device type of a platform that a package supplies, with the same fixed text.</summary>
	/// <param name="deviceType">The device type.</param>
	[Theory]
	[MemberData(nameof(VendorDeviceTypes))]
	public void BareContainer_WithTheDeviceTypeOfAVendorPlatform_RefusesItWithTheFixedText(string deviceType)
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTiller();
		using ServiceProvider provider = services.BuildServiceProvider();
		DeviceDriverRegistry registry = provider.GetRequiredService<DeviceDriverRegistry>();

		// Act
		bool supported = registry.IsSupported(deviceType);
		DeviceUnsupportedException failure = Assert.Throws<DeviceUnsupportedException>(() => registry.Resolve(deviceType));

		// Assert
		Assert.False(supported);
		Assert.Equal($"Unsupported device type '{deviceType}'." + REFUSAL_TAIL, failure.Message);
	}

	/// <summary>Verifies that the refusal names the place that lists the supported device types and the verbs that add a driver, and the name of no vendor and no vendor package.</summary>
	[Fact]
	public void Refusal_NamesTheVerbFamilyAndNoVendorPackage()
	{
		// Arrange
		string[] verbs = ["ConfigureDrivers", "Add...Driver", "AddDefaultDrivers"];
		string[] vendors = ["cisco", "arista", "juniper", "huawei", "fortinet", "mikrotik", "nokia", "paloalto", "linux", "frr", "vyos", "NetTiller.Drivers"];

		// Act
		DeviceUnsupportedException failure = Assert.Throws<DeviceUnsupportedException>(() => DeviceDriverRegistry.Default.Resolve("acme_os"));

		// Assert
		Assert.All(verbs, verb => Assert.Contains(verb, failure.Message, StringComparison.Ordinal));
		Assert.All(vendors, vendor => Assert.DoesNotContain(vendor, failure.Message, StringComparison.OrdinalIgnoreCase));
	}
}
