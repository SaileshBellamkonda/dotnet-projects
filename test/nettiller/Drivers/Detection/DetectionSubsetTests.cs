// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Detection;

/// <summary>
/// Tests of the detection of a device by a host that adds a subset of the vendor drivers: the signature that each platform brings is read from the platform description, so the host detects the platforms that it added and no others, and the specific fingerprint of a
/// router platform takes the place of the shared kernel-line fingerprint of Linux. A greeting printed at login is enough on its own: the devices that print the greeting and reject <c>show version</c> are detected by a host that added their driver.
/// </summary>
/// <remarks>
/// <para>
/// Every row names the drivers that the host adds, the device that answers, and the exact list of candidates as <c>device type:accuracy</c> in the order of the result. Without a hint the detector asks first the command that most signatures share. That is <c>show version</c> for a host with two or more
/// of the Frr, Vyos and Nokia drivers. For a host with the Linux driver and one router driver the two commands tie at one signature each, and commands with the same number of signatures are asked in the ordinal order of their text, <c>show version</c> before <c>uname -a</c>. A host with the Linux driver
/// alone asks <c>uname -a</c> only, because no registered signature uses <c>show version</c> (see <see cref="DetectionCommandTests"/>). No list below depends on the order of the two commands. The run stops at an accuracy of 90, so a router platform is reported alone and the kernel line of its
/// Linux shell is not asked for; the cases where both fingerprints are scored are in <see cref="DetectionHintTests"/>.
/// </para>
/// <para>
/// A device can print its greeting late, in the reply to a command, and the detector looks for the greeting in every reply; no real device does that, so no row exercises it.
/// </para>
/// <para>
/// A device whose name starts with <c>constructed-</c> is no capture: it is put together from texts of the vendor tests (see <see cref="ShellDevices"/>).
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DetectionSubsetTests
{
	/// <summary>
	/// Verifies, for each subset of the drivers and each device, the exact list of candidates: a host with the Linux driver alone detects a Linux host, and a VyOS router too, because the router is a Linux host to a host that does not know the router; with the Vyos driver the router is
	/// reported as VyOS and a plain Linux host as Linux; a host with the Vyos driver alone does not detect a plain Linux host at all; the Frr and Nokia drivers detect their own router with and without the Linux driver, and never report Linux for it; a host without any vendor driver detects
	/// none of the four devices (the registry of such a host holds only the generic platform of the core, which has no signature, so no command is written).
	/// </summary>
	/// <param name="drivers">The drivers that the host adds, comma separated, in the order added.</param>
	/// <param name="device">The name of the device that answers.</param>
	/// <param name="expected">The expected candidates, as device type and accuracy, comma separated, in order; empty for none.</param>
	/// <returns>A task that completes when the checks are done.</returns>
	[Theory]
	[InlineData("linux", "linux", "linux:75")]
	[InlineData("linux", "vyos", "linux:75")]
	[InlineData("linux", "vyos-greeting", "linux:75")]
	[InlineData("linux", "frr", "")]
	[InlineData("linux", "srl", "")]
	[InlineData("linux", "vyos-greeting-only", "linux:75")]
	[InlineData("linux,vyos", "vyos", "vyos:90")]
	[InlineData("linux,vyos", "vyos-greeting", "vyos:90")]
	[InlineData("linux,vyos", "vyos-greeting-only", "vyos:90")]
	[InlineData("linux,vyos", "linux", "linux:75")]
	[InlineData("vyos,linux", "vyos", "vyos:90")]
	[InlineData("vyos,linux", "linux", "linux:75")]
	[InlineData("vyos", "vyos", "vyos:90")]
	[InlineData("vyos", "vyos-greeting", "vyos:90")]
	[InlineData("vyos", "vyos-greeting-only", "vyos:90")]
	[InlineData("vyos", "linux", "")]
	[InlineData("linux,frr", "frr", "frr:90")]
	[InlineData("linux,frr", "frr-greeting", "frr:90")]
	[InlineData("linux,frr", "frr-greeting-only", "frr:90")]
	[InlineData("linux,frr", "linux", "linux:75")]
	[InlineData("frr", "frr", "frr:90")]
	[InlineData("frr", "frr-greeting", "frr:90")]
	[InlineData("frr", "frr-greeting-only", "frr:90")]
	[InlineData("frr", "linux", "")]
	[InlineData("linux,nokia", "srl", "nokia_srl:90")]
	[InlineData("linux,nokia", "srl-greeting", "nokia_srl:90")]
	[InlineData("linux,nokia", "constructed-srl-greeting-only", "nokia_srl:90")]
	[InlineData("linux,nokia", "linux", "linux:75")]
	[InlineData("nokia,linux", "srl", "nokia_srl:90")]
	[InlineData("nokia", "srl", "nokia_srl:90")]
	[InlineData("nokia", "srl-greeting", "nokia_srl:90")]
	[InlineData("nokia", "constructed-srl-greeting-only", "nokia_srl:90")]
	[InlineData("nokia", "linux", "")]
	[InlineData("", "linux", "")]
	[InlineData("", "vyos", "")]
	[InlineData("", "vyos-greeting", "")]
	[InlineData("", "frr", "")]
	[InlineData("", "frr-greeting", "")]
	[InlineData("", "srl", "")]
	[InlineData("", "srl-greeting", "")]
	[InlineData("", "vyos-greeting-only", "")]
	[InlineData("", "frr-greeting-only", "")]
	[InlineData("", "constructed-srl-greeting-only", "")]
	public async Task Detect_ADeviceByAHostWithASubsetOfTheDrivers_ReportsExactlyTheCandidatesOfTheDriversAdded(string drivers, string device, string expected)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(drivers);
		ArgumentNullException.ThrowIfNull(device);
		ArgumentNullException.ThrowIfNull(expected);
		using ServiceProvider host = DetectionRig.HostOf(drivers, out DeviceDriverRegistry registry);

		// Act
		DeviceTypeDetectionResult result = await DetectionRig.DetectAsync(registry, device, null);

		// Assert
		DetectionRig.AssertCandidates(expected, result);
	}
}
