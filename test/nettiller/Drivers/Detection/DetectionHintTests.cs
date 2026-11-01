// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Detection;

/// <summary>
/// Tests of the ranking of the shared kernel-line fingerprint of Linux against the specific fingerprints of the router platforms, in the runs where both are scored: a caller that hints <c>linux</c> has the commands of the Linux platform sent first, so <c>uname -a</c> is asked
/// before <c>show version</c> and the kernel line is scored before the specific fingerprint is.
/// </summary>
/// <remarks>
/// <para>
/// The VyOS router is the one device that answers both commands, so it is the case where the two fingerprints compete: the accuracy of the shared fingerprint is 75, no run ends on it, and the specific fingerprint of the router, at 90, is ranked above it. That holds for a host that
/// added the Linux driver and the Vyos driver, in any company of the other two drivers, and only when the caller hints <c>linux</c>; the sixteen subsets of the four drivers are listed for it. FRRouting and SR Linux reject <c>uname -a</c> with an error reply that holds no kernel
/// line, so for them the rows pin the specific fingerprint as an absolute <c>frr:90</c> or <c>nokia_srl:90</c> with the Linux driver added and hinted, and the priorities in <see cref="DetectionFingerprintTests"/>; no device that answers both commands is made up for them. That an error reply
/// is not judged at all is pinned in <see cref="DetectionDecoyTests"/>.
/// </para>
/// <para>
/// A greeting at login ends the run at once, before any command is sent, so a device that prints its greeting is reported alone. A hint of a device type that the host did not add is ignored.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DetectionHintTests
{
	/// <summary>
	/// Verifies, for each subset of the drivers and each device, the exact list of candidates of a run that is hinted with <c>linux</c>: the VyOS router is reported at 90 above the Linux platform at 75 in whichever order the two drivers were added, a plain Linux host at 75 alone,
	/// a router that rejects the kernel command at 90 alone, a router that prints its greeting at 90 alone, and the hint is ignored by a host that did not add the Linux driver.
	/// </summary>
	/// <param name="drivers">The drivers that the host adds, comma separated, in the order added.</param>
	/// <param name="device">The name of the device that answers.</param>
	/// <param name="expected">The expected candidates, as device type and accuracy, comma separated, in order; empty for none.</param>
	/// <returns>A task that completes when the checks are done.</returns>
	[Theory]
	[InlineData("linux", "linux", "linux:75")]
	[InlineData("linux", "vyos", "linux:75")]
	[InlineData("linux,vyos", "vyos", "vyos:90,linux:75")]
	[InlineData("vyos,linux", "vyos", "vyos:90,linux:75")]
	[InlineData("linux,vyos", "linux", "linux:75")]
	[InlineData("linux,vyos", "vyos-greeting", "vyos:90")]
	[InlineData("linux,vyos", "vyos-greeting-only", "vyos:90")]
	[InlineData("vyos", "vyos", "vyos:90")]
	[InlineData("vyos", "linux", "")]
	[InlineData("linux,frr", "frr", "frr:90")]
	[InlineData("linux,frr", "frr-greeting", "frr:90")]
	[InlineData("linux,frr", "frr-greeting-only", "frr:90")]
	[InlineData("linux,frr", "linux", "linux:75")]
	[InlineData("frr", "frr", "frr:90")]
	[InlineData("linux,nokia", "srl", "nokia_srl:90")]
	[InlineData("linux,nokia", "srl-greeting", "nokia_srl:90")]
	[InlineData("linux,nokia", "constructed-srl-greeting-only", "nokia_srl:90")]
	[InlineData("linux,nokia", "linux", "linux:75")]
	[InlineData("nokia", "srl", "nokia_srl:90")]
	[InlineData("linux,frr,vyos,nokia", "linux", "linux:75")]
	[InlineData("linux,frr,vyos,nokia", "vyos", "vyos:90,linux:75")]
	[InlineData("nokia,vyos,frr,linux", "vyos", "vyos:90,linux:75")]
	[InlineData("linux,frr,vyos,nokia", "frr", "frr:90")]
	[InlineData("linux,frr,vyos,nokia", "srl", "nokia_srl:90")]
	public async Task Detect_ADeviceWithTheHintLinux_RanksTheSpecificFingerprintAboveTheSharedOne(string drivers, string device, string expected)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(drivers);
		ArgumentNullException.ThrowIfNull(device);
		ArgumentNullException.ThrowIfNull(expected);
		using ServiceProvider host = DetectionRig.HostOf(drivers, out DeviceDriverRegistry registry);

		// Act
		DeviceTypeDetectionResult result = await DetectionRig.DetectAsync(registry, device, "linux");

		// Assert
		DetectionRig.AssertCandidates(expected, result);
	}

	/// <summary>
	/// Verifies, for each of the sixteen subsets of the four drivers, the exact candidates for the VyOS router with the hint <c>linux</c>: the router is VyOS at 90 above Linux at 75 exactly when both the Vyos driver and the Linux driver are added (the Frr and Nokia drivers change
	/// nothing); with the Linux driver alone it is Linux at 75; with the Vyos driver alone the hint names no registered platform and is ignored, so it is VyOS at 90 alone; with neither it is not detected.
	/// </summary>
	/// <param name="drivers">The drivers that the host adds, comma separated, in the order of the list of the four.</param>
	/// <param name="expected">The expected candidates, as device type and accuracy, comma separated, in order; empty for none.</param>
	/// <returns>A task that completes when the checks are done.</returns>
	[Theory]
	[InlineData("", "")]
	[InlineData("linux", "linux:75")]
	[InlineData("frr", "")]
	[InlineData("vyos", "vyos:90")]
	[InlineData("nokia", "")]
	[InlineData("linux,frr", "linux:75")]
	[InlineData("linux,vyos", "vyos:90,linux:75")]
	[InlineData("linux,nokia", "linux:75")]
	[InlineData("frr,vyos", "vyos:90")]
	[InlineData("frr,nokia", "")]
	[InlineData("vyos,nokia", "vyos:90")]
	[InlineData("linux,frr,vyos", "vyos:90,linux:75")]
	[InlineData("linux,frr,nokia", "linux:75")]
	[InlineData("linux,vyos,nokia", "vyos:90,linux:75")]
	[InlineData("frr,vyos,nokia", "vyos:90")]
	[InlineData("linux,frr,vyos,nokia", "vyos:90,linux:75")]
	public async Task Detect_AVyosRouterWithTheHintLinuxByEverySubsetOfTheDrivers_IsVyosAboveLinuxOnlyWithBothDrivers(string drivers, string expected)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(drivers);
		ArgumentNullException.ThrowIfNull(expected);
		using ServiceProvider host = DetectionRig.HostOf(drivers, out DeviceDriverRegistry registry);

		// Act
		DeviceTypeDetectionResult result = await DetectionRig.DetectAsync(registry, "vyos", "linux");

		// Assert
		DetectionRig.AssertCandidates(expected, result);
	}

	/// <summary>
	/// Verifies, for each of the sixteen subsets of the four drivers, the exact candidates for a plain Linux host with the hint <c>linux</c>: Linux at 75 alone whenever the Linux driver is added, whatever else is, and no candidate without it.
	/// </summary>
	/// <param name="drivers">The drivers that the host adds, comma separated, in the order of the list of the four.</param>
	/// <param name="expected">The expected candidates, as device type and accuracy, comma separated, in order; empty for none.</param>
	/// <returns>A task that completes when the checks are done.</returns>
	[Theory]
	[InlineData("", "")]
	[InlineData("linux", "linux:75")]
	[InlineData("frr", "")]
	[InlineData("vyos", "")]
	[InlineData("nokia", "")]
	[InlineData("linux,frr", "linux:75")]
	[InlineData("linux,vyos", "linux:75")]
	[InlineData("linux,nokia", "linux:75")]
	[InlineData("frr,vyos", "")]
	[InlineData("frr,nokia", "")]
	[InlineData("vyos,nokia", "")]
	[InlineData("linux,frr,vyos", "linux:75")]
	[InlineData("linux,frr,nokia", "linux:75")]
	[InlineData("linux,vyos,nokia", "linux:75")]
	[InlineData("frr,vyos,nokia", "")]
	[InlineData("linux,frr,vyos,nokia", "linux:75")]
	public async Task Detect_APlainLinuxHostWithTheHintLinuxByEverySubsetOfTheDrivers_IsLinuxOnlyWithTheLinuxDriver(string drivers, string expected)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(drivers);
		ArgumentNullException.ThrowIfNull(expected);
		using ServiceProvider host = DetectionRig.HostOf(drivers, out DeviceDriverRegistry registry);

		// Act
		DeviceTypeDetectionResult result = await DetectionRig.DetectAsync(registry, "linux", "linux");

		// Assert
		DetectionRig.AssertCandidates(expected, result);
	}

	/// <summary>
	/// Verifies that a hint is taken with the blanks around it removed: the hint <c>" linux "</c> has the Linux commands sent first like the hint <c>linux</c>, so the VyOS router is VyOS above Linux, and a hint of the same text on a host that did not add the Linux driver is ignored.
	/// </summary>
	/// <param name="drivers">The drivers that the host adds, comma separated, in the order added.</param>
	/// <param name="hint">The hint, with blanks around the device type.</param>
	/// <param name="expected">The expected candidates, as device type and accuracy, comma separated, in order.</param>
	/// <returns>A task that completes when the checks are done.</returns>
	[Theory]
	[InlineData("linux,vyos", " linux ", "vyos:90,linux:75")]
	[InlineData("linux,vyos", "\tlinux", "vyos:90,linux:75")]
	[InlineData("linux,vyos", "linux  ", "vyos:90,linux:75")]
	[InlineData("vyos", " linux ", "vyos:90")]
	public async Task Detect_AHintWithBlanksAroundIt_IsTakenLikeTheHintWithoutThem(string drivers, string hint, string expected)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(drivers);
		ArgumentNullException.ThrowIfNull(hint);
		ArgumentNullException.ThrowIfNull(expected);
		using ServiceProvider host = DetectionRig.HostOf(drivers, out DeviceDriverRegistry registry);

		// Act
		DeviceTypeDetectionResult result = await DetectionRig.DetectAsync(registry, "vyos", hint);

		// Assert
		DetectionRig.AssertCandidates(expected, result);
	}
}
