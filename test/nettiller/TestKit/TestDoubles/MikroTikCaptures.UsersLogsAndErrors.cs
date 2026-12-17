// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.TestDoubles;

internal static partial class MikroTikCaptures
{
	/// <summary><c>/user print without-paging</c>.</summary>
	public static string UserPrint { get; } =
		"/user print without-paging\r\n" +
		"\rFlags: E - EXPIRED\r\n" +
		"Columns: NAME, GROUP, LAST-LOGGED-IN, INACTIVITY-POLICY\r\n" +
		"#   NAME   GROUP  LAST-LOGGED-IN       INACTIVITY-POLICY\r\n" +
		";;; system default user\r\n" +
		"0 E admin  full   2026-10-31 06:21:51  none             \r\n" +
		"\r\n" +
		"\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary><c>/user active print without-paging</c>.</summary>
	public static string UserActivePrint { get; } =
		"/user active print without-paging\r\n" +
		"\rColumns: WHEN, NAME, ADDRESS, VIA\r\n" +
		"# WHEN                 NAME   ADDRESS        VIA\r\n" +
		"0 2026-10-31 06:21:52  admin  192.168.127.1  ssh\r\n" +
		"\r\n" +
		"\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary><c>/log print detail without-paging</c>.</summary>
	public static string LogPrintDetail { get; } =
		"/log print detail without-paging\r\n" +
		"\r time=2026-10-31 06:21:38 topics=system,info message=\"router rebooted\" \r\n" +
		"   extra-info=\"\" \r\n" +
		"\r\n" +
		" time=2026-10-31 06:21:39 topics=interface,info message=\"lo link up\" \r\n" +
		"   extra-info=\"\" \r\n" +
		"\r\n" +
		" time=2026-10-31 06:21:39 topics=interface,info \r\n" +
		"   message=\"ether1 link up (speed 1G, full duplex)\" extra-info=\"\" \r\n" +
		"\r\n" +
		" time=2026-10-31 06:21:44 topics=dhcp,info \r\n" +
		"   message=\"client1 on ether1 got IP address 10.0.2.15\" extra-info=\"\" \r\n" +
		"\r\n" +
		" time=2026-10-31 06:21:51 topics=system,info,account \r\n" +
		"   message=\"user admin logged in from 192.168.127.1 via ssh\" \r\n" +
		"   extra-info=\"app=ssh duser=admin outcome=success src=192.168.127.1 \" \r\n" +
		"\r\n" +
		" time=2026-10-31 06:21:52 topics=system,info,account \r\n" +
		"   message=\"user admin logged out from 192.168.127.1 via ssh\" \r\n" +
		"   extra-info=\"app=ssh duser=admin outcome=success src=192.168.127.1 \" \r\n" +
		"\r\n" +
		" time=2026-10-31 06:21:52 topics=system,info,account \r\n" +
		"   message=\"user admin logged in from 192.168.127.1 via ssh\" \r\n" +
		"   extra-info=\"app=ssh duser=admin outcome=success src=192.168.127.1 \" \r\n" +
		"\r\n" +
		"\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary><c>/ping 127.0.0.1 count=2</c>.</summary>
	public static string Ping { get; } =
		"/ping 127.0.0.1 count=2\r\n" +
		"\r  SEQ HOST                                     SIZE TTL TIME       STATUS      \r\n" +
		"    0 127.0.0.1                                  56  64 6ms305us  \r\n" +
		"    1 127.0.0.1                                  56  64 3ms789us  \r\n" +
		"    sent=2 received=2 packet-loss=0% min-rtt=3ms789us avg-rtt=5ms47us \r\n" +
		"   max-rtt=6ms305us \r\n" +
		"\r\n" +
		"\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary><c>/bogus</c>: <c>bad command name</c>.</summary>
	public static string BadCommandName { get; } =
		"/bogus\r\n" +
		"\rbad command name bogus (line 1 column 2)\r\n" +
		"\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary><c>/interface print bogus</c>: <c>bad parameter</c>.</summary>
	public static string BadParameter { get; } =
		"/interface print bogus\r\n" +
		"\rbad parameter bogus (line 1 column 23)\r\n" +
		"\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary><c>/ip address add address=1.2.3.4</c> without the required interface: the device asks <c>interface: </c> and waits for the value on the same line (there is no command prompt).</summary>
	public static string IpAddressAddMissingArgument { get; } =
		"/ip address add address=1.2.3.4\r\n" +
		"\r\r\r\r\u001b[9999Binterface: ";

	/// <summary>The next input line (<c>/ip address add address=notanaddress interface=ether1</c>) sent while the device waited at <c>interface: </c>: it was taken as the value, and the command ended in <c>Script Error: action cancelled</c>.</summary>
	public static string ScriptErrorActionCancelled { get; } =
		"/ip address add address=notanaddress interface=ether1\r\n" +
		"\rScript Error: action cancelled\r\n" +
		"\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary><c>/system identity set name=lab1</c>: the prompt shows the new identity at once.</summary>
	public static string IdentitySet { get; } =
		"/system identity set name=lab1\r\n" +
		"\r\r\r\r\u001b[9999B[admin@lab1] > ";

	/// <summary><c>/system identity print</c> after the identity was set.</summary>
	public static string SystemIdentityPrintAfterSet { get; } =
		"/system identity print\r\n" +
		"\r  name: lab1\r\r\n" +
		"\r\r\r\u001b[9999B[admin@lab1] > ";
}
