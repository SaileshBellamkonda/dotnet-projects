// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Detection;

/// <summary>
/// Tests that a device that only looks like a platform is not detected as it, end to end through the detector: the name of a platform inside a sentence or after blanks, and a reply that reads as an error although it holds a kernel line.
/// </summary>
/// <remarks>
/// The devices are the constructed ones (their names start with <c>constructed-</c>, see <see cref="ShellDevices"/>); the texts are rows of the data tests of the vendor packages that the patterns must refuse. The fingerprints are anchored on the start of a line and on a
/// release, a version or a greeting that only the platform prints, so a text that holds the bare name of the platform does not score; a reply to a command that reads as an error is not judged at all, even if it holds text that a signature would take.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DetectionDecoyTests
{
	/// <summary>
	/// Verifies, for each constructed device, that a host with the drivers named reports no candidate: the word <c>Linux</c> inside a sentence in the reply to <c>uname -a</c>, <c>FRRouting</c> after blanks and inside a sentence, <c>VyOS</c> after blanks and inside a sentence, and a reply to
	/// <c>uname -a</c> that holds a kernel line and an error line, which is not judged.
	/// </summary>
	/// <param name="drivers">The drivers that the host adds, comma separated, in the order added.</param>
	/// <param name="device">The name of the device that answers.</param>
	/// <param name="hint">The device type the caller expects, or an empty text for none.</param>
	/// <returns>A task that completes when the checks are done.</returns>
	[Theory]
	[InlineData("linux", "constructed-decoy-linux", "")]
	[InlineData("linux", "constructed-decoy-linux", "linux")]
	[InlineData("linux,frr,vyos,nokia", "constructed-decoy-linux", "")]
	[InlineData("linux,frr,vyos,nokia", "constructed-decoy-linux", "linux")]
	[InlineData("frr", "constructed-decoy-frr", "")]
	[InlineData("frr", "constructed-decoy-frr", "frr")]
	[InlineData("linux,frr,vyos,nokia", "constructed-decoy-frr", "")]
	[InlineData("vyos", "constructed-decoy-vyos", "")]
	[InlineData("vyos", "constructed-decoy-vyos", "vyos")]
	[InlineData("linux,frr,vyos,nokia", "constructed-decoy-vyos", "")]
	[InlineData("linux", "constructed-error-uname", "")]
	[InlineData("linux", "constructed-error-uname", "linux")]
	[InlineData("linux,frr,vyos,nokia", "constructed-error-uname", "linux")]
	public async Task Detect_ADeviceThatOnlyLooksLikeAPlatform_ReportsNoCandidate(string drivers, string device, string hint)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(drivers);
		ArgumentNullException.ThrowIfNull(device);
		ArgumentNullException.ThrowIfNull(hint);
		using ServiceProvider host = DetectionRig.HostOf(drivers, out DeviceDriverRegistry registry);

		// Act
		DeviceTypeDetectionResult result = await DetectionRig.DetectAsync(registry, device, hint.Length == 0 ? null : hint);

		// Assert
		DetectionRig.AssertCandidates(string.Empty, result);
	}
}
