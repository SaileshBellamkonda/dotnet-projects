// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// Keeps the scripted-device catalogue in step with the driver registry, so a driver registered in the future cannot silently miss the real-SSH suite.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ScriptedDeviceCatalogueTests
{
	// The device types of the registry that an SSH session reaches: the platform accepts the login style of the SSH protocol, which authenticates in the transport. The set is read from the registry on purpose: a platform
	// registered in the future has to be caught here, so a table of this class would defeat the test.
	private static bool ReachableOverSsh(DeviceDriverRegistry registry, string type)
		=> registry.TryGetPlatform(type, out PlatformDescriptor? platform) && platform.AcceptedLogins.Contains(TransportLoginStyle.TransportAuthenticated);

	private static string LoginsOf(DeviceDriverRegistry registry, string type)
		=> registry.TryGetPlatform(type, out PlatformDescriptor? platform) ? string.Join('/', platform.AcceptedLogins) : "unregistered";

	#region Registry coverage

	/// <summary>
	/// Verifies that every device type of the registry whose platform accepts the login of SSH has a scripted scenario.
	/// </summary>
	[Fact]
	public void Catalogue_CoversEverySshDeviceTypeOfTheRegistry()
	{
		// Arrange
		DeviceDriverRegistry registry = AllDrivers.Registry;
		TestContext.Current.TestOutputHelper?.WriteLine("Registry: " + string.Join(", ", registry.DeviceTypes.Select(type => $"{type}({LoginsOf(registry, type)})")));

		// Act
		List<string> reachable = [.. registry.DeviceTypes.Where(type => ReachableOverSsh(registry, type))];
		List<string> missing = [.. reachable.Where(type => !DeviceScenarios.DeviceTypes.Contains(type, StringComparer.Ordinal))];

		// Assert
		Assert.Contains("cisco_ios", reachable);
		Assert.Contains("linux", reachable);
		Assert.True(missing.Count == 0, "SSH device types without a scripted scenario: " + string.Join(", ", missing));
	}

	/// <summary>
	/// Verifies that the catalogue lists no device type that the registry does not know or that an SSH session cannot reach, so a renamed or removed driver key cannot leave a stale row.
	/// </summary>
	[Fact]
	public void Catalogue_ListsOnlyDeviceTypesTheRegistrySupportsOverSsh()
	{
		// Arrange
		DeviceDriverRegistry registry = AllDrivers.Registry;

		// Act
		List<string> stale = [.. DeviceScenarios.DeviceTypes.Where(type => !registry.IsSupported(type) || !ReachableOverSsh(registry, type))];

		// Assert
		Assert.True(stale.Count == 0, "Scenarios for device types that are not registered SSH types: " + string.Join(", ", stale));
	}

	#endregion
}
