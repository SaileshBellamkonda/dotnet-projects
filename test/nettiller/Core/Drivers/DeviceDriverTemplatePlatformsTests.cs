// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Contracts;

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of <see cref="DeviceDriver.GetTemplatePlatforms(string)"/>: the template platform of a device type first, then the fallbacks of the platform, each name once.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceDriverTemplatePlatformsTests
{
	private static readonly string[] _typesWithFallbacks =
	[
		"cisco_ioswlc",
		"cisco_xe",
		"huawei_vrpv8",
	];

	/// <summary>
	/// Verifies the list of the built-in device types: IOS XE and the IOS-based wireless controller try their own name and then <c>cisco_ios</c>, VRPv8 tries its own name and then
	/// <c>huawei_vrp</c>, and every other platform tries its template platform alone. The letter case the caller wrote is kept for the own name.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	/// <param name="expected">The expected platforms, separated by commas.</param>
	[Theory]
	[InlineData("cisco_ios", "cisco_ios")]
	[InlineData("CISCO_IOS", "CISCO_IOS")]
	[InlineData("cisco_xe", "cisco_xe,cisco_ios")]
	[InlineData("CISCO_XE", "CISCO_XE,cisco_ios")]
	[InlineData("cisco_ioswlc", "cisco_ioswlc,cisco_ios")]
	[InlineData("huawei_vrpv8", "huawei_vrpv8,huawei_vrp")]
	[InlineData("huawei", "huawei_vrp")]
	[InlineData("huawei_vrp", "huawei_vrp")]
	[InlineData("juniper", "juniper_junos")]
	[InlineData("juniper_junos", "juniper_junos")]
	[InlineData("linux", "linux")]
	[InlineData("cisco_nxos", "cisco_nxos")]
	[InlineData("cisco_asa", "cisco_asa")]
	[InlineData("vyos", "vyos")]
	[InlineData("frr", "frr")]
	public void GetTemplatePlatforms_ForABuiltInDeviceType_ListsTheOwnPlatformAndThenTheFallbacks(string deviceType, string expected)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(expected);
		DeviceDriver driver = AllDrivers.Registry.Resolve(deviceType);

		// Act
		IReadOnlyList<string> platforms = driver.GetTemplatePlatforms(deviceType);

		// Assert
		Assert.Equal(expected.Split(','), platforms);
	}

	/// <summary>
	/// Verifies, for every registered device type, that the list starts with the template platform, repeats no name (ignoring case) and never reaches the AireOS controller platform; and that the
	/// device types with more than one entry are exactly the IOS XE, the IOS wireless controller and the VRPv8 ones.
	/// </summary>
	[Fact]
	public void GetTemplatePlatforms_ForEveryRegisteredDeviceType_StartsWithTheTemplatePlatformAndRepeatsNothing()
	{
		// Arrange
		DeviceDriverRegistry registry = AllDrivers.Registry;
		List<string> withFallbacks = [];

		// Act & Assert
		foreach (string deviceType in registry.DeviceTypes)
		{
			DeviceDriver driver = registry.Resolve(deviceType);
			IReadOnlyList<string> platforms = driver.GetTemplatePlatforms(deviceType);

			Assert.Equal(driver.GetTemplatePlatform(deviceType), platforms[0]);
			Assert.Equal(platforms.Count, platforms.Distinct(StringComparer.OrdinalIgnoreCase).Count());
			Assert.DoesNotContain("cisco_wlc_ssh", platforms);
			if (platforms.Count > 1)
			{
				withFallbacks.Add(deviceType);
			}
		}

		Assert.Equal(_typesWithFallbacks, withFallbacks);
	}

	/// <summary>
	/// Verifies that a fallback that repeats the own platform ignoring case is listed once, so a device type of another letter case does not ask the same name twice.
	/// </summary>
	[Fact]
	public void GetTemplatePlatforms_WhenAFallbackRepeatsTheOwnPlatformIgnoringCase_ListsItOnce()
	{
		// Arrange
		DescriptorDriver driver = new(VendorDescriptors.Frr() with { TemplateFallbackPlatforms = ["frr", "cisco_ios"] });

		// Act
		IReadOnlyList<string> platforms = driver.GetTemplatePlatforms("FRR");

		// Assert
		Assert.Equal(["FRR", "cisco_ios"], platforms);
	}

	/// <summary>
	/// Verifies that the first entry is what the public <see cref="DeviceDriver.GetTemplatePlatform(string)"/> returns, also when a driver overrides it.
	/// </summary>
	[Fact]
	public void GetTemplatePlatforms_WhenTheDriverOverridesGetTemplatePlatform_StartsWithTheOverride()
	{
		// Arrange
		OverridingDriver driver = new(VendorDescriptors.Frr() with { TemplateFallbackPlatforms = ["cisco_ios"] });

		// Act
		IReadOnlyList<string> platforms = driver.GetTemplatePlatforms("frr");

		// Assert
		Assert.Equal(["custom_platform", "cisco_ios"], platforms);
	}

	/// <summary>
	/// Verifies that a blank device type is refused the way <see cref="DeviceDriver.GetTemplatePlatform(string)"/> refuses it.
	/// </summary>
	[Fact]
	public void GetTemplatePlatforms_WithABlankOrMissingDeviceType_Throws()
	{
		// Arrange
		DescriptorDriver driver = new(VendorDescriptors.Frr());

		// Act & Assert
		_ = Assert.Throws<ArgumentException>(() => driver.GetTemplatePlatforms(" "));
		_ = Assert.Throws<ArgumentNullException>(() => driver.GetTemplatePlatforms(null!));
	}

	/// <summary>
	/// Verifies that the list is a snapshot: a caller that holds it sees no change when the driver is asked again.
	/// </summary>
	[Fact]
	public void GetTemplatePlatforms_CalledTwice_GivesEqualIndependentLists()
	{
		// Arrange
		DeviceDriver driver = AllDrivers.Registry.Resolve("cisco_xe");

		// Act
		IReadOnlyList<string> first = driver.GetTemplatePlatforms("cisco_xe");
		IReadOnlyList<string> second = driver.GetTemplatePlatforms("cisco_xe");

		// Assert
		Assert.Equal(first, second);
		Assert.NotSame(first, second);
	}

	private sealed class OverridingDriver(PlatformDescriptor descriptor) : DeviceDriver(descriptor)
	{
		public override string GetTemplatePlatform(string deviceType) => "custom_platform";
	}
}
