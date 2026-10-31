// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Cisco;

/// <summary>
/// Tests of the <c>iosxr.last-configuration-change</c> volatile-line rule: the comment line, marked with two exclamation marks, that IOS XR prints near the top of the running configuration with the time and the user of the
/// last configuration change.
/// </summary>
/// <remarks>
/// <para>
/// The rule is exercised twice. It is looked up among the rules of the package by its family and its pattern, built the way the normalizer builds it, and applied to one whole line, so the look-alike lines of other platforms and of other rules (the IOS form with one exclamation mark,
/// the banner, the byte count, the NVRAM comment, the NX-OS header comments) are still shown not to match this one. The normalizer is then run on a small configuration, so the drop is shown end to end for the IOS XR family
/// and its absence for other families. The dates and the users are synthetic or taken from public documentation.
/// </para>
/// <para>
/// IOS XR has no "no configuration change since last restart" form, so that sentence is not matched by this rule, with either one or two exclamation marks.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class IosXrLastConfigurationChangeTests
{
	private static Regex Pattern { get; } = new(
		CiscoConfigData.Rules.Single(static rule => rule.Family == CiscoConfigData.IosXrFamily && rule.Pattern == CiscoConfigData.IOS_XR_CHANGE_STAMP_PATTERN).Pattern,
		RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
		TimeSpan.FromMilliseconds(500));

	#region Match

	/// <summary>
	/// Verifies that the pattern matches the change comment in each printed form: the user as an account name, as <c>UNKNOWN</c> and as the <c>&lt;removed&gt;</c> placeholder of the sanitized output, zero-padded days, month names
	/// spelled out in full, other zone names and user spellings, leading and trailing white space, and a trailing carriage return.
	/// </summary>
	/// <param name="line">The line.</param>
	[Theory]
	[InlineData("!! Last configuration change at 11:05:38 UTC Mon May 02 2005 by cisco")]
	[InlineData("!! Last configuration change at 11:05:38 UTC Mon May 02 2005 by <removed>")]
	[InlineData("!! Last configuration change at 16:52:49 UTC Sun March 10 2004 by cisco")]
	[InlineData("!! Last configuration change at 15:52:55 UTC Fri Feb 13 2009 by UNKNOWN")]
	[InlineData("!! Last configuration change at 18:17:00 UTC Thu May 16 2009 by lab")]
	[InlineData("!! Last configuration change at 00:00:00 UTC Sun Jan 01 2023 by admin")]
	[InlineData("!! Last configuration change at 23:59:59 CEST Sat Dec 31 2022 by svc-netops_01")]
	[InlineData("!! Last configuration change at 14:30:00 PDT Wed Jun 12 2024 by jane.doe")]
	[InlineData("!! Last configuration change at 09:05:07 UTC Tue Sep 09 2025 by <removed>")]
	[InlineData("!! Last configuration change at 12:00:00 UTC Mon October 07 2024 by UNKNOWN")]
	[InlineData("!! Last configuration change at 12:00:00 UTC Mon September 30 2024 by lab")]
	[InlineData("!! Last configuration change at 12:00:00 UTC Wed February 14 2024 by lab")]
	[InlineData("!! Last configuration change at 08:15:30 MSD Thu Aug 21 2008 by noc.user@corp")]
	[InlineData("  !! Last configuration change at 11:05:38 UTC Mon May 02 2005 by cisco")]
	[InlineData("\t!! Last configuration change at 11:05:38 UTC Mon May 02 2005 by cisco")]
	[InlineData("!! Last configuration change at 11:05:38 UTC Mon May 02 2005 by cisco ")]
	[InlineData("!! Last configuration change at 11:05:38 UTC Mon May 02 2005 by cisco\t")]
	[InlineData("!! Last configuration change at 11:05:38 UTC Mon May 02 2005 by cisco\r")]
	[InlineData("  !! Last configuration change at 11:05:38 UTC Mon May 02 2005 by cisco  ")]
	[InlineData("!! Last configuration change at Mon Dec 14 05:20:47 2026 by netops")]
	[InlineData("!! Last configuration change at Fri Dec  4 23:00:01 2026 by netops")]
	[InlineData("!! Last configuration change at Sun January 03 00:00:00 2027 by UNKNOWN")]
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
	/// Verifies that the normalizer drops the change comment from a configuration of the IOS XR family, and keeps the lines on either side.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	/// <param name="line">The line.</param>
	[Theory]
	[InlineData("cisco_xr", "!! Last configuration change at 11:05:38 UTC Mon May 02 2005 by cisco")]
	[InlineData("cisco_xr", "!! Last configuration change at 11:05:38 UTC Mon May 02 2005 by <removed>")]
	[InlineData("cisco_xr", "!! Last configuration change at 16:52:49 UTC Sun March 10 2004 by cisco")]
	[InlineData("cisco_xr", "!! Last configuration change at 15:52:55 UTC Fri Feb 13 2009 by UNKNOWN")]
	[InlineData("cisco_xr", "!! Last configuration change at 18:17:00 UTC Thu May 16 2009 by lab")]
	[InlineData("cisco_xr", "!! Last configuration change at 00:00:00 UTC Sun Jan 01 2023 by admin")]
	[InlineData("cisco_xr", "!! Last configuration change at 14:30:00 PDT Wed Jun 12 2024 by jane.doe")]
	[InlineData("cisco_xr", "!! Last configuration change at 23:59:59 CEST Sat Dec 31 2022 by svc-netops_01")]
	[InlineData("cisco_xr", "!! Last configuration change at 12:00:00 UTC Mon October 07 2024 by UNKNOWN")]
	[InlineData("cisco_xr", "!! Last configuration change at 11:05:38 UTC Mon May 02 2005 by cisco ")]
	[InlineData("cisco_xr", "!! Last configuration change at Mon Dec 14 05:20:47 2026 by netops")]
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
	[InlineData("cisco_ios")]
	[InlineData("cisco_xe")]
	[InlineData("cisco_nxos")]
	[InlineData("arista_eos")]
	[InlineData("juniper_junos")]
	public void Normalize_WithChangeCommentOnAnotherFamily_KeepsTheLine(string deviceType)
	{
		// Arrange
		const string INPUT = "hostname r1\n!! Last configuration change at 11:05:38 UTC Mon May 02 2005 by cisco\nend";

		// Act
		string normalized = TestNormalizers.Default.Normalize(INPUT, deviceType);

		// Assert
		Assert.Equal(INPUT, normalized);
	}

	/// <summary>
	/// Verifies that the IOS and IOS XE forms of the comment, which are marked with one exclamation mark and have a no-change sentence that IOS XR does not print, are kept for the IOS XR family: the pattern that drops them
	/// belongs to the IOS family only.
	/// </summary>
	/// <param name="line">The line.</param>
	[Theory]
	[InlineData("! Last configuration change at 21:10:08 UTC Mon Aug 28 2017")]
	[InlineData("! Last configuration change at 07:09:34 UTC Thu Jul 16 2020 by root")]
	[InlineData("! No configuration change since last restart")]
	public void Normalize_WithIosChangeCommentOnIosXr_KeepsTheLine(string line)
	{
		// Arrange
		string input = $"hostname r1\n{line}\nend";

		// Act
		string normalized = TestNormalizers.Default.Normalize(input, "cisco_xr");

		// Assert
		Assert.Equal(input, normalized);
	}

	#endregion

	#region No match

	/// <summary>
	/// Verifies that the pattern does not match the IOS and IOS XE forms with one exclamation mark, the NX-OS header comments, the neighbouring header lines, real configuration lines that name the same words, comments with
	/// different keywords, and malformed variants of the change comment (a missing user, a different marker, a missing zone, an unknown weekday or month, a short year, a day that is not zero-padded).
	/// </summary>
	/// <param name="line">The line.</param>
	[Theory]
	[InlineData("! Last configuration change at 21:10:08 UTC Mon Aug 28 2017")]
	[InlineData("! Last configuration change at 07:09:34 UTC Thu Jul 16 2020 by root")]
	[InlineData("! Last configuration change at 03:04:05 UTC Sun Jan 7 2024 by operator")]
	[InlineData("! Last configuration change at 03:04:05 UTC Sun Jan  7 2024")]
	[InlineData("! Last configuration change at 21:10:08 UTC Mon Aug 28 2017 ")]
	[InlineData("! No configuration change since last restart")]
	[InlineData("!! No configuration change since last restart")]
	[InlineData("! NVRAM config last updated at 11:54:43 MSD Thu Aug 21 2008 by asmirnov")]
	[InlineData("Current configuration : 121 bytes")]
	[InlineData("Building configuration...")]
	[InlineData("!")]
	[InlineData("!!")]
	[InlineData("!Command: show running-config sanitized")]
	[InlineData("!Running configuration last done at: Wed Oct 12 09:14:54 2022")]
	[InlineData("!Time: Wed Oct 12 13:52:55 2022")]
	[InlineData("clock timezone PST -8")]
	[InlineData("version 16.11")]
	[InlineData(" description Last configuration change at 11:05:38 UTC Mon May 02 2005 by cisco")]
	[InlineData(" remark Last configuration change at 09:36:41 UTC Fri Nov 13 2020")]
	[InlineData("!! Last configuration backup taken at 11:05:38 UTC Mon May 02 2005 by cisco")]
	[InlineData("!! Last configuration changed at 11:05:38 UTC Mon May 02 2005 by cisco")]
	[InlineData("Current configuration with default configurations exposed : 121 bytes")]
	[InlineData("!! Last configuration change at 11:05:38 UTC Mon May 02 2005")]
	[InlineData("!! Last configuration change at 11:05:38 UTC Mon May 02 2005 by")]
	[InlineData("!! Last configuration change at 11:05:38 UTC Mon May 02 2005 by ")]
	[InlineData("!!! Last configuration change at 11:05:38 UTC Mon May 02 2005 by cisco")]
	[InlineData("!!Last configuration change at 11:05:38 UTC Mon May 02 2005 by cisco")]
	[InlineData("x !! Last configuration change at 11:05:38 UTC Mon May 02 2005 by cisco")]
	[InlineData("!! Last configuration change at 1:05:38 UTC Mon May 02 2005 by cisco")]
	[InlineData("!! Last configuration change at 11:05 UTC Mon May 02 2005 by cisco")]
	[InlineData("!! Last configuration change at 11:05:38 Mon May 02 2005 by cisco")]
	[InlineData("!! Last configuration change at 11:05:38 UTC Xyz May 02 2005 by cisco")]
	[InlineData("!! Last configuration change at 11:05:38 UTC Mon Foo 02 2005 by cisco")]
	[InlineData("!! Last configuration change at 11:05:38 UTC Mon May 02 05 by cisco")]
	[InlineData("!! Last configuration change at 11:05:38 UTC Mon May 2 2005 by cisco")]
	[InlineData("!! Last configuration change at Mon Dec 14 05:20:47 2026")]
	[InlineData("!! Last configuration change at Mon Dec 14 05:20:47 UTC 2026 by netops")]
	[InlineData("!! Last configuration change at Mon Dec 14 2026 by netops")]
	[InlineData("")]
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
