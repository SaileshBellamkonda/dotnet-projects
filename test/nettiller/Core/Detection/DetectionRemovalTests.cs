// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Contracts;

namespace GoldBull.NetTiller.Core.Detection;

/// <summary>
/// Tests of the detection of a device type against a registry whose drivers were changed with the verbs of the drivers scope: it never returns a type that was removed, and it sees the signatures that were added.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DetectionRemovalTests
{
	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private async Task<DeviceTypeDetectionResult> DetectAsync(ScriptedDeviceTransport transport, DeviceDriverRegistry registry)
	{
		await using DeviceSession session = await TestSessions.OpenAsync("generic", transport, _time);
		SignatureDeviceTypeDetector detector = new(registry, _time);
		return await detector.DetectAsync(session, null, new DeviceTypeDetectionOptions(), Ct);
	}

	/// <summary>
	/// Verifies that detection never returns a removed type: a VyOS device is detected as VyOS by a registry that holds the driver, and after VyOS is removed it is not reported as any of its names, the aliases that used to resolve to it
	/// included, and every type the detector reports is a type of the registry.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Detect_AfterRemovingVyos_NeverReturnsARemovedType()
	{
		// Arrange
		DeviceDriverRegistry untouched = DriverScopes.RegistryOf(DriverScopes.Configure(static drivers => drivers.AddDefaultDrivers()));
		DeviceDriverRegistry registry = DriverScopes.RegistryOf(DriverScopes.Configure(static drivers => drivers.AddDefaultDrivers().RemoveDriver("vyos")));

		// Act
		DeviceTypeDetectionResult before = await DetectAsync(DetectionDevices.Of("vyos").Attach(_time), untouched);
		DeviceTypeDetectionResult result = await DetectAsync(DetectionDevices.Of("vyos").Attach(_time), registry);

		// Assert
		Assert.Equal("vyos", before.BestMatch);
		Assert.DoesNotContain(result.Candidates, static match => match.DeviceType is "vyos" or "vyatta_vyos" or "brocade_vyos");
		Assert.All(result.Candidates, match => Assert.True(registry.IsSupported(match.DeviceType), match.DeviceType));
	}

	/// <summary>
	/// Verifies the same for a whole group: a device is detected as its platform by a registry that holds the driver, and with the group of that platform removed it is not returned for the device.
	/// </summary>
	/// <param name="platform">The platform of the device that is detected.</param>
	/// <param name="group">The group of the driver of that platform.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData("frr", "Frr")]
	[InlineData("arista_eos", "Arista")]
	[InlineData("vyos", "VYOS")]
	[InlineData("cisco_nxos", "Cisco")]
	[InlineData("cisco_xr", "Cisco")]
	[InlineData("cisco_asa", "Cisco")]
	public async Task Detect_AfterRemovingTheGroupOfAPlatform_NeverReturnsThatPlatform(string platform, string group)
	{
		// Arrange
		DeviceDriverRegistry untouched = DriverScopes.RegistryOf(DriverScopes.Configure(static drivers => drivers.AddDefaultDrivers()));
		DeviceDriverRegistry registry = DriverScopes.RegistryOf(DriverScopes.Configure(drivers => drivers.AddDefaultDrivers().RemoveGroup(group)));

		// Act
		DeviceTypeDetectionResult before = await DetectAsync(DetectionDevices.Of(platform).Attach(_time), untouched);
		DeviceTypeDetectionResult result = await DetectAsync(DetectionDevices.Of(platform).Attach(_time), registry);

		// Assert
		Assert.Equal(platform, before.BestMatch);
		Assert.DoesNotContain(result.Candidates, match => match.DeviceType == platform);
		Assert.False(registry.IsSupported(platform));
		Assert.All(result.Candidates, match => Assert.True(registry.IsSupported(match.DeviceType), match.DeviceType));
	}

	/// <summary>
	/// Verifies that a signature added to a platform with the verb of the drivers scope is part of the detection plan: a device that answers it is reported as the platform.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Detect_WithASignatureAddedToAPlatform_ReturnsThePlatform()
	{
		// Arrange
		DetectionSignature signature = new() { Command = "show version", Pattern = "Acme OS", Priority = 90 };
		DeviceDriverRegistry registry = DriverScopes.RegistryOf(DriverScopes.Configure(drivers => drivers.Add(DriverScopes.OWNER, DriverScopes.Definition("acme_os")).AddDetectionSignature("acme_os", signature)));
		ScriptedDeviceTransport transport = DetectionDevices.Blank(_time).Emit("host$ ");
		transport.Responder = static write => [new ScriptChunk(write.TrimEnd() + "\r\nAcme OS 1.0\r\nhost$ ")];

		// Act
		DeviceTypeDetectionResult result = await DetectAsync(transport, registry);

		// Assert
		Assert.Equal("acme_os", result.BestMatch);
		Assert.Equal(90, result.BestAccuracy);
	}

	/// <summary>
	/// Verifies that a signature added to a platform goes with the platform when it is removed, so a device that answers it is no longer reported.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Detect_WithASignatureOfARemovedPlatform_ReturnsNothingOfIt()
	{
		// Arrange
		DetectionSignature signature = new() { Command = "show version", Pattern = "Acme OS", Priority = 90 };
		DeviceDriverRegistry registry = DriverScopes.RegistryOf(DriverScopes.Configure(drivers => drivers
			.Add(DriverScopes.OWNER, DriverScopes.Definition("acme_os"))
			.AddDetectionSignature("acme_os", signature)
			.Remove(DriverScopes.OWNER, "acme_os")));
		ScriptedDeviceTransport transport = DetectionDevices.Blank(_time).Emit("host$ ");
		transport.Responder = static write => [new ScriptChunk(write.TrimEnd() + "\r\nAcme OS 1.0\r\nhost$ ")];

		// Act
		DeviceTypeDetectionResult result = await DetectAsync(transport, registry);

		// Assert
		Assert.DoesNotContain(result.Candidates, static match => match.DeviceType == "acme_os");
	}
}
