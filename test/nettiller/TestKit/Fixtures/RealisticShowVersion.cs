// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.Fixtures;

/// <summary>
/// A synthetic Cisco IOS <c>show version</c> listing, written for these tests: every name, number and date in it is invented. It has the line shapes the
/// bundled <c>cisco_ios_show_version</c> template parses, for the tests that prove the parsing end to end.
/// </summary>
internal static class RealisticShowVersion
{
	/// <summary>The expected <c>version</c> column.</summary>
	public const string VERSION = "99.1(2)SYN";

	/// <summary>The expected <c>hostname</c> column.</summary>
	public const string HOSTNAME = "lab-edge-7";

	/// <summary>The expected serial number.</summary>
	public const string SERIAL = "SYN0042LAB7";

	/// <summary>Gets the lines the simulated device prints.</summary>
	public static string[] Lines { get; } =
	[
		"Cisco IOS Software, SYNTH Software (SYNTH-UNIVERSALK9-M), Version 99.1(2)SYN, RELEASE SOFTWARE (fc9)",
		"Compiled Mon 01-Jan-24 08:00 by synthetic-build",
		string.Empty,
		"ROM: SYNTH bootstrap 99.0(1r)",
		string.Empty,
		"lab-edge-7 uptime is 3 weeks, 2 days, 7 hours, 11 minutes",
		"System returned to ROM by reload",
		"System image file is \"flash:synth-universalk9-mz.991-2.SYN.bin\"",
		"Last reload reason: reload",
		string.Empty,
		"cisco SYNTH-4400 (SYNCPU) processor (revision 0x01) with 1048576K bytes of memory.",
		"Processor board ID SYN0042LAB7",
		"4 Gigabit Ethernet interfaces",
		"Base Ethernet MAC Address       : 02:00:5e:00:53:07",
		"Configuration register is 0x2102",
	];
}
