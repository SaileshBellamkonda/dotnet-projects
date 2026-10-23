// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Configuration;

/// <summary>
/// Tests of the per-device-type patterns of <see cref="ConfigNormalizer"/> when several entries of the options name the same device type apart from its case and the white space around it: the patterns of all of them apply, and a name that carries a protocol suffix is another device type.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConfigNormalizerSharedKeyTests
{
	private const string TEXT = "! first 1\n! second 2\n! third 3\nkeep";

	private static ConfigNormalizerOptions OptionsWithoutBuiltIns()
	{
		ConfigNormalizerOptions options = new() { UseBuiltInPatterns = false };
		options.AdditionalPatternsByDeviceType["acme_os"] = [@"^! first \d+$"];
		options.AdditionalPatternsByDeviceType["  ACME_OS"] = [@"^! second \d+$"];
		options.AdditionalPatternsByDeviceType["Acme_Os  "] = [@"^! third \d+$"];
		return options;
	}

	/// <summary>
	/// Verifies that the patterns of the entries that name one device type apart from its case and the white space around it are all applied to that device type, in whichever form the device type is asked for.
	/// </summary>
	/// <param name="deviceType">The device type of the read.</param>
	[Theory]
	[InlineData("acme_os")]
	[InlineData("ACME_OS")]
	[InlineData("  acme_os ")]
	public void Normalize_EntriesThatShareADeviceType_ApplyAllTheirPatterns(string deviceType)
	{
		// Arrange
		ConfigNormalizer normalizer = new(OptionsWithoutBuiltIns());

		// Act
		string normalized = normalizer.Normalize(TEXT, deviceType);

		// Assert
		Assert.Equal("keep", normalized);
	}

	/// <summary>
	/// Verifies that the patterns of the shared device type apply to no other device type, and that the test of a single line agrees with the normalization.
	/// </summary>
	[Fact]
	public void Normalize_EntriesThatShareADeviceType_LeaveOtherDeviceTypesAlone()
	{
		// Arrange
		ConfigNormalizer normalizer = new(OptionsWithoutBuiltIns());

		// Act
		string other = normalizer.Normalize(TEXT, "cisco_ios");
		string none = normalizer.Normalize(TEXT);

		// Assert
		Assert.Equal(TEXT, other);
		Assert.Equal(TEXT, none);
		Assert.True(normalizer.IsVolatileLine("! first 1", "ACME_OS"));
		Assert.False(normalizer.IsVolatileLine("! first 1", "acme_os_ssh"));
		Assert.Equal(TEXT, normalizer.Normalize(TEXT, "acme_os_telnet"));
		Assert.True(normalizer.IsVolatileLine("! second 2", "acme_os"));
		Assert.True(normalizer.IsVolatileLine("! third 3", "acme_os"));
		Assert.False(normalizer.IsVolatileLine("! second 2", "cisco_ios"));
	}
}
