// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Contracts;

namespace GoldBull.NetTiller.Core.Configuration;

/// <summary>
/// Tests of <see cref="ConfigFamilyTable"/> over a driver registry for the keys it holds: a registered key is asked for its family, and a name that no registration has, a name that carries a protocol suffix included, falls through
/// to the rules that need no platform.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConfigFamilyTableKeyTests
{
	private static readonly ConfigFamilyId _family = ConfigFamilyId.FromName("acme_family");

	private static PlatformDescriptor Acme() => VendorDescriptors.Frr() with { Name = "acme_os", TemplatePlatform = "acme_os", ConfigFamily = _family };

	/// <summary>
	/// Verifies that a platform which the registry holds gives its family to its key, in any case and with white space around it.
	/// </summary>
	[Fact]
	public void For_ARegistryWithAKey_ResolvesTheFamilyOfThatKey()
	{
		// Arrange
		PlatformDescriptor acme = Acme();
		DeviceDriverRegistry registry = DeviceDriverRegistry.CreateEmptyBuilder().Add("acme_os", () => new DescriptorDriver(acme)).Build();
		ConfigFamilyTable table = ConfigFamilyTable.For(registry);

		// Act
		ConfigFamilyId exact = table.Resolve("acme_os");
		ConfigFamilyId upper = table.Resolve("  ACME_OS ");

		// Assert
		Assert.Equal(_family, exact);
		Assert.Equal(_family, upper);
	}

	/// <summary>
	/// Verifies that a name which carries a protocol suffix is an unknown name: it applies every family, even when the registry holds the base key, and a prefix switch that a package added still holds for it.
	/// </summary>
	[Fact]
	public void For_ANameWithAProtocolSuffix_FallsThroughToTheRulesWithoutAPlatform()
	{
		// Arrange
		PlatformDescriptor acme = Acme();
		DeviceDriverRegistry registry = DeviceDriverRegistry.CreateEmptyBuilder().Add("acme_os", () => new DescriptorDriver(acme)).Build();
		ConfigFamilyId switched = ConfigFamilyId.FromName("switched_family");
		ConfigFamilyTable table = ConfigFamilyTable.For(registry, nameSwitches: null, prefixSwitches: [new("lab_os", switched)]);

		// Act
		ConfigFamilyId unknown = table.Resolve("other_os_telnet");
		ConfigFamilyId unknownSerial = table.Resolve("other_os_serial");
		ConfigFamilyId prefixed = table.Resolve("lab_os_x_telnet");
		ConfigFamilyId knownWithSuffix = table.Resolve("acme_os_telnet");

		// Assert
		Assert.Equal(ConfigFamilyId.All, unknown);
		Assert.Equal(ConfigFamilyId.All, unknownSerial);
		Assert.Equal(switched, prefixed);
		Assert.Equal(ConfigFamilyId.All, knownWithSuffix);
	}
}
