// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// The definitions of the drivers that the tests of this assembly add to the drivers scope, written the way a verb of another package writes them.
/// </summary>
/// <remarks>
/// <para>
/// The key of a driver is the name of its platform, so a test that wants a driver under a key of its own gives it a description of that name. The description is the one of the driver the factory creates, under another
/// name, so a registry answers the platform of that driver for the key, as it always did for a key that was registered by hand.
/// </para>
/// </remarks>
internal static class TestDriverDefinitions
{
	/// <summary>The owner every test definition is added with: the name of this assembly.</summary>
	internal const string OWNER = AcmeFeatureVerbs.OWNER;

	/// <summary>The group every test definition belongs to.</summary>
	internal const string GROUP = "Tests";

	/// <summary>Creates the definition of a driver that is registered under a device type.</summary>
	/// <param name="deviceType">The key of the driver, which becomes the name of its platform.</param>
	/// <param name="factory">Creates the driver; the description of the driver it creates is the description of the definition, under the new name and without aliases.</param>
	/// <returns>The definition.</returns>
	internal static DriverDefinition Of(string deviceType, Func<DeviceDriver> factory)
	{
		PlatformDescriptor platform = factory().Platform with { Name = deviceType, Aliases = [] };
		return new DriverDefinition(GROUP, platform, _ => factory());
	}

	/// <summary>Adds a driver under a device type, with the owner of the tests.</summary>
	/// <param name="drivers">The drivers scope.</param>
	/// <param name="deviceType">The key of the driver.</param>
	/// <param name="factory">Creates the driver.</param>
	/// <returns>The same scope.</returns>
	internal static IDriversBuilder AddDriver(this IDriversBuilder drivers, string deviceType, Func<DeviceDriver> factory) => drivers.Add(OWNER, Of(deviceType, factory));
}
