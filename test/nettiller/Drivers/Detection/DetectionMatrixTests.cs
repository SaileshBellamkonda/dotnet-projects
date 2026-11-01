// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Detection;

/// <summary>
/// Tests of the detection as a matrix of the four platforms: each device of a plain Linux host and the three router platforms against a host that adds all four drivers, and against a host that adds each driver alone, with the exact list of candidates in every cell.
/// </summary>
/// <remarks>
/// A cell is empty where the host does not know the platform of the device. The one off-diagonal cell that is not empty is the VyOS router seen by a host that added the Linux driver alone: the router is a Linux shell that answers the kernel command, and no driver of the
/// host claims it more specifically.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DetectionMatrixTests
{
	/// <summary>
	/// Verifies, for each device, that a host that adds all four drivers reports exactly the platform of the device and no other: a plain Linux host as Linux at 75, the three routers at 90, each with the greeting that it prints at login, without it, and with the greeting and a rejected <c>show version</c> (the row of SR Linux with a rejected <c>show version</c> is a constructed device, see <see cref="ShellDevices"/>).
	/// </summary>
	/// <param name="device">The name of the device that answers.</param>
	/// <param name="expected">The expected candidates, as device type and accuracy, comma separated, in order.</param>
	/// <returns>A task that completes when the checks are done.</returns>
	[Theory]
	[InlineData("linux", "linux:75")]
	[InlineData("vyos", "vyos:90")]
	[InlineData("vyos-greeting", "vyos:90")]
	[InlineData("frr", "frr:90")]
	[InlineData("frr-greeting", "frr:90")]
	[InlineData("srl", "nokia_srl:90")]
	[InlineData("srl-greeting", "nokia_srl:90")]
	[InlineData("vyos-greeting-only", "vyos:90")]
	[InlineData("frr-greeting-only", "frr:90")]
	[InlineData("constructed-srl-greeting-only", "nokia_srl:90")]
	public async Task Detect_EachDeviceByAHostWithAllFourDrivers_ReportsItsOwnPlatformOnly(string device, string expected)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(device);
		ArgumentNullException.ThrowIfNull(expected);
		using ServiceProvider host = DetectionRig.HostOf("linux,frr,vyos,nokia", out DeviceDriverRegistry registry);

		// Act
		DeviceTypeDetectionResult result = await DetectionRig.DetectAsync(registry, device, null);

		// Assert
		DetectionRig.AssertCandidates(expected, result);
	}

	/// <summary>
	/// Verifies the sixteen cells of the matrix of the four devices against the four drivers added alone: a driver reports its own platform for the device of that platform, nothing for the device of another, and the Linux driver reports a VyOS router as Linux.
	/// </summary>
	/// <param name="driver">The one driver that the host adds.</param>
	/// <param name="device">The name of the device that answers.</param>
	/// <param name="expected">The expected candidates, as device type and accuracy, comma separated, in order; empty for none.</param>
	/// <returns>A task that completes when the checks are done.</returns>
	[Theory]
	[InlineData("linux", "linux", "linux:75")]
	[InlineData("linux", "vyos", "linux:75")]
	[InlineData("linux", "frr", "")]
	[InlineData("linux", "srl", "")]
	[InlineData("vyos", "linux", "")]
	[InlineData("vyos", "vyos", "vyos:90")]
	[InlineData("vyos", "frr", "")]
	[InlineData("vyos", "srl", "")]
	[InlineData("frr", "linux", "")]
	[InlineData("frr", "vyos", "")]
	[InlineData("frr", "frr", "frr:90")]
	[InlineData("frr", "srl", "")]
	[InlineData("nokia", "linux", "")]
	[InlineData("nokia", "vyos", "")]
	[InlineData("nokia", "frr", "")]
	[InlineData("nokia", "srl", "nokia_srl:90")]
	public async Task Detect_EachDeviceByAHostWithOneDriver_ReportsOnlyWhatThatDriverKnows(string driver, string device, string expected)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(driver);
		ArgumentNullException.ThrowIfNull(device);
		ArgumentNullException.ThrowIfNull(expected);
		using ServiceProvider host = DetectionRig.HostOf(driver, out DeviceDriverRegistry registry);

		// Act
		DeviceTypeDetectionResult result = await DetectionRig.DetectAsync(registry, device, null);

		// Assert
		DetectionRig.AssertCandidates(expected, result);
	}
}
