// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Cisco;

/// <summary>
/// Tests of the <c>ios.last-configuration-change</c> volatile-line rule: the comment line that IOS and IOS XE print near the top of the running configuration with the time (and user) of the last configuration change, or
/// with a note that nothing has changed since the last restart.
/// </summary>
/// <remarks>
/// <para>
/// The rule is exercised twice. It is looked up among the rules of the package by its family and its pattern, built the way the normalizer builds it, and applied to one whole line, so the look-alike lines that another rule drops (the banner, the byte count, the NVRAM comment)
/// are still shown not to match this one. The normalizer is then run on a small configuration, so the drop is shown end to end for the IOS family and its absence for other families. The dates and the users are synthetic or
/// taken from public documentation.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class IosLastConfigurationChangeTests
{
	private static Regex Pattern { get; } = new(
		CiscoConfigData.Rules.Single(static rule => rule.Family == CiscoConfigData.IosFamily && rule.Pattern == CiscoConfigData.IOS_CHANGE_STAMP_PATTERN).Pattern,
		RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
		TimeSpan.FromMilliseconds(500));

	#region Match

	/// <summary>
	/// Verifies that the pattern matches the change comment in each printed form: with and without the user, one- and two-digit days, other zone names and user spellings, trailing white space, a trailing carriage return, and the
	/// no-change sentence.
	/// </summary>
	/// <param name="line">The line.</param>
	[Theory]
	[InlineData("! Last configuration change at 21:10:08 UTC Mon Aug 28 2017")]
	[InlineData("! Last configuration change at 21:25:45 UTC Mon Aug 28 2017")]
	[InlineData("! Last configuration change at 09:36:41 UTC Fri Nov 13 2020")]
	[InlineData("! Last configuration change at 07:09:34 UTC Thu Jul 16 2020 by root")]
	[InlineData("! Last configuration change at 11:54:34 MSD Thu Aug 21 2008 by asmirnov")]
	[InlineData("! Last configuration change at 11:23:54 UTC Tue Feb 17 2023 by admin")]
	[InlineData("! Last configuration change at 03:04:05 UTC Sun Jan 7 2024 by operator")]
	[InlineData("! Last configuration change at 03:04:05 UTC Sun Jan  7 2024")]
	[InlineData("! Last configuration change at 14:30:00 PDT Wed Jun 12 2024 by jane.doe")]
	[InlineData("! Last configuration change at 23:59:59 CEST Sat Dec 31 2022 by svc-netops_01")]
	[InlineData("! Last configuration change at 21:10:08 UTC Mon Aug 28 2017 ")]
	[InlineData("! Last configuration change at 21:10:08 UTC Mon Aug 28 2017\r")]
	[InlineData("! No configuration change since last restart")]
	public void Pattern_WithChangeComment_Matches(string line)
	{
		// Arrange
		Regex pattern = Pattern;

		// Act
		bool matched = pattern.IsMatch(line);

		// Assert
		Assert.True(matched);
	}

	/// <summary>
	/// Verifies that the normalizer drops the change comment from a configuration of the IOS family, and keeps the lines on either side.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	/// <param name="line">The line.</param>
	[Theory]
	[InlineData("cisco_ios", "! Last configuration change at 21:10:08 UTC Mon Aug 28 2017")]
	[InlineData("cisco_xe", "! Last configuration change at 09:36:41 UTC Fri Nov 13 2020")]
	[InlineData("cisco_ios", "! Last configuration change at 07:09:34 UTC Thu Jul 16 2020 by root")]
	[InlineData("cisco_xe", "! Last configuration change at 11:23:54 UTC Tue Feb 17 2023 by admin")]
	[InlineData("cisco_ios", "! Last configuration change at 03:04:05 UTC Sun Jan 7 2024 by operator")]
	[InlineData("cisco_ios", "! Last configuration change at 03:04:05 UTC Sun Jan  7 2024")]
	[InlineData("cisco_ios", "! Last configuration change at 14:30:00 PDT Wed Jun 12 2024 by jane.doe")]
	[InlineData("cisco_xe", "! Last configuration change at 23:59:59 CEST Sat Dec 31 2022 by svc-netops_01")]
	[InlineData("cisco_ios", "! Last configuration change at 21:10:08 UTC Mon Aug 28 2017 ")]
	[InlineData("cisco_ios", "! No configuration change since last restart")]
	[InlineData("cisco_xe", "! No configuration change since last restart")]
	[InlineData(null, "! Last configuration change at 21:10:08 UTC Mon Aug 28 2017")]
	public void Normalize_WithChangeComment_DropsTheLine(string? deviceType, string line)
	{
		// Arrange
		string input = $"hostname r1\n{line}\nend";

		// Act
		string normalized = TestNormalizers.Default.Normalize(input, deviceType);

		// Assert
		Assert.Equal("hostname r1\nend", normalized);
	}

	/// <summary>
	/// Verifies that the change comment is kept for a device type of another family.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	[Theory]
	[InlineData("juniper_junos")]
	[InlineData("cisco_nxos")]
	[InlineData("arista_eos")]
	public void Normalize_WithChangeCommentOnAnotherFamily_KeepsTheLine(string deviceType)
	{
		// Arrange
		const string INPUT = "hostname r1\n! Last configuration change at 21:10:08 UTC Mon Aug 28 2017\nend";

		// Act
		string normalized = TestNormalizers.Default.Normalize(INPUT, deviceType);

		// Assert
		Assert.Equal(INPUT, normalized);
	}

	#endregion

	#region No match

	/// <summary>
	/// Verifies that the pattern does not match the neighbouring header lines, the lines of other platforms, real configuration lines that name the same words, and comments with different keywords.
	/// </summary>
	/// <param name="line">The line.</param>
	[Theory]
	[InlineData("! NVRAM config last updated at 11:54:43 MSD Thu Aug 21 2008 by asmirnov")]
	[InlineData("Current configuration : 121 bytes")]
	[InlineData("Building configuration...")]
	[InlineData("!")]
	[InlineData("!! Last configuration change at 15:52:55 UTC Fri Feb 13 2009 by UNKNOWN")]
	[InlineData("!Running configuration last done at: Wed Oct 12 09:14:54 2022")]
	[InlineData("!Time: Wed Oct 12 13:52:55 2022")]
	[InlineData("clock timezone PST -8")]
	[InlineData("version 16.11")]
	[InlineData(" description Last configuration change at 21:10:08 UTC Mon Aug 28 2017")]
	[InlineData(" remark Last configuration change at 09:36:41 UTC Fri Nov 13 2020")]
	[InlineData("! Last configuration backup taken at 21:10:08 UTC Mon Aug 28 2017")]
	[InlineData("! No configuration change expected during the maintenance window")]
	[InlineData("Current configuration with default configurations exposed : 121 bytes")]
	public void Pattern_WithLookAlikeLine_DoesNotMatch(string line)
	{
		// Arrange
		Regex pattern = Pattern;

		// Act
		bool matched = pattern.IsMatch(line);

		// Assert
		Assert.False(matched);
	}

	#endregion
}
