// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Contracts;

namespace GoldBull.NetTiller.Core.Configuration;

/// <summary>
/// Tests of <see cref="ConfigFamilyTable"/>: the built-in table agrees with the descriptions of the built-in platforms, the absence of name rules in the core, and a table that reads a driver registry.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConfigFamilyTableTests
{
	/// <summary>
	/// Verifies that the built-in table lists exactly the names and aliases of the platforms of the built-in set, each with the family its description declares: the table is data, and this is the check that it did not drift
	/// from the descriptions.
	/// </summary>
	[Fact]
	public void BuiltIn_PlatformFamilies_AreTheNamesAndTheFamiliesOfTheBuiltInDescriptions()
	{
		// Arrange
		Dictionary<string, ConfigFamilyId> described = new(StringComparer.Ordinal);
		foreach (PlatformDescriptor platform in DefaultDrivers.Platforms)
		{
			foreach (string name in platform.Aliases.Prepend(platform.Name))
			{
				described[name] = platform.ConfigFamily;
			}
		}

		// Act
		IReadOnlyDictionary<string, ConfigFamilyId> table = ConfigFamilyTable.BuiltInPlatformFamilies;

		// Assert
		Assert.Equal(described.OrderBy(static pair => pair.Key, StringComparer.Ordinal), table.OrderBy(static pair => pair.Key, StringComparer.Ordinal));
	}

	/// <summary>
	/// Verifies that the core holds no name rule: the device type no description covers (<c>cisco_ftd</c>), the names of VyOS and the names of the Cisco platforms belong to the vendor packages, so the built-in table does not know them and, like every
	/// other name, a blank one and a null, applies every family.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	[Theory]
	[InlineData("cisco_ftd")]
	[InlineData("CISCO_FTD")]
	[InlineData("cisco_ftd_ssh")]
	[InlineData("vyos")]
	[InlineData("vyatta_vyos")]
	[InlineData("brocade_vyos")]
	[InlineData("cisco_ios")]
	[InlineData("cisco_ios_myproto")]
	[InlineData("cisco_iosxr")]
	[InlineData("CISCO_XE")]
	[InlineData("cisco_xe_lab")]
	[InlineData("cisco_xr")]
	[InlineData("cisco_nxos")]
	[InlineData("cisco_asa")]
	[InlineData("something_new")]
	[InlineData("")]
	[InlineData("   ")]
	[InlineData(null)]
	public void BuiltIn_Resolve_AppliesEveryFamilyToEveryName(string? deviceType)
	{
		// Arrange & Act
		ConfigFamilyId actual = ConfigFamilyTable.BuiltIn.Resolve(deviceType);

		// Assert
		Assert.Equal(ConfigFamilyId.All, actual);
	}

	/// <summary>
	/// Verifies that a table over the built-in registry resolves every key of the registry like the built-in table does, so the container and a normalizer made with the public constructor agree on every built-in device type.
	/// </summary>
	[Fact]
	public void For_TheBuiltInRegistry_ResolvesEveryKeyLikeTheBuiltInTable()
	{
		// Arrange
		DeviceDriverRegistry registry = AllDrivers.Registry;
		ConfigFamilyTable table = ConfigFamilyTable.For(registry);
		System.Reflection.Assembly core = typeof(DeviceDriverRegistry).Assembly;

		// Act (the built-in table knows the platforms of the core, so the keys of a platform that a vendor package supplies are left out)
		string[] wrong = [.. registry.DeviceTypes.Where(key => registry.Resolve(key).GetType().Assembly == core && table.Resolve(key) != ConfigFamilyTable.BuiltIn.Resolve(key))];

		// Assert
		Assert.Empty(wrong);
		Assert.Contains(registry.DeviceTypes, key => registry.Resolve(key).GetType().Assembly == core);
	}

	/// <summary>
	/// Verifies that the family of a platform that a vendor package supplies is known to a table over the registry that holds the platform, and not to the built-in table: the registry resolves the key to the family the description names, and the built-in table, which has no
	/// registry, resolves it to every family.
	/// </summary>
	[Fact]
	public void For_TheRegistryOfAVendorPackage_ResolvesTheFamilyOfItsPlatformWhichTheBuiltInTableDoesNotKnow()
	{
		// Arrange
		ConfigFamilyTable table = ConfigFamilyTable.For(AllDrivers.Registry);

		// Act
		ConfigFamilyId inRegistry = table.Resolve("mikrotik_routeros");
		ConfigFamilyId builtIn = ConfigFamilyTable.BuiltIn.Resolve("mikrotik_routeros");

		// Assert
		Assert.Equal(ConfigFamilyId.FromName("routeros"), inRegistry);
		Assert.Equal(ConfigFamilyId.All, builtIn);
	}

	/// <summary>
	/// Verifies that a table over a registry takes the family from the description of the platform that a key resolves to, for the key of a platform and an alias, and that a key the registry
	/// does not have, one that carries a protocol suffix included, falls to the name rules.
	/// </summary>
	[Fact]
	public void For_ARegistryWithAPlatform_ResolvesTheFamilyOfItsDescription()
	{
		// Arrange
		ConfigFamilyId family = ConfigFamilyId.FromName("acme_family");
		PlatformDescriptor acme = VendorDescriptors.Frr() with { Name = "acme_os", TemplatePlatform = "acme_os", ConfigFamily = family };
		DeviceDriverRegistry registry = DeviceDriverRegistry.CreateEmptyBuilder().Add("acme_os", () => new DescriptorDriver(acme)).AddAlias("acme_alias", "acme_os").Build();
		ConfigFamilyTable table = ConfigFamilyTable.For(registry);

		// Act & Assert
		Assert.Equal(family, table.Resolve("acme_os"));
		Assert.Equal(family, table.Resolve("ACME_OS"));
		Assert.Equal(family, table.Resolve("acme_alias"));
		Assert.Equal(ConfigFamilyId.All, table.Resolve("acme_os_serial"));
		Assert.Equal(ConfigFamilyId.All, table.Resolve("acme_os_ssh"));
		Assert.Equal(ConfigFamilyId.All, table.Resolve("acme_other"));
		Assert.Equal(ConfigFamilyId.All, table.Resolve("cisco_ftd"));
		Assert.Equal(ConfigFamilyId.All, table.Resolve("cisco_ios_myproto"));
	}

	/// <summary>
	/// Verifies the decision that a platform which is registered decides its own family, also when its description leaves the family at its default (every family): a prefix switch that a package added (the switch of the Cisco package for
	/// the IOS device types) is only for a name that no platform has, so a host platform named like such a device type applies the patterns of every family, not those of the switched family, until its description names a family.
	/// </summary>
	[Fact]
	public void For_ARegistryWithAPlatformNamedLikeAPrefixSwitch_UsesTheFamilyOfItsDescription()
	{
		// Arrange
		ConfigFamilyId switched = ConfigFamilyId.FromName("ios");
		PlatformDescriptor unset = VendorDescriptors.Frr() with { Name = "cisco_ios_lab", TemplatePlatform = "cisco_ios_lab" };
		PlatformDescriptor named = VendorDescriptors.Frr() with { Name = "cisco_xe_lab", TemplatePlatform = "cisco_xe_lab", ConfigFamily = switched };
		DeviceDriverRegistry registry = DeviceDriverRegistry.CreateEmptyBuilder().Add("cisco_ios_lab", () => new DescriptorDriver(unset)).Add("cisco_xe_lab", () => new DescriptorDriver(named)).Build();
		ConfigFamilyTable table = ConfigFamilyTable.For(registry, nameSwitches: null, prefixSwitches: [new("cisco_ios", switched), new("cisco_xe", switched)]);

		// Act & Assert
		Assert.Equal(ConfigFamilyId.All, table.Resolve("cisco_ios_lab"));
		Assert.Equal(switched, table.Resolve("cisco_xe_lab"));
		Assert.Equal(switched, table.Resolve("cisco_ios_other"));
	}

	/// <summary>
	/// Verifies that a table over a registry does not list the built-in platforms the registry lacks: only the name rules remain for such a key, and the core has no name rule of the Cisco names.
	/// </summary>
	[Fact]
	public void For_ARegistryWithoutTheBuiltInPlatforms_KnowsOnlyTheNameRules()
	{
		// Arrange
		ConfigFamilyTable table = ConfigFamilyTable.For(DeviceDriverRegistry.CreateEmptyBuilder().Build());

		// Act & Assert
		Assert.Equal(ConfigFamilyId.All, table.Resolve("cisco_asa"));
		Assert.Equal(ConfigFamilyId.All, table.Resolve("linux"));
		Assert.Equal(ConfigFamilyId.All, table.Resolve("cisco_ftd"));
		Assert.Equal(ConfigFamilyId.All, table.Resolve("cisco_ios"));
		Assert.Equal(ConfigFamilyId.All, table.Resolve("vyatta_vyos"));
	}

	/// <summary>
	/// Verifies that the family of VyOS comes from the description of the platform in the Vyos package, so it exists with the driver only: a table over the registry of the umbrella verbs resolves <c>vyos</c>, and its two aliases too, to the family that has no volatile-line
	/// pattern of its own (a table follows the description of the platform, whose aliases share its family; the two aliases are switched to every family by the verb that adds the driver to a container, which this table does not see), and the table over the built-in registry,
	/// over an empty one and the built-in table resolve the three names, like any device type nothing describes, to every family.
	/// </summary>
	[Fact]
	public void For_TheRegistryWithTheVyosDriver_ResolvesTheNamesToTheFamilyOfTheDescriptionAndEveryOtherTableToEveryFamily()
	{
		// Arrange
		ConfigFamilyTable withTheDriver = ConfigFamilyTable.For(AllDrivers.Registry);
		ConfigFamilyTable builtInRegistry = ConfigFamilyTable.For(DeviceDriverRegistry.Default);
		ConfigFamilyTable emptyRegistry = ConfigFamilyTable.For(DeviceDriverRegistry.CreateEmptyBuilder().Build());

		// Act and Assert
		foreach (string name in (string[])["vyos", "VYOS", "vyatta_vyos", "Vyatta_VyOS", "brocade_vyos", "BROCADE_VYOS"])
		{
			Assert.Equal(ConfigFamilyId.None, withTheDriver.Resolve(name));
			Assert.Equal(ConfigFamilyId.All, builtInRegistry.Resolve(name));
			Assert.Equal(ConfigFamilyId.All, emptyRegistry.Resolve(name));
			Assert.Equal(ConfigFamilyId.All, ConfigFamilyTable.BuiltIn.Resolve(name));
		}

		Assert.Equal(ConfigFamilyId.All, withTheDriver.Resolve("vyos_ssh"));
	}

	/// <summary>
	/// Verifies that the family of Linux comes from the description of the platform in the Linux package, so it exists with the driver only: the table over the registry of the umbrella verbs resolves <c>linux</c> to the family that has no volatile-line
	/// pattern of its own, and the table over the built-in registry, over an empty one and the built-in table resolve it, like any device type nothing describes, to every family.
	/// </summary>
	[Fact]
	public void For_TheRegistryWithTheLinuxDriver_ResolvesLinuxToNoFamilyAndEveryOtherTableToEveryFamily()
	{
		// Act
		ConfigFamilyId withTheDriver = ConfigFamilyTable.For(AllDrivers.Registry).Resolve("linux");
		ConfigFamilyId withTheDriverInOtherCase = ConfigFamilyTable.For(AllDrivers.Registry).Resolve("LINUX");
		ConfigFamilyId builtInRegistry = ConfigFamilyTable.For(DeviceDriverRegistry.Default).Resolve("linux");
		ConfigFamilyId emptyRegistry = ConfigFamilyTable.For(DeviceDriverRegistry.CreateEmptyBuilder().Build()).Resolve("linux");
		ConfigFamilyId builtInTable = ConfigFamilyTable.BuiltIn.Resolve("linux");

		// Assert
		Assert.Equal(ConfigFamilyId.None, withTheDriver);
		Assert.Equal(ConfigFamilyId.None, withTheDriverInOtherCase);
		Assert.Equal(ConfigFamilyId.All, builtInRegistry);
		Assert.Equal(ConfigFamilyId.All, emptyRegistry);
		Assert.Equal(ConfigFamilyId.All, builtInTable);
	}

	/// <summary>
	/// Verifies that the family of FRRouting is the same with the Frr driver and without it: the description of the platform in the Frr package declares the family that applies every family, which is what the table resolves for a device type that nothing describes,
	/// so <c>frr</c> resolves to every family in the table over the registry of the umbrella verbs, over the built-in registry, over an empty one, and in the built-in table, and the hash of a configuration text does not depend on the driver.
	/// </summary>
	[Fact]
	public void For_TheRegistryWithTheFrrDriver_ResolvesFrrToEveryFamilyLikeEveryOtherTable()
	{
		// Act
		ConfigFamilyId withTheDriver = ConfigFamilyTable.For(AllDrivers.Registry).Resolve("frr");
		ConfigFamilyId withTheDriverInOtherCase = ConfigFamilyTable.For(AllDrivers.Registry).Resolve("FRR");
		ConfigFamilyId builtInRegistry = ConfigFamilyTable.For(DeviceDriverRegistry.Default).Resolve("frr");
		ConfigFamilyId emptyRegistry = ConfigFamilyTable.For(DeviceDriverRegistry.CreateEmptyBuilder().Build()).Resolve("frr");
		ConfigFamilyId builtInTable = ConfigFamilyTable.BuiltIn.Resolve("frr");

		// Assert
		Assert.Equal(ConfigFamilyId.All, withTheDriver);
		Assert.Equal(ConfigFamilyId.All, withTheDriverInOtherCase);
		Assert.Equal(ConfigFamilyId.All, builtInRegistry);
		Assert.Equal(ConfigFamilyId.All, emptyRegistry);
		Assert.Equal(ConfigFamilyId.All, builtInTable);
	}
}
