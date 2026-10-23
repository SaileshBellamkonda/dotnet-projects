// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.Drivers;

/// <summary>
/// The registry of every driver that a test can use, built once for the test process.
/// </summary>
/// <remarks>
/// <para>
/// The registry is the one a host gets from <c>AddNetTiller().ConfigureDrivers(drivers => drivers.AddEveryDriver())</c>, built by <see cref="TestRegistries.Build"/> from a container that the build throws away, so a test that reads it sees the drivers
/// a host that added every driver has. It is shared by every test of the process and never changes: a test that needs a registry of its own makes one with <see cref="TestRegistries.Build"/>.
/// </para>
/// </remarks>
public static class AllDrivers
{
	private static readonly Lazy<DeviceDriverRegistry> _registry = new(static () => TestRegistries.Build(static drivers => drivers.AddEveryDriver()));

	/// <summary>Gets the registry of every driver.</summary>
	/// <value>The registry, which is built when it is first read and is the same instance on every later read.</value>
	public static DeviceDriverRegistry Registry => _registry.Value;
}
