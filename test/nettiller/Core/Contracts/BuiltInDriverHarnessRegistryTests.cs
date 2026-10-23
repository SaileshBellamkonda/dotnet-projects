// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Contracts;

/// <summary>
/// Tests that <see cref="BuiltInDriverHarness"/> uses the registry it is given and never the default one: the registry of these tests lacks VyOS and its aliases, which the registry of every driver holds, and the platform of Cisco ASA, which the built-in default registry holds too, so a harness that
/// reads either registry anywhere is seen.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class BuiltInDriverHarnessRegistryTests
{
	private static DeviceDriverRegistry RegistryWithoutVyos() => TestRegistries.Build(static drivers => drivers.RemoveDriver("vyos").RemoveDriver("cisco_asa"));

	/// <summary>
	/// Verifies that the platform names of a registry are the names of the platforms that registry holds: a platform it lacks is not listed, the others are.
	/// </summary>
	[Fact]
	public void PlatformNamesOf_ListsThePlatformsOfTheRegistryItIsGiven()
	{
		// Arrange
		DeviceDriverRegistry registry = RegistryWithoutVyos();

		// Act
		IReadOnlyList<string> names = BuiltInDriverHarness.PlatformNamesOf(registry);

		// Assert
		Assert.DoesNotContain("vyos", names);
		Assert.DoesNotContain("cisco_asa", names);
		Assert.Contains("linux", names);
		Assert.Contains("cisco_ios", names);
	}

	/// <summary>
	/// Verifies that the harness of a platform refuses a platform that the registry it is given lacks, naming the device type, although the default registry holds it.
	/// </summary>
	[Fact]
	public void For_WithAPlatformTheRegistryLacks_ThrowsAnArgumentExceptionNamingTheDeviceType()
	{
		// Arrange
		DeviceDriverRegistry registry = RegistryWithoutVyos();

		// Act
		ArgumentException exception = Assert.Throws<ArgumentException>(() => BuiltInDriverHarness.For(registry, "vyos"));
		ArgumentException builtIn = Assert.Throws<ArgumentException>(() => BuiltInDriverHarness.For(registry, "cisco_asa"));

		// Assert
		Assert.Equal("deviceType", exception.ParamName);
		Assert.Equal("deviceType", builtIn.ParamName);
	}

	/// <summary>
	/// Verifies that the harness of a platform that the registry holds reads that platform from it and exposes the registry it was given.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task For_WithAPlatformTheRegistryHolds_ExposesThatPlatformAndTheRegistryItWasGiven()
	{
		// Arrange
		DeviceDriverRegistry registry = RegistryWithoutVyos();

		// Act
		await using BuiltInDriverHarness harness = BuiltInDriverHarness.For(registry, "linux");

		// Assert
		Assert.Equal("linux", harness.Descriptor.Name);
		Assert.Same(registry, harness.Registry);
	}

	/// <summary>
	/// Verifies that the harness of a scripted device refuses a device whose platform the registry it is given lacks, naming the device type, and exposes that registry for a device whose platform it holds.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task ForDeviceType_WithTheRegistryItIsGiven_RefusesAPlatformItLacksAndExposesTheRegistry()
	{
		// Arrange
		DeviceDriverRegistry registry = RegistryWithoutVyos();

		// Act
		ArgumentException exception = Assert.Throws<ArgumentException>(() => BuiltInDriverHarness.ForDeviceType(registry, "vyos"));
		await using BuiltInDriverHarness harness = BuiltInDriverHarness.ForDeviceType(registry, "linux");

		// Assert
		Assert.Equal("deviceType", exception.ParamName);
		Assert.Same(registry, harness.Registry);
	}
}
