// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Cisco;

/// <summary>
/// Tests of the exact line shapes that each volatile-line rule of the Cisco families drops or keeps, run through the normalizer of a host that added the default drivers: the words and punctuation that must be present, what may vary, the look-alike
/// lines that must survive, and the scope of each rule to the device types of its family.
/// </summary>
/// <remarks>
/// <para>
/// Every row is a device type, a line and whether the normalizer drops the line; there is one table, and one theory, for each of the four config families (IOS, IOS XR, NX-OS and ASA). All matching is case-insensitive over one whole line, leading white space is always allowed, and trailing white space is trimmed before the rules run. The dates and the user are
/// synthetic. A row that looks like it should be dropped but is kept (a date outside its range is dropped, a date in another order is kept) records how strict the rule is today. The second table has one row for each rule: the real output line that it was derived from, a
/// look-alike that must survive, and a device type of another family that must keep the line, while a device type that is not named (<see langword="null"/>) applies every family. Every expectation is a fixed literal.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CiscoPatternRowsTests
{
	/// <summary>One row of the rule table: a rule, a device type of its family, a line it must drop, a line it must keep, and a device type of another family that must keep the dropped line.</summary>
	/// <param name="RuleName">The name of the rule, as the label of the row.</param>
	/// <param name="DeviceType">A device type of the family of the rule.</param>
	/// <param name="Dropped">A line taken from real device output that the rule must drop.</param>
	/// <param name="Kept">A look-alike line that must survive.</param>
	/// <param name="OtherDeviceType">A device type of another family that must keep <paramref name="Dropped"/>.</param>
	private sealed record PatternCase(string RuleName, string DeviceType, string Dropped, string Kept, string OtherDeviceType);

	private static readonly (string DeviceType, string Line, bool Dropped)[] _iosRows =
	[
		// ios.building-configuration: the words and exactly three dots, on IOS and IOS XR only.
		("cisco_ios", "Building configuration...", true),
		("cisco_xr", "Building configuration...", true),
		("cisco_ios", "  Building configuration...", true),
		("cisco_ios", "BUILDING CONFIGURATION...", true),
		("cisco_ios", "Building configuration", false),
		("cisco_ios", "Building configuration..", false),
		("cisco_ios", "Building configuration....", false),
		("cisco_ios", "Building configuration...x", false),
		("cisco_nxos", "Building configuration...", false),
		("juniper_junos", "Building configuration...", false),

		// ios.current-configuration-bytes: the words, a colon, a number of bytes, and nothing more, on IOS only.
		("cisco_ios", "Current configuration : 1764 bytes", true),
		("cisco_ios", "Current configuration: 1764 bytes", true),
		("cisco_ios", "Current configuration :1764 bytes", true),
		("cisco_ios", "Current configuration:1764 bytes", true),
		("cisco_xe", "Current configuration : 1764 bytes", true),
		("cisco_ios", "  Current configuration : 1764 bytes", true),
		("cisco_ios", "CURRENT CONFIGURATION : 1764 BYTES", true),
		("cisco_ios", "Current configuration:", false),
		("cisco_ios", "Current configuration : 1764 bytes total", false),
		("cisco_ios", "Current configuration : x bytes", false),
		("cisco_ios", "Current configuration : bytes", false),
		("cisco_xr", "Current configuration : 1764 bytes", false),
		("cisco_nxos", "Current configuration : 1764 bytes", false),

		// ios.using-bytes: the memory status line, with an optional comma tail, on IOS only.
		("cisco_ios", "Using 12345 out of 262136 bytes", true),
		("cisco_ios", "Using 12345 out of 262136 bytes, uncompressed size = 98765 bytes", true),
		("cisco_ios", "  Using 1 out of 2 bytes", true),
		("cisco_ios", "Using x of y bytes", false),
		("cisco_ios", "Using abc out of def bytes", false),
		("cisco_ios", "Using 12345 of 262136 bytes", false),
		("cisco_ios", "Using ssh version 2", false),
		("cisco_xr", "Using 12345 out of 262136 bytes", false),

		// ios.last-configuration-change: one or two exclamation marks, then either of the two sentences, on IOS and IOS XR.
		("cisco_ios", "! Last configuration change at 00:00:00 UTC Tue Jan  1 2030", true),
		("cisco_ios", "!! Last configuration change at 00:00:00 UTC Tue Jan  1 2030 by backupsvc", false),
		("cisco_xr", "!! Last configuration change at 00:00:00 UTC Tue Jan 01 2030 by backupsvc", true),
		("cisco_xr", "! Last configuration change at 00:00:00 UTC Tue Jan  1 2030", false),
		("cisco_ios", "! No configuration change since last restart", true),
		("cisco_ios", "!! No configuration change since last restart", false),
		("cisco_ios", "! No configuration change since last restart at 00:00:00 UTC", false),
		("cisco_ios", "! Last configuration change", false),
		("cisco_ios", "!!! Last configuration change at 00:00:00 UTC Tue Jan  1 2030", false),
		("cisco_ios", "! Last configuration backup is elsewhere", false),
		("cisco_nxos", "! Last configuration change at 00:00:00 UTC Tue Jan  1 2030", false),

		// ios.nvram-last-updated: the comment of the last write to the stored configuration, on IOS only.
		("cisco_ios", "! NVRAM config last updated at 00:00:00 UTC Tue Jan  1 2030 by backupsvc", true),
		("cisco_ioswlc", "! NVRAM config last updated at 00:00:00 UTC Tue Jan  1 2030", true),
		("cisco_ios", "!NVRAM config last updated at 00:00:00 UTC", true),
		("cisco_xr", "! NVRAM config last updated at 00:00:00 UTC", false),
		("cisco_ios", "! NVRAM config last updated", false),
		("cisco_ios", "! NVRAM size 2048K", false),

		// ios.ntp-clock-period: the line and one number, on IOS only.
		("cisco_ios", "ntp clock-period 17179869", true),
		("cisco_xe", "ntp clock-period 1", true),
		("cisco_ios", "  ntp clock-period 17179869", true),
		("cisco_ios", "ntp clock-period abc", false),
		("cisco_ios", "ntp clock-period", false),
		("cisco_ios", "ntp clock-period 17179869 extra", false),
		("cisco_xr", "ntp clock-period 17179869", false),
		("cisco_ios", "ntp server 10.0.0.1", false),

		// the header comments of EOS carry a space after the exclamation mark and belong to an EOS rule: an IOS keeps them.
		("cisco_ios", "! Time: Tue Jan  1 00:00:00 2030", false),
		("cisco_ios", "! Command: show running-config", false),
	];

	private static readonly (string DeviceType, string Line, bool Dropped)[] _iosXrRows =
	[
		// iosxr.timestamp-line: a whole line of weekday, month, day, time with an optional fraction, and a zone word; no range is checked.
		("cisco_xr", "Mon Jan  1 00:00:00.000 UTC", true),
		("cisco_xr", "Mon Jan 1 00:00:00 UTC", true),
		("cisco_xr", "Tue Dec 31 23:59:59.999 CEST", true),
		("cisco_xr", "Wed Feb  2 02:02:02 GMT+01:00", true),
		("cisco_xr", "Thu Mar  3 03:03:03.5 +0100", true),
		("cisco_xr", "Fri Apr  4 04:04:04 UTC-5", true),
		("cisco_xr", "Sat May  5 05:05:05 +05:30", true),
		("cisco_xr", "Mon Dec 99 99:99:99.999 UTC", true),
		("cisco_xr", "Xyz Jan  1 00:00:00 UTC", false),
		("cisco_xr", "Mon Xyz  1 00:00:00 UTC", false),
		("cisco_xr", "Mon Jan 100 00:00:00 UTC", false),
		("cisco_xr", "Mon Jan  1 00:00:00", false),
		("cisco_xr", "Mon Jan  1 2030 00:00:00 UTC", false),
		("cisco_xr", "00:00:00 Mon Jan  1 UTC", false),
		("cisco_xr", "!! Mon Jan  1 00:00:00 UTC", false),
		("cisco_xr", "Mon Jan  1 00:00:00 UTC trailing", false),
		("cisco_xr", "Mon Jan  1 00:00:00,000 UTC", false),
		("cisco_ios", "Mon Jan  1 00:00:00.000 UTC", false),
	];

	private static readonly (string DeviceType, string Line, bool Dropped)[] _nxosRows =
	[
		// nxos.command-header: no space after the exclamation mark.
		("cisco_nxos", "!Command: show running-config", true),
		("cisco_nxos", "!Command:", true),
		("cisco_nxos", "! Command: show running-config", false),
		("cisco_nxos", "!Commands follow", false),
		("cisco_ios", "!Command: show running-config", false),

		// nxos.time-header: no space after the exclamation mark.
		("cisco_nxos", "!Time: Tue Jan  1 00:00:00 2030", true),
		("cisco_nxos", "! Time: Tue Jan  1 00:00:00 2030", false),
		("cisco_nxos", "!Timeout 5", false),
		("cisco_ios", "!Time: Tue Jan  1 00:00:00 2030", false),

		// nxos.running-configuration-last-done: the colon is required.
		("cisco_nxos", "!Running configuration last done at: Tue Jan  1 00:00:00 2030", true),
		("cisco_nxos", "!Running configuration last done at Tue Jan  1 00:00:00 2030", false),
		("cisco_nxos", "!Running on N9K", false),

		// nxos.startup-config-saved: the colon is required.
		("cisco_nxos", "!Startup config saved at: Tue Jan  1 00:00:00 2030", true),
		("cisco_nxos", "!Startup config saved at Tue Jan  1 00:00:00 2030", false),
		("cisco_nxos", "!Startup", false),
	];

	private static readonly (string DeviceType, string Line, bool Dropped)[] _asaRows =
	[
		// asa.saved: the marker line and nothing more.
		("cisco_asa", ": Saved", true),
		("cisco_asa", ":Saved", false),
		("cisco_asa", ": Saved by backupsvc", false),
		("cisco_ios", ": Saved", false),
		// asa.written-by: the sentence, with or without text after white space.
		("cisco_asa", ": Written by backupsvc at 00:00:00.000 UTC Tue Jan  1 2030", true),
		("cisco_asa", ": Written by", true),
		("cisco_asa", ": Written byx", false),
		("cisco_asa", ":Written by backupsvc", false),
		("cisco_asa", ": Serial Number: ABC123", false),
		// asa.cryptochecksum: hexadecimal digits directly after the colon and nothing more.
		("cisco_asa", "Cryptochecksum:0123456789abcdef0123456789abcdef", true),
		("cisco_asa", "Cryptochecksum:a", true),
		("cisco_asa", "Cryptochecksum: 0123456789abcdef0123456789abcdef", false),
		("cisco_asa", "Cryptochecksum:xyz", false),
		("cisco_asa", "Cryptochecksum:0123abcd trailing", false),
		("cisco_ios", "Cryptochecksum:0123456789abcdef0123456789abcdef", false),
	];

	private static readonly PatternCase[] _table =
	[
		new("ios.building-configuration", "cisco_ios", "Building configuration...", "Building configuration for interface Gi0/1", "juniper_junos"),
		new("ios.building-configuration", "cisco_xr", "Building configuration...", "Building the lab", "juniper_junos"),
		new("ios.current-configuration-bytes", "cisco_xe", "Current configuration : 19796 bytes", "Current configuration : see below", "juniper_junos"),
		new("ios.using-bytes", "cisco_ios", "Using 12345 out of 262136 bytes", "Using ssh version 2", "juniper_junos"),
		new("ios.last-configuration-change", "cisco_ios", "! Last configuration change at 00:00:00 UTC Tue Jan  1 2030 by backupsvc", "! Last configuration backup is elsewhere", "juniper_junos"),
		new("ios.last-configuration-change", "cisco_ios", "! No configuration change since last restart", "! Configuration is managed", "juniper_junos"),
		new("iosxr.last-configuration-change", "cisco_xr", "!! Last configuration change at 00:00:00 UTC Tue Jan 01 2030 by backupsvc", "!! IOS XR Configuration version = 6.2.1.08I", "juniper_junos"),
		new("ios.nvram-last-updated", "cisco_ioswlc", "! NVRAM config last updated at 00:00:00 UTC Tue Jan  1 2030 by backupsvc", "! NVRAM size 2048K", "juniper_junos"),
		new("ios.ntp-clock-period", "cisco_ios", "ntp clock-period 17179869", "ntp server 10.0.0.1", "juniper_junos"),
		new("iosxr.timestamp-line", "cisco_xr", "Mon Jan  1 00:00:00.000 UTC", "!! IOS XR Configuration version = 6.2.1.08I", "juniper_junos"),
		new("nxos.command-header", "cisco_nxos", "!Command: show running-config", "!Commands follow", "juniper_junos"),
		new("nxos.time-header", "cisco_nxos", "!Time: Tue Jan  1 00:00:00 2030", "!Timeout 5", "juniper_junos"),
		new("nxos.running-configuration-last-done", "cisco_nxos", "!Running configuration last done at: Tue Jan  1 00:00:00 2030", "!Running on N9K", "juniper_junos"),
		new("nxos.startup-config-saved", "cisco_nxos", "!Startup config saved at: Tue Jan  1 00:00:00 2030", "!Startup", "juniper_junos"),
		new("asa.saved", "cisco_asa", ": Saved", ": Hardware:   ASA5512, 4096 MB RAM", "cisco_ios"),
		new("asa.written-by", "cisco_asa", ": Written by backupsvc at 00:00:00.000 UTC Tue Jan  1 2030", ": Serial Number: ABC123", "cisco_ios"),
		new("asa.cryptochecksum", "cisco_asa", "Cryptochecksum:0123456789abcdef0123456789abcdef", "crypto isakmp enable outside", "cisco_ios"),
	];

	/// <summary>Gets one row per line of the shape table of the IOS family: the device type, the line, and whether it is dropped.</summary>
	/// <returns>The rows.</returns>
	public static TheoryData<string, string, bool> IosRows() => Rows(_iosRows);

	/// <summary>Gets one row per line of the shape table of the IOS XR family: the device type, the line, and whether it is dropped.</summary>
	/// <returns>The rows.</returns>
	public static TheoryData<string, string, bool> IosXrRows() => Rows(_iosXrRows);

	/// <summary>Gets one row per line of the shape table of the NX-OS family: the device type, the line, and whether it is dropped.</summary>
	/// <returns>The rows.</returns>
	public static TheoryData<string, string, bool> NxosRows() => Rows(_nxosRows);

	/// <summary>Gets one row per line of the shape table of the ASA family: the device type, the line, and whether it is dropped.</summary>
	/// <returns>The rows.</returns>
	public static TheoryData<string, string, bool> AsaRows() => Rows(_asaRows);

	/// <summary>Gets rows of rule name, device type, and the line the rule must drop.</summary>
	/// <returns>The rows.</returns>
	public static TheoryData<string, string, string> DropCases()
	{
		TheoryData<string, string, string> rows = [];
		foreach (PatternCase row in _table)
		{
			rows.Add(row.RuleName, row.DeviceType, row.Dropped);
		}

		return rows;
	}

	/// <summary>Gets rows of rule name, device type, and the look-alike line the rule must keep.</summary>
	/// <returns>The rows.</returns>
	public static TheoryData<string, string, string> KeepCases()
	{
		TheoryData<string, string, string> rows = [];
		foreach (PatternCase row in _table)
		{
			rows.Add(row.RuleName, row.DeviceType, row.Kept);
		}

		return rows;
	}

	/// <summary>Gets rows of rule name, the line to drop, and a device type of another family that must keep it.</summary>
	/// <returns>The rows.</returns>
	public static TheoryData<string, string, string> ScopeCases()
	{
		TheoryData<string, string, string> rows = [];
		foreach (PatternCase row in _table)
		{
			rows.Add(row.RuleName, row.Dropped, row.OtherDeviceType);
		}

		return rows;
	}

	private static TheoryData<string, string, bool> Rows((string DeviceType, string Line, bool Dropped)[] table)
	{
		TheoryData<string, string, bool> rows = [];
		foreach ((string deviceType, string line, bool dropped) in table)
		{
			rows.Add(deviceType, line, dropped);
		}

		return rows;
	}

	#region Shapes

	/// <summary>
	/// Verifies, for each line of the shape table of the IOS family, that the normalizer drops it or keeps it as the row says, with one ordinary line on either side that is never touched.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	/// <param name="line">The line.</param>
	/// <param name="dropped">Whether the line is dropped.</param>
	[Theory]
	[MemberData(nameof(IosRows))]
	public void Normalize_IosRuleShapes_DropsOrKeeps(string deviceType, string line, bool dropped)
	{
		// Arrange
		string input = $"hostname r1\n{line}\nend";

		// Act
		string normalized = TestNormalizers.Default.Normalize(input, deviceType);

		// Assert
		Assert.Equal(dropped ? "hostname r1\nend" : input, normalized);
	}

	/// <summary>
	/// Verifies, for each line of the shape table of the IOS XR family, that the normalizer drops it or keeps it as the row says, with one ordinary line on either side that is never touched.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	/// <param name="line">The line.</param>
	/// <param name="dropped">Whether the line is dropped.</param>
	[Theory]
	[MemberData(nameof(IosXrRows))]
	public void Normalize_IosXrRuleShapes_DropsOrKeeps(string deviceType, string line, bool dropped)
	{
		// Arrange
		string input = $"hostname r1\n{line}\nend";

		// Act
		string normalized = TestNormalizers.Default.Normalize(input, deviceType);

		// Assert
		Assert.Equal(dropped ? "hostname r1\nend" : input, normalized);
	}

	/// <summary>
	/// Verifies, for each line of the shape table of the NX-OS family, that the normalizer drops it or keeps it as the row says, with one ordinary line on either side that is never touched.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	/// <param name="line">The line.</param>
	/// <param name="dropped">Whether the line is dropped.</param>
	[Theory]
	[MemberData(nameof(NxosRows))]
	public void Normalize_NxosRuleShapes_DropsOrKeeps(string deviceType, string line, bool dropped)
	{
		// Arrange
		string input = $"hostname r1\n{line}\nend";

		// Act
		string normalized = TestNormalizers.Default.Normalize(input, deviceType);

		// Assert
		Assert.Equal(dropped ? "hostname r1\nend" : input, normalized);
	}

	/// <summary>
	/// Verifies, for each line of the shape table of the ASA family, that the normalizer drops it or keeps it as the row says, with one ordinary line on either side that is never touched.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	/// <param name="line">The line.</param>
	/// <param name="dropped">Whether the line is dropped.</param>
	[Theory]
	[MemberData(nameof(AsaRows))]
	public void Normalize_AsaRuleShapes_DropsOrKeeps(string deviceType, string line, bool dropped)
	{
		// Arrange
		string input = $"hostname r1\n{line}\nend";

		// Act
		string normalized = TestNormalizers.Default.Normalize(input, deviceType);

		// Assert
		Assert.Equal(dropped ? "hostname r1\nend" : input, normalized);
	}

	/// <summary>
	/// Verifies that the rule of the time line of IOS XR has no notion of context: the line is dropped inside a banner as well. This pins the present behaviour.
	/// </summary>
	[Fact]
	public void Normalize_XrTimeLineInsideABanner_IsDroppedToo()
	{
		// Arrange
		const string INPUT = "banner motd ^C\nMon Jan  1 00:00:00 UTC\n^C";

		// Act
		string normalized = TestNormalizers.Default.Normalize(INPUT, "cisco_xr");

		// Assert
		Assert.Equal("banner motd ^C\n^C", normalized);
	}

	/// <summary>
	/// Verifies that the header comment of NX-OS that repeats the command is a volatile line for the NX-OS device type, and that the line is dropped from a configuration of a device type that is not named, which applies every family.
	/// </summary>
	[Fact]
	public void IsVolatileLine_NxosCommandHeader_IsTrueForNxosAndDroppedForAnUnnamedDeviceType()
	{
		// Arrange
		const string INPUT = "hostname r1\n!Command: show running-config\nend";

		// Act
		bool volatileLine = TestNormalizers.Default.IsVolatileLine("!Command: show running-config", "cisco_nxos");
		string normalized = TestNormalizers.Default.Normalize(INPUT, null);

		// Assert
		Assert.True(volatileLine);
		Assert.Equal("hostname r1\nend", normalized);
	}

	#endregion

	#region Table

	/// <summary>
	/// Verifies that the rule drops the real output line it was derived from when the device type belongs to its family.
	/// </summary>
	/// <param name="ruleName">The name of the rule.</param>
	/// <param name="deviceType">The device type.</param>
	/// <param name="dropped">The line that the rule drops.</param>
	[Theory]
	[MemberData(nameof(DropCases))]
	public void Normalize_CiscoRule_DropsTheDocumentedLine(string ruleName, string deviceType, string dropped)
	{
		// Arrange
		Assert.False(string.IsNullOrEmpty(ruleName));
		string input = $"hostname r1\n{dropped}\nend";

		// Act
		string normalized = TestNormalizers.Default.Normalize(input, deviceType);

		// Assert
		Assert.Equal("hostname r1\nend", normalized);
	}

	/// <summary>
	/// Verifies that a look-alike line is not dropped.
	/// </summary>
	/// <param name="ruleName">The name of the rule.</param>
	/// <param name="deviceType">The device type.</param>
	/// <param name="kept">The look-alike line.</param>
	[Theory]
	[MemberData(nameof(KeepCases))]
	public void Normalize_CiscoRule_KeepsTheLookAlikeLine(string ruleName, string deviceType, string kept)
	{
		// Arrange
		Assert.False(string.IsNullOrEmpty(ruleName));
		string input = $"hostname r1\n{kept}\nend";

		// Act
		string normalized = TestNormalizers.Default.Normalize(input, deviceType);

		// Assert
		Assert.Equal(input, normalized);
	}

	/// <summary>
	/// Verifies that a rule that is scoped to one platform family leaves the line alone for another family, and that an unknown (null) device type applies every family.
	/// </summary>
	/// <param name="ruleName">The name of the rule.</param>
	/// <param name="dropped">The line that the rule drops.</param>
	/// <param name="otherDeviceType">A device type of another family.</param>
	[Theory]
	[MemberData(nameof(ScopeCases))]
	public void Normalize_CiscoRule_AppliesOnlyToItsFamilyOrToUnknownDeviceTypes(string ruleName, string dropped, string otherDeviceType)
	{
		// Arrange
		Assert.False(string.IsNullOrEmpty(ruleName));
		string input = $"hostname r1\n{dropped}\nend";

		// Act
		string otherFamily = TestNormalizers.Default.Normalize(input, otherDeviceType);
		string unknown = TestNormalizers.Default.Normalize(input, null);

		// Assert
		Assert.Equal(input, otherFamily);
		Assert.Equal("hostname r1\nend", unknown);
	}

	#endregion

	#region Coverage

	/// <summary>
	/// Verifies that every rule of the Cisco families has at least one row in the table whose dropped line it matches, so a new rule cannot ship untested.
	/// </summary>
	[Fact]
	public void CiscoRules_EveryRuleMatchesTheDroppedLineOfATableRow()
	{
		// Arrange
		Regex[] expressions = [.. CiscoConfigData.Rules.Select(static rule => new Regex(rule.Pattern, RegexOptions.CultureInvariant | RegexOptions.NonBacktracking, TimeSpan.FromMilliseconds(500)))];

		// Act
		int unmatched = expressions.Count(expression => !_table.Any(row => expression.IsMatch(row.Dropped)));

		// Assert
		Assert.Equal(0, unmatched);
		Assert.Equal(16, expressions.Length);
	}

	#endregion
}
