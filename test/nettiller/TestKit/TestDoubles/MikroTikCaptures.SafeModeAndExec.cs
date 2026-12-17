// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.TestDoubles;

internal static partial class MikroTikCaptures
{
	/// <summary>Ctrl-X (<c>0x18</c>) sent at the prompt: the router takes a Safe Mode session and the prompt carries <c>&lt;SAFE&gt;</c>.</summary>
	public static string SafeModeEnter { get; } =
		"\r\n" +
		"Taking Safe Mode session... Success!\r\n" +
		"\r\u001b[9999B\r\r\r\r\u001b[9999B[admin@CHR] <SAFE> \u001b[c";

	/// <summary><c>/system identity print</c> in Safe Mode.</summary>
	public static string SafeModeIdentityPrint { get; } =
		"/system identity print\r\n" +
		"\r  name: CHR\r\r\n" +
		"\r\r\r\u001b[9999B[admin@CHR] <SAFE> ";

	/// <summary>Ctrl-X sent again: the router releases Safe Mode and the normal prompt returns.</summary>
	public static string SafeModeLeave { get; } =
		"\r\n" +
		"Releasing Safe Mode... Success!\r\n" +
		"\r\u001b[9999B\r\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary>Standard output of <c>/system resource print</c> run as an SSH exec request without a terminal (exit status 0, also for a failed command; standard error is empty).</summary>
	public static string ExecSystemResourcePrint { get; } =
		"                   uptime: 5m23s                                     \r\n" +
		"                  version: 7.23.8 (long-term)                        \r\n" +
		"               build-time: 2026-10-08 09:46:16                       \r\n" +
		"         factory-software: 7.1                                       \r\n" +
		"              free-memory: 295.1MiB                                  \r\n" +
		"             total-memory: 512.0MiB                                  \r\n" +
		"                      cpu: QEMU                                      \r\n" +
		"                cpu-count: 4                                         \r\n" +
		"            cpu-frequency: 4008MHz                                   \r\n" +
		"                 cpu-load: 3%                                        \r\n" +
		"           free-hdd-space: 69.2MiB                                   \r\n" +
		"          total-hdd-space: 89.2MiB                                   \r\n" +
		"  write-sect-since-reboot: 2312                                      \r\n" +
		"         write-sect-total: 2312                                      \r\n" +
		"        architecture-name: x86_64                                    \r\n" +
		"               board-name: CHR QEMU Standard PC (i440FX + PIIX, 1996)\r\n" +
		"                 platform: MikroTik                                  \r\n" +
		"\r\n";

	/// <summary>Standard output of <c>/system identity print</c> run as an SSH exec request without a terminal (exit status 0, also for a failed command; standard error is empty).</summary>
	public static string ExecSystemIdentityPrint { get; } =
		"  name: CHR\r\n" +
		"\r\n";

	/// <summary>Standard output of <c>/interface print terse without-paging</c> run as an SSH exec request without a terminal (exit status 0, also for a failed command; standard error is empty).</summary>
	public static string ExecInterfacePrintTerse { get; } =
		"0 R name=ether1 default-name=ether1 type=ether mtu=1500 actual-mtu=1500 vrf=main mac-address=52:54:00:12:34:56 last-link-up-time=2026-10-31 06:21:39 link-downs=0\r\n" +
		"1 R name=lo type=loopback mtu=65536 actual-mtu=65536 vrf=main mac-address=00:00:00:00:00:00 last-link-up-time=2026-10-31 06:21:38 link-downs=0\r\n" +
		"\r\n";

	/// <summary>Standard output of <c>/export</c> run as an SSH exec request without a terminal (exit status 0, also for a failed command; standard error is empty).</summary>
	public static string ExecExport { get; } =
		"# 2026-10-31 06:26:53 by RouterOS 7.23.8\r\n" +
		"# system id = XXXXXXXXXXX\r\n" +
		"#\r\n" +
		"/interface ethernet\r\n" +
		"set [ find default-name=ether1 ] disable-running-check=no\r\n" +
		"/ip dhcp-client\r\n" +
		"add interface=ether1 name=client1\r\n";

	/// <summary>Standard output of <c>/bogus</c> run as an SSH exec request without a terminal (exit status 0, also for a failed command; standard error is empty).</summary>
	public static string ExecBadCommandName { get; } = "bad command name bogus (line 1 column 2)\n";
}
