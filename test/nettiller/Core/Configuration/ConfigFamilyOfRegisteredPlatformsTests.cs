// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Configuration;

/// <summary>
/// Tests the platform family that <see cref="ConfigFamilyTable"/> resolves in the built-in table: the core holds the generic platform only, which has no patterns of its own, so every device type key of the registry that holds the drivers of every vendor package resolves to
/// <see cref="ConfigFamily.All"/>: the families of the vendor platforms are data of the vendor packages.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConfigFamilyOfRegisteredPlatformsTests
{
	/// <summary>
	/// Verifies that every device type key of the registry that holds the drivers of every vendor package resolves to <see cref="ConfigFamily.All"/> in the built-in table, which knows the keys of the generic platform of the core only.
	/// </summary>
	[Fact]
	public void Resolve_ForEveryRegisteredDeviceType_AppliesEveryFamilyInTheBuiltInTable()
	{
		// Arrange
		DeviceDriverRegistry registry = AllDrivers.Registry;

		// Act
		string[] wrong =
		[
			.. registry.DeviceTypes
				.Where(key => ConfigFamilyTable.BuiltIn.Resolve(key) != ConfigFamilyId.All),
		];

		// Assert
		Assert.NotEmpty(registry.DeviceTypes);
		Assert.Empty(wrong);
	}

	/// <summary>
	/// Verifies that the two platforms of the built-in set, the generic one and that of a device without a shell, declare <see cref="ConfigFamilyId.All"/>: they have no patterns of their own.
	/// </summary>
	[Fact]
	public void BuiltInPlatforms_DeclareTheFamilyOfTheirPatterns()
	{
		// Arrange
		IReadOnlyList<PlatformDescriptor> platforms = DefaultDrivers.Platforms;

		// Assert
		Assert.Equal(["generic", "endpoint_only"], platforms.Select(static platform => platform.Name));
		Assert.All(platforms, static platform => Assert.Equal(ConfigFamilyId.All, platform.ConfigFamily));
	}

	/// <summary>
	/// Verifies that the built-in table, which knows the platforms of the core only, applies every family for the names of VyOS and for a transport suffix on them: the family of the platform is declared by the description in the Vyos package.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	[Theory]
	[InlineData("vyos")]
	[InlineData("VYOS")]
	[InlineData("VYOS_SSH")]
	[InlineData("vyatta_vyos")]
	[InlineData("brocade_vyos")]
	public void Resolve_ForTheNamesOfVyos_AppliesEveryFamilyInTheBuiltInTable(string deviceType)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(deviceType);

		// Act
		ConfigFamilyId family = ConfigFamilyTable.BuiltIn.Resolve(deviceType);

		// Assert
		Assert.Equal(ConfigFamilyId.All, family);
	}

	/// <summary>
	/// Verifies that the names of the platforms of the Cisco package, and the one device type no description covers (<c>cisco_ftd</c>), apply every family in the table of the core: their families are data of the Cisco package, which a container with the package
	/// adds.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	[Theory]
	[InlineData("cisco_ftd")]
	[InlineData("CISCO_FTD")]
	[InlineData("CISCO_FTD_SSH")]
	[InlineData("cisco_ios")]
	[InlineData("cisco_xe")]
	[InlineData("cisco_ioswlc")]
	[InlineData("cisco_xr")]
	[InlineData("cisco_nxos")]
	[InlineData("cisco_asa")]
	public void Resolve_ForTheNamesOfACiscoPackagePlatform_AppliesEveryFamilyInTheTableOfTheCore(string deviceType)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(deviceType);

		// Act
		ConfigFamilyId family = ConfigFamilyTable.BuiltIn.Resolve(deviceType);

		// Assert
		Assert.Equal(ConfigFamilyId.All, family);
	}
}
