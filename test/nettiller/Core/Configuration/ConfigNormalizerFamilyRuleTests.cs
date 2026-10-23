// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Configuration;

/// <summary>
/// Tests of the volatile-line rule of a config family (<see cref="FamilyVolatileLineRule"/>) in the normalizer of a container whose built-in volatile-line rules were taken out: the rule applies to the device types that resolve to its
/// family and to the device types that resolve to <see cref="ConfigFamilyId.All"/>, and to no device type of another family, whether or not the built-in patterns are in force.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConfigNormalizerFamilyRuleTests
{
	private const string STAMP_LINE = "probe-stamp 17";

	private const string UPTIME_LINE = "! System uptime is 3 weeks, 1 day";

	private const string TEXT = "hostname r1\n" + UPTIME_LINE + "\nprobe-stamp 17\nend";

	private const string TEXT_WITHOUT_THE_STAMP = "hostname r1\n" + UPTIME_LINE + "\nend";

	/// <summary>
	/// Verifies, with the group of the built-in volatile-line rules taken out (the uptime comment, the one line a built-in pattern drops, stays in every text), that the rule of a family drops its line for the device types of the family (a
	/// name and a prefix that were switched to it) and for the device types that resolve to the family that applies every pattern (a null, blank or unknown name, and a platform that applies every family), and leaves the text of every device
	/// type of another family as it is: the families are resolved while the built-in patterns are out, so the rule does not reach a device type that the table sends to another family.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	/// <param name="dropped"><see langword="true"/> when the rule applies to the device type.</param>
	[Theory]
	[InlineData("probe_device", true)]
	[InlineData("PROBE_DEVICE", true)]
	[InlineData("probe_lab", true)]
	[InlineData(null, true)]
	[InlineData("", true)]
	[InlineData("   ", true)]
	[InlineData("something_new", true)]
	[InlineData("generic", true)]
	[InlineData("generic_termserver", true)]
	[InlineData("unknown_serial", true)]
	[InlineData("side_device", false)]
	[InlineData("side_lab", false)]
	[InlineData(ProbeDevices.OTHER_FAMILY, false)]
	[InlineData(ProbeDevices.NO_FAMILY, false)]
	public void Normalize_WithTheBuiltInRulesTakenOut_AppliesTheRuleOfAFamilyToItsOwnDeviceTypesAndToEveryFamily(string? deviceType, bool dropped)
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureDrivers(static drivers => drivers.AddProbeDevices()).ConfigureConfigRules(static rules => rules
			.RemoveBuiltInVolatileLineRules()
			.AddConfigFamilyName("probe_device", ConfigFamilyId.FromName("probe_os"))
			.AddConfigFamilyPrefix("probe_", ConfigFamilyId.FromName("probe_os"))
			.AddConfigFamilyName("side_device", ConfigFamilyId.FromName("side_os"))
			.AddConfigFamilyPrefix("side_", ConfigFamilyId.FromName("side_os"))
			.AddFamilyVolatileLineRule(new FamilyVolatileLineRule(ConfigFamilyId.FromName("probe_os"), "^probe-stamp \\d+$")));
		using ServiceProvider provider = services.BuildServiceProvider();
		ConfigNormalizer normalizer = provider.GetRequiredService<ConfigNormalizer>();

		// Act
		string normalized = normalizer.Normalize(TEXT, deviceType);
		bool volatileLine = normalizer.IsVolatileLine(STAMP_LINE, deviceType);

		// Assert
		Assert.Equal(dropped ? TEXT_WITHOUT_THE_STAMP : TEXT, normalized);
		Assert.Equal(dropped, volatileLine);
	}
}
