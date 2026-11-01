// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Detection;

/// <summary>
/// Tests of two specific fingerprints that score the same accuracy: the candidates are listed in the order of their device types, the result reports a tie, and a host that added only one of the two drivers reports that platform alone and no tie.
/// </summary>
/// <remarks>
/// The device is the constructed probe whose login text holds the greeting of VyOS and the greeting of FRRouting; no capture of a real device scores two platforms alike. Whichever of the two drivers is added first, and with the Linux and Nokia drivers added around them or not,
/// <c>frr</c> is listed before <c>vyos</c>, because equal accuracies are ordered by name and not by registration.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DetectionTieTests
{
	/// <summary>
	/// Verifies, for each subset of the drivers, the candidates and the tie of the device whose login text holds two greetings: both platforms at 90 in the order of the names for every order of registration, a tie reported for them, one platform alone without a tie, and
	/// no candidate when neither of the two drivers is added.
	/// </summary>
	/// <param name="drivers">The drivers that the host adds, comma separated, in the order added.</param>
	/// <param name="expected">The expected candidates, as device type and accuracy, comma separated, in order; empty for none.</param>
	/// <param name="isTie">Whether the result reports a tie.</param>
	/// <returns>A task that completes when the checks are done.</returns>
	[Theory]
	[InlineData("frr,vyos", "frr:90,vyos:90", true)]
	[InlineData("vyos,frr", "frr:90,vyos:90", true)]
	[InlineData("linux,vyos,frr", "frr:90,vyos:90", true)]
	[InlineData("vyos,nokia,linux,frr", "frr:90,vyos:90", true)]
	[InlineData("frr,vyos,nokia", "frr:90,vyos:90", true)]
	[InlineData("vyos", "vyos:90", false)]
	[InlineData("frr", "frr:90", false)]
	[InlineData("linux,nokia", "", false)]
	public async Task Detect_ALoginTextWithTheGreetingOfTwoPlatforms_ListsThemInTheOrderOfTheNamesWhateverTheOrderOfRegistration(string drivers, string expected, bool isTie)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(drivers);
		ArgumentNullException.ThrowIfNull(expected);
		using ServiceProvider host = DetectionRig.HostOf(drivers, out DeviceDriverRegistry registry);

		// Act
		DeviceTypeDetectionResult result = await DetectionRig.DetectAsync(registry, "constructed-two-greetings", null);

		// Assert
		DetectionRig.AssertCandidates(expected, result);
		Assert.Equal(isTie, result.IsTie);
	}
}
