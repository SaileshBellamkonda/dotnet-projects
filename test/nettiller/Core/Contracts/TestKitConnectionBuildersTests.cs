// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Contracts;

/// <summary>
/// Tests that the connection options which the test kit builds carry a driver registry: a session has no registry of its own to fall back to, so options without one are refused, and a test kit that built them without one would refuse every session it opened.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TestKitConnectionBuildersTests
{
	/// <summary>
	/// Verifies that the options of a scripted device carry the registry of every driver when the caller names none.
	/// </summary>
	[Fact]
	public void TestSessionsOptions_WithoutARegistry_CarryTheRegistryOfEveryDriver()
	{
		// Arrange & Act
		DeviceConnectionOptions options = TestSessions.Options("linux", new ManualTimeProvider());

		// Assert
		Assert.Same(AllDrivers.Registry, options.DriverRegistry);
	}

	/// <summary>
	/// Verifies that a registry the caller names wins over the registry of every driver.
	/// </summary>
	[Fact]
	public void TestSessionsOptions_WithARegistry_CarryThatRegistry()
	{
		// Arrange
		DeviceDriverRegistry registry = TestRegistries.Build(static drivers => drivers.RemoveDriver("vyos"));

		// Act
		DeviceConnectionOptions options = TestSessions.Options("linux", new ManualTimeProvider(), driverRegistry: registry);

		// Assert
		Assert.Same(registry, options.DriverRegistry);
		Assert.NotSame(AllDrivers.Registry, options.DriverRegistry);
	}

	/// <summary>
	/// Verifies that the options of a device of the setup-latency catalogue carry the registry of every driver.
	/// </summary>
	[Fact]
	public void SetupLatencyDevicesOptions_CarryTheRegistryOfEveryDriver()
	{
		// Arrange & Act
		DeviceConnectionOptions options = SetupLatencyDevices.Options(SetupLatencyDevices.All[0].Id, new ManualTimeProvider());

		// Assert
		Assert.Same(AllDrivers.Registry, options.DriverRegistry);
	}

	/// <summary>
	/// Verifies that the connection of a live node, which a factory opens without a client, carries the registry of every driver, whether the node comes from an SSH target or from a lab router.
	/// </summary>
	[Fact]
	public void LiveNodeConnections_CarryTheRegistryOfEveryDriver()
	{
		// Arrange
		SshTarget target = new("device.example.com", 22, "netops", "p4ssword", null, "linux", "SHA256:none", default, false, "a target of the test");

		// Act
		LiveNode fromTarget = LiveNode.FromTarget(target);
		LiveNode fromLab = LiveNode.ForLabRouter("lab", "device.example.com", 22, "linux", "netops", "p4ssword", "uname -a");

		// Assert
		Assert.Same(AllDrivers.Registry, fromTarget.Connection.DriverRegistry);
		Assert.Same(AllDrivers.Registry, fromLab.Connection.DriverRegistry);
	}
}
