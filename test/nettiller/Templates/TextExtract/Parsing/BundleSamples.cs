// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract.Parsing;

/// <summary>
/// Small device outputs, written for the tests, for commands that the IOS templates of the Cisco package cover.
/// </summary>
internal static class BundleSamples
{
	/// <summary>The platform of the samples.</summary>
	internal const string PLATFORM = "cisco_ios";

	/// <summary>The command of <see cref="SHOW_VERSION"/>.</summary>
	internal const string VERSION_COMMAND = "show version";

	/// <summary>The command of <see cref="SHOW_IP_INTERFACE"/>.</summary>
	internal const string INTERFACE_COMMAND = "show ip interface";

	/// <summary>The output of <c>show version</c> of a switch: scalar fields, and the list fields hardware, serial and MAC address.</summary>
	internal const string SHOW_VERSION =
		"Cisco IOS Software, C2960X Software (C2960X-UNIVERSALK9-M), Version 15.2(4)E7, RELEASE SOFTWARE (fc2)\n"
		+ "ROM: Bootstrap program is C2960X boot loader\n"
		+ "edge-sw-01 uptime is 3 weeks, 2 days, 4 hours, 17 minutes\n"
		+ "System returned to ROM by power-on\n"
		+ "System image file is \"flash:c2960x-universalk9-mz.152-4.E7.bin\"\n"
		+ "Cisco WS-C2960X-48FPD-L (APM86XXX) processor (revision K0) with 524288K bytes of memory.\n"
		+ "Processor board ID FOC1234X0AB\n"
		+ "Base Ethernet MAC Address       : 00:1A:2B:3C:4D:5E\n"
		+ "Configuration register is 0xF\n";

	/// <summary>The output of <c>show ip interface</c> with two interfaces: the first has two addresses, the second one.</summary>
	internal const string SHOW_IP_INTERFACE =
		"GigabitEthernet0/1 is up, line protocol is up\n"
		+ "  Internet address is 10.1.1.1/24\n"
		+ "  Secondary address 10.2.2.1/24\n"
		+ "  MTU is 1500 bytes\n"
		+ "  Helper address is not set\n"
		+ "Loopback0 is up, line protocol is up\n"
		+ "  Internet address is 192.0.2.1/32\n";
}
