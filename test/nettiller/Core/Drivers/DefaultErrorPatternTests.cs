// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Table-driven tests of <see cref="DeviceDriver.DefaultErrorPattern"/> over every registered device type (default
/// error patterns per platform).
/// </summary>
/// <remarks>
/// Expectations are keyed by the driver's runtime type, not the device-type key, so an alias or a <c>_ssh</c>/<c>_telnet</c>
/// variant is checked the same as its primary key (the pattern of <c>DeviceDriverCommitSafetyTests.FamilyOf</c>): a new
/// registered type that this table does not recognize fails loudly instead of being silently skipped. The rejection texts
/// are exactly what the scripted transcripts under <c>test/nettiller/Core/TestDoubles</c> print for a
/// <c>RejectedConfig</c> line (or, for a command outside configuration mode, an unknown-command reply), so a change to a
/// pattern or to a transcript's wording that breaks the match is caught here.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DefaultErrorPatternTests
{
	// No platform's default pattern may match a config-mode-entry echo, an IOS syslog line, or ordinary text that merely
	// contains the word "error" without printing it the way a rejection does.
	private static readonly string[] _universalNegatives =
	[
		"Enter configuration commands, one per line.  End with CNTL/Z.\r\n",
		"%LINK-3-UPDOWN: Interface Gi0/1, changed state to up\r\n",
		"No error was found in the running configuration.\r\n",
	];

	/// <summary>Gets one row per registered device type.</summary>
	/// <returns>Every key <see cref="AllDrivers.Registry"/> resolves, aliases and transport variants included.</returns>
	public static TheoryData<string> AllDeviceTypes() => [.. AllDrivers.Registry.DeviceTypes];

	/// <summary>
	/// Verifies that every registered driver's <see cref="DeviceDriver.DefaultErrorPattern"/> compiles as a .NET regular
	/// expression (the same <see cref="RegexOptions.Multiline"/> the sending engine uses, with a match timeout).
	/// </summary>
	[Theory]
	[MemberData(nameof(AllDeviceTypes))]
	public void DefaultErrorPattern_EveryRegisteredDriver_CompilesAsARegularExpression(string deviceType)
	{
		// Arrange
		DeviceDriver driver = AllDrivers.Registry.Resolve(deviceType);
		string pattern = driver.DefaultErrorPattern;

		// Act
		Exception? exception = Record.Exception(() =>
		{
			if (pattern.Length > 0)
			{
				_ = new Regex(pattern, RegexOptions.Multiline, TimeSpan.FromSeconds(1));
			}
		});

		// Assert
		Assert.Null(exception);
	}

	/// <summary>
	/// Verifies that the four platform families whose replies cannot be bound reliably have no default error pattern.
	/// </summary>
	[Theory]
	[InlineData("linux")]
	[InlineData("generic")]
	[InlineData("generic_termserver")]
	[InlineData("terminal_server")]
	public void DefaultErrorPattern_ExcludedPlatformFamilies_IsEmpty(string deviceType)
	{
		// Arrange
		DeviceDriver driver = AllDrivers.Registry.Resolve(deviceType);

		// Act & Assert
		Assert.Empty(driver.DefaultErrorPattern);
	}

	/// <summary>
	/// Verifies, for every registered device type, that a non-empty default pattern matches its own platform's rejection
	/// text and none of that platform's known false positives or the universal ones (a config-mode-entry echo, an IOS
	/// syslog line, ordinary text containing "error").
	/// </summary>
	[Theory]
	[MemberData(nameof(AllDeviceTypes))]
	public void DefaultErrorPattern_EveryRegisteredDriver_MatchesItsOwnRejectionAndNoFalsePositive(string deviceType)
	{
		// Arrange
		DeviceDriver driver = AllDrivers.Registry.Resolve(deviceType);
		string pattern = driver.DefaultErrorPattern;
		(string[] positives, string[] negatives) = ExpectationsFor(driver);

		if (pattern.Length == 0)
		{
			// Covered by DefaultErrorPattern_ExcludedPlatformFamilies_IsEmpty: nothing to match here.
			Assert.Empty(positives);
			return;
		}

		Regex regex = new(pattern, RegexOptions.Multiline, TimeSpan.FromSeconds(1));

		// Act & Assert
		foreach (string positive in positives)
		{
			Assert.True(regex.IsMatch(positive), $"{driver.GetType().Name}: expected DefaultErrorPattern '{pattern}' to match '{positive}'.");
		}

		foreach (string negative in negatives.Concat(_universalNegatives))
		{
			Assert.False(regex.IsMatch(negative), $"{driver.GetType().Name}: DefaultErrorPattern '{pattern}' must not match '{negative}'.");
		}
	}

	// The exact rejection text of each scripted transcript (test/nettiller/Core/TestDoubles), for a RejectedConfig line
	// unless noted. A driver type this switch does not recognize throws, so a new registered driver is caught here
	// instead of silently skipping the check.
	private static (string[] Positives, string[] Negatives) ExpectationsFor(DeviceDriver driver) => driver switch
	{
		// HuaweiScript.cs: the reply to a line the CLI does not recognize (a caret under the fault, then the Error: line) and the reply of a rejected commit. Never the Warning: and Info: lines, which are notices and questions: the effect of the terminal
		// setup, the question of a save and its result.
		_ when driver.Platform.Name is "huawei" or "huawei_vrpv8" => (
			[
				"                     ^\r\nError: Unrecognized command found at '^' position.\r\n",
				"Error: The commit was refused.\r\n",
			],
			[
				"Warning: The current configuration will be written to the device.\r\n",
				"Info: The configuration takes effect on the current user terminal interface only.\r\n",
				"Continue? [Y/N]:",
				"Info: The running configuration was saved.\r\n",
			]),

		// VyosCaptures.SET_BOGUS_PATH and SET_SNMP_UNDER_SYSTEM: the replies a real VyOS 2026.03 printed for a rejected set (also VyosScript's RejectedConfig reply). The default pattern is built from captured
		// replies only, so the older "Invalid command: [...]" form, which no capture holds, is not matched. Never a line VyOS accepts silently, the warning of a successful commit, the unsaved-changes warning, the refusal to exit, or the first line of
		// a configuration.
		_ when driver.Platform.Name == "vyos" => (
			[
				VyosCaptures.SET_BOGUS_PATH,
				VyosCaptures.SET_SNMP_UNDER_SYSTEM,
				"  Set failed\r\n",
				"  Configuration path: interfaces ethernet [eth9] is not valid\r\n",
			],
			[
				"Cannot exit: configuration modified.\r\n",
				VyosCaptures.SET_ACCEPTED,
				VyosCaptures.CONFIGURE,
				VyosCaptures.COMMIT_WITH_WARNING,
				VyosCaptures.COMPARE_CLEAN,
				VyosCaptures.EXIT_AFTER_COMMIT,
				VyosCaptures.SHOW_LLDP_NOT_CONFIGURED,
				"interfaces {\r\n",
				"set interfaces ethernet eth0 description 'Set failed'\r\n",
				"set interfaces ethernet eth0 description \"Configuration path: [x] is not valid\"\r\n",
			]),

		// NokiaSrlScript.cs (RejectedConfig, an unknown command, FailCommits); the texts were captured from SR Linux 26.7.2 on 2026-10-09 (NokiaSrlCaptures.SetParsingError, CommitFailed). Never the commit and discard
		// successes, the "is not empty" notice, or the "!!!" comment line that opens the configuration.
		_ when driver.Platform.Name == "nokia_srl" => (
			[
				"Parsing error: Unknown token 'bogus-path'. Options are ['!!', '!!!', '#', '>']\r\n",
				"Error in /network-instance[name=default]/interface[name=ethernet-1/1.0]:\r\n",
				"Error: Commit failed\r\n",
			],
			[
				"All changes have been committed. Starting new transaction.\r\n",
				"Nothing to commit. Starting new transaction.\r\n",
				"All changes have been discarded. Starting new transaction.\r\n",
				"Candidate 'private-admin' is not empty\r\n",
				"    !!! ACL rules allowing incoming tcp/57411 for the eda-discovery grpc server\r\n",
			]),

		// FrrScript.cs (unknown line, RejectedConfig). All four texts were captured from FRR 10.7.1 ("Unknown command" and "Can't find interface" on 2026-10-09; "Command incomplete" and "Ambiguous command" on 2026-10-24, from a live node). Never the configured-interface note, the banner complaint, or the write memory note.
		_ when driver.Platform.Name == "frr" => (
			[
				"% Unknown command: bogus command\r\n",
				"% Command incomplete: ip route\r\n",
				"% Ambiguous command: ip r\r\n",
				"% Can't find interface eth9\r\n",
			],
			[
				"% Configuration applied with notes:\r\nNo changes found to be committed!\r\n",
				"% Can't open configuration file /etc/frr/vtysh.conf due to 'No such file or directory'.\r\n",
				"Note: this version of vtysh never writes vtysh.conf\r\n",
			]),
		// JunosScript.cs:31 (unknown command), 256 (syntax error, RejectCompare), 328 (a failed commit check-out).
		_ when driver.Platform.Name == "juniper_junos" => (
			[
				"unknown command.\r\n",
				"syntax error.\r\n\r\n",
				"error: configuration check-out failed: (missing mandatory statement)\r\n\r\n",
			],
			["[edit]\r\n", "load complete\r\n"]),

		// PanosScript.cs:162 (command mode), 185 (RejectDiff), 205 (RejectedConfig).
		_ when driver.Platform.Name == "paloalto_panos" => (["Invalid syntax.\r\n", "Unknown command: eth1/1\r\n"], ["Config reverted\r\n"]),

		// CiscoIosScript.cs:103: the rejection a scripted IOS device prints for a rejected line (also the reply of IOS XE and the wireless controller). Never the banner, the save progress, a success marker, or a configuration
		// line that merely contains a percent sign.
		_ when driver.Platform.Name == "cisco_ios" => (
			[
				"% Invalid input detected at '^' marker.\r\n",
				"  % Incomplete command.\r\n",
				"% Ambiguous command:  \"sh\"\r\n",
			],
			[
				"Building configuration...\r\n",
				"[OK]\r\n",
				"Destination filename [startup-config]?\r\n",
				" description 100% Invalid input detected\r\n",
				"%SYS-5-CONFIG_I: Configured from console by admin on vty0\r\n",
			]),

		// NxosScript.cs: the rejection a scripted switch prints for a rejected line. Never the progress bar and the success texts of the save, which hold a percent sign or the word copy, the line that opens the
		// configuration mode, the failure of the enable secret, or a configuration line that merely contains a percent sign.
		_ when driver.Platform.Name == "cisco_nxos" => (
			["% Invalid command at '^' marker.\r\n"],
			[
				"[########################################] 100%\r\n",
				"Copy complete, now saving to disk (please wait)...\r\n",
				"Copy complete.\r\n",
				"Authentication failed\r\n",
				" description 100% Invalid command\r\n",
			]),

		// EosScript.cs (EOS does not append "detected at '^' marker." or a trailing period). Never the two messages of the setup, the success text of the save, the failure of the enable secret, or a configuration
		// line that merely contains a percent sign.
		_ when driver.Platform.Name == "arista_eos" => (
			["% Invalid input\r\n"],
			[
				"Width set to 511 characters\r\n",
				"Pagination disabled.\r\n",
				"Copy completed successfully.\r\n",
				"% Bad secret\r\n",
				" description 100% Invalid input\r\n",
			]),

		// XrScript.cs: the rejection a scripted IOS XR device prints for a rejected line. The commit failure and the replace refusal are the reply of the commit, which the commit's own patterns judge; the questions of the
		// commit and of the exit, and the line with the time, are not rejections.
		_ when driver.Platform.Name == "cisco_xr" => (
			[
				"% Invalid input detected at '^' marker.\r\n",
				"  % Incomplete command.\r\n",
				"% Ambiguous command:  \"sh\"\r\n",
			],
			[
				"% Failed to commit one or more configuration items during a pseudo-atomic operation.\r\n",
				"% Commit replace aborted.\r\n",
				"Mon Jan  1 00:00:00.000 UTC\r\n",
				"Uncommitted changes found, commit them before exiting(yes/no/cancel)? [cancel]:",
				"This commit will replace or remove the entire running configuration. This operation can be service affecting. Do you wish to proceed? [no]:",
				" description 100% Invalid input detected\r\n",
			]),

		// AsaScript.cs: the rejection a scripted ASA prints for a rejected line, with the ERROR: that starts the line. Never the access denial of a failed enable, the progress and result of a save, a configuration line, or
		// the word inside a line.
		_ when driver.Platform.Name == "cisco_asa" => (
			[
				"ERROR: % Invalid input detected at '^' marker.\r\n",
				"  ERROR: Command authorization failed\r\n",
			],
			[
				"Access denied\r\n",
				"Building configuration...\r\n",
				"Cryptochecksum: 7a4d9b1c 8c1e2f3d 5b6a7c8d 9e0f1a2b \r\n",
				"[OK]\r\n",
				"note: ERROR: inside a line\r\n",
			]),

		// FortinetScript.cs:185 (abort outside a block), 199/211 (RejectedConfig / an unknown sub-table).
		_ when driver.Platform.Name == "fortinet" => (
			["command parse error before 'abort'\r\n", "Command fail. Return code -61\r\n"],
			["set output standard\r\n"]),

		// LinuxShellScript.cs:216 and the generic driver (which serves the terminal-server keys too): unbounded false-positive risk, so DefaultErrorPattern stays empty.
		_ when driver is GenericDriver || driver.Platform.Name is "linux" or "endpoint_only" => ([], []),

		// MikroTikCaptures: the plain lines RouterOS 7.23.8 printed for a command it rejected (no code; the prompt follows), and the notice of the device that no capture shows as a rejection. Never a line of a listing, the
		// header of an export, or the words of a rejection inside a comment of an export.
		_ when driver.Platform.Name == "mikrotik_routeros" => (
			[
				"bad command name bogus (line 1 column 2)\r\n",
				"bad parameter bogus (line 1 column 23)\r\n",
				"no such item\r\n",
				"expected end of command (line 1 column 2)\r\n",
				"Script Error: action cancelled\r\n",
			],
			[
				"  name: CHR\r\n",
				"# 2026-10-31 06:25:31 by RouterOS 7.23.8\r\n",
				"/ip firewall filter add chain=input comment=\"no such item\"\r\n",
			]),

		_ => throw new InvalidOperationException(
			$"No DefaultErrorPattern expectation is registered for driver type '{driver.GetType().Name}'. Add one to DefaultErrorPatternTests.ExpectationsFor instead of leaving a new driver unchecked."),
	};
}
