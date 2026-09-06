// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Drivers;

/// <summary>
/// One registered device type: how to create its driver.
/// </summary>
/// <param name="Factory">Creates a new driver instance for each session.</param>
/// <remarks>
/// A registration is copied for the aliases of a device type, and every copy shares one holder of the description of the platform, so the driver is created for it once, on the first
/// read of <see cref="Platform"/>, and not again. The registration says nothing about the connection: the session protocol comes from the credential domain of the call.
/// </remarks>
internal readonly record struct DriverRegistration(Func<DeviceDriver> Factory)
{
	private readonly Lazy<PlatformDescriptor> _described = Share(Factory);

	/// <summary>Gets the description of the platform of the driver that this registration creates.</summary>
	/// <value>The descriptor of the first driver the factory creates for a read; later reads return the same descriptor.</value>
	/// <remarks>An exception that the factory throws (or that the constructor of the driver throws for an invalid descriptor) is kept and thrown again by every later read, whereas a resolution of the device type calls the factory again each time.</remarks>
	internal PlatformDescriptor Platform => _described.Value;

	private static Lazy<PlatformDescriptor> Share(Func<DeviceDriver> factory) => new(() => factory().Platform);
}
