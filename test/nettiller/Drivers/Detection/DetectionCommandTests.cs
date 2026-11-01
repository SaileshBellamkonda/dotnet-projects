// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Detection;

/// <summary>
/// Tests of the lines that the detector writes to the device: which commands it sends, in which order, and that it sends none once a greeting at login has named the platform.
/// </summary>
/// <remarks>
/// <para>
/// The candidates alone cannot tell that a command was not sent, so these tests read the lines that the scripted shell was written. They show the cause of the result lists elsewhere: without a hint the run asks <c>show version</c> and stops at 90, so <c>uname -a</c> is never sent to
/// a router; with the hint <c>linux</c> <c>uname -a</c> is sent first and the run goes on to <c>show version</c>; a greeting at login ends the run before any line is written, the setup of a hinted platform included.
/// </para>
/// <para>
/// A command is asked only if a registered signature uses it: a host with the Linux driver alone writes <c>uname -a</c> and no <c>show version</c>, and a host without a vendor driver, whose registry holds the generic platform alone, writes nothing. When the Linux driver and one router
/// driver are added the two commands tie at one signature each and the ordinal order of their text puts <c>show version</c> first.
/// </para>
/// <para>
/// The setup of a hinted platform is sent only when the run goes on: a hint of <c>frr</c> sends <c>terminal length 0</c> before <c>show version</c> to a device that did not greet, and nothing to a device that did. Commands are written one at a time; the lines are listed
/// in order and separated by a semicolon.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DetectionCommandTests
{
	/// <summary>
	/// Verifies, for each row, the exact lines written to the device: each command of the signatures at most once, in the order of the run, the setup of a hinted platform before them, and nothing else.
	/// </summary>
	/// <param name="drivers">The drivers that the host adds, comma separated, in the order added.</param>
	/// <param name="device">The name of the device that answers.</param>
	/// <param name="hint">The device type the caller expects, or an empty text for none.</param>
	/// <param name="expected">The expected lines, separated by semicolons; empty for none.</param>
	/// <returns>A task that completes when the checks are done.</returns>
	[Theory]
	[InlineData("linux,frr,vyos,nokia", "vyos", "", "show version")]
	[InlineData("linux,frr,vyos,nokia", "frr", "", "show version")]
	[InlineData("linux,frr,vyos,nokia", "linux", "", "show version;uname -a")]
	[InlineData("linux,frr,vyos,nokia", "linux", "linux", "uname -a;show version")]
	[InlineData("linux,vyos", "vyos", "", "show version")]
	[InlineData("linux,vyos", "vyos", "linux", "uname -a;show version")]
	[InlineData("linux", "linux", "", "uname -a")]
	[InlineData("linux", "frr", "", "uname -a")]
	[InlineData("", "linux", "", "")]
	[InlineData("linux,frr,vyos,nokia", "vyos-greeting", "", "")]
	[InlineData("linux,frr,vyos,nokia", "vyos-greeting", "linux", "")]
	[InlineData("frr", "frr-greeting", "frr", "")]
	[InlineData("frr", "frr", "frr", "terminal length 0;show version")]
	public async Task Detect_ADevice_WritesOnlyTheCommandsOfTheRunInTheirOrder(string drivers, string device, string hint, string expected)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(drivers);
		ArgumentNullException.ThrowIfNull(device);
		ArgumentNullException.ThrowIfNull(hint);
		ArgumentNullException.ThrowIfNull(expected);
		using ServiceProvider host = DetectionRig.HostOf(drivers, out DeviceDriverRegistry registry);

		// Act
		DetectionRun run = await DetectionRig.RunAsync(registry, device, hint.Length == 0 ? null : hint);

		// Assert
		Assert.Equal(expected, string.Join(';', run.Written));
	}
}
