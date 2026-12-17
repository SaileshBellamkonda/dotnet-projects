// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.TestDoubles;

internal static partial class MikroTikCaptures
{
	/// <summary><c>/ip address export verbose</c> (no addresses at that point).</summary>
	public static string IpAddressExportVerbose { get; } =
		"/ip address export verbose\r\n" +
		"\r# 2026-10-31 06:23:39 by RouterOS 7.23.8\r\n" +
		"# system id = XXXXXXXXXXX\r\n" +
		"#\r\n" +
		"\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary><c>/export file=labtest</c>: writes a file on the router and prints nothing.</summary>
	public static string ExportToFile { get; } =
		"/export file=labtest\r\n" +
		"\r\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary><c>/file print without-paging</c> after the export.</summary>
	public static string FilePrint { get; } =
		"/file print without-paging\r\n" +
		"\rColumns: NAME, TYPE, SIZE, LAST-MODIFIED\r\n" +
		"# NAME         TYPE       SIZE  LAST-MODIFIED      \r\n" +
		"0 skins        directory        2026-10-31 06:21:35\r\n" +
		"1 labtest.rsc  script      415  2026-10-31 06:23:41\r\n" +
		"\r\n" +
		"\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary>Output of <c>/ip route print detail</c> up to the pager prompt <c>-- [Q quit|D dump|right]</c> (login <c>admin</c>, 24 x 80).</summary>
	public static string PagedRoutePrintDetail { get; } =
		"/ip route print detail\r[admin@CHR] > /ip route print detail\r\n" +
		"\r\rFlags: D - DYNAMIC; X - DISABLED, I - INACTIVE, A - ACTIVE; \r\n" +
		"\rc - CONNECT, s - STATIC, r - RIP, b - BGP, o - OSPF, i - IS-IS, d - DHCP, v - >\r\n" +
		"\rH - HW-OFFLOADED; + - ECMP \r\n" +
		"\r   DAd   dst-address=0.0.0.0/0 routing-table=main gateway=10.0.2.2 \r\n" +
		"\r         immediate-gw=10.0.2.2%ether1 distance=1 scope=30 target-scope=10 \r\n" +
		"\r         vrf-interface=ether1 \r\n" +
		"\r\r\n" +
		"\r   DAc   dst-address=10.0.2.0/24 routing-table=main gateway=ether1 \r\n" +
		"\r         immediate-gw=ether1 distance=0 scope=10 target-scope=5 \r\n" +
		"\r         local-address=10.0.2.15%ether1 \r\n" +
		"-- [Q quit|D dump|right]\r";

	/// <summary>Reply to <c>q</c> at the pager prompt.</summary>
	public static string PagedRoutePrintDetailAfterQ { get; } =
		"\r\n" +
		"\r\r\r\r[admin@CHR] >                                                                  \r[admin@CHR] > ";

	/// <summary>Output of <c>/export</c> up to the pager prompt (login <c>admin</c>, 24 x 80).</summary>
	public static string PagedExportToPagerPrompt { get; } =
		"/export\r[admin@CHR] > /export\r\n" +
		"\r# 2026-10-31 06:24:29 by RouterOS 7.23.8\r\n" +
		"# system id = XXXXXXXXXXX\r\n" +
		"#\r\n" +
		"/interface ethernet\r\n" +
		"set [ find default-name=ether1 ] disable-running-check=no\r\n" +
		"/ip dhcp-client\r\n" +
		"add interface=ether1 name=client1\r\n" +
		"\r\r\r\r[admin@CHR] >                                                                  \r[admin@CHR] > ";

	/// <summary>Reply to <c>q</c> at the pager prompt of the export.</summary>
	public static string PagedExportAfterQ { get; } = "q";

	/// <summary><c>/system identity print</c> sent after the previous reply to <c>q</c>: the <c>q</c> reached the command line and the next input was rejected.</summary>
	public static string IdentityPrintAfterQAtPrompt { get; } =
		"/system identity print\r[admin@CHR] > q/system identity print\r\n" +
		"\rexpected end of command (line 1 column 2)\r\n" +
		"\r\r\r\r[admin@CHR] >                                                                  \r[admin@CHR] > ";

	/// <summary><c>/export</c>.</summary>
	public static string Export { get; } =
		"/export\r\n" +
		"\r# 2026-10-31 06:25:31 by RouterOS 7.23.8\r\n" +
		"# system id = XXXXXXXXXXX\r\n" +
		"#\r\n" +
		"/interface ethernet\r\n" +
		"set [ find default-name=ether1 ] disable-running-check=no\r\n" +
		"/ip dhcp-client\r\n" +
		"add interface=ether1 name=client1\r\n" +
		"\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary><c>/export terse</c>.</summary>
	public static string ExportTerse { get; } =
		"/export terse\r\n" +
		"\r# 2026-10-31 06:25:33 by RouterOS 7.23.8\r\n" +
		"# system id = XXXXXXXXXXX\r\n" +
		"#\r\n" +
		"/interface ethernet set [ find default-name=ether1 ] disable-running-check=no\r\n" +
		"/ip dhcp-client add interface=ether1 name=client1\r\n" +
		"\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary>First 40 lines of <c>/export verbose</c> (the complete output is about 18 KB of defaults and is not stored).</summary>
	public static string ExportVerboseHead { get; } =
		"/export verbose\r\n" +
		"\r# 2026-10-31 06:25:35 by RouterOS 7.23.8\r\n" +
		"# system id = XXXXXXXXXXX\r\n" +
		"#\r\n" +
		"/interface ethernet\r\n" +
		"set [ find default-name=ether1 ] advertise=10M-baseT-half,10M-baseT-full,100M-baseT-half,100M-baseT-full,1G-baseT-full arp=enabled arp-timeout=auto auto-negotiation=yes cable-settings=default \\\r\n" +
		"    disable-running-check=no disabled=no loop-protect=default loop-protect-disable-time=5m loop-protect-send-interval=5s mac-address=52:54:00:12:34:56 mtu=1500 name=ether1 orig-mac-address=\\\r\n" +
		"    52:54:00:12:34:56 rx-flow-control=off tx-flow-control=off\r\n" +
		"/interface list\r\n" +
		"set [ find name=all ] comment=\"contains all interfaces\" exclude=\"\" include=\"\" name=all\r\n" +
		"set [ find name=none ] comment=\"contains no interfaces\" exclude=\"\" include=\"\" name=none\r\n" +
		"set [ find name=dynamic ] comment=\"contains dynamic interfaces\" exclude=\"\" include=\"\" name=dynamic\r\n" +
		"set [ find name=static ] comment=\"contains static interfaces\" exclude=\"\" include=\"\" name=static\r\n" +
		"/interface lte apn\r\n" +
		"set [ find default=yes ] add-default-route=yes apn=internet authentication=none default-route-distance=2 ip-type=auto name=default use-network-apn=yes use-peer-dns=yes\r\n" +
		"/interface macsec profile\r\n" +
		"set [ find default-name=default ] ciphers=aes-gcm-128 name=default server-priority=10\r\n" +
		"/ip dhcp-client option\r\n" +
		"set clientid_duid code=61 name=clientid_duid value=\"0xff\\$(CLIENT_DUID)\"\r\n" +
		"set clientid code=61 name=clientid value=\"0x01\\$(CLIENT_MAC)\"\r\n" +
		"set hostname code=12 name=hostname value=\"\\$(HOSTNAME)\"\r\n" +
		"/ip hotspot profile\r\n" +
		"set [ find default=yes ] dns-name=\"\" hotspot-address=0.0.0.0 html-directory=hotspot html-directory-override=\"\" http-cookie-lifetime=3d http-proxy=0.0.0.0:0 install-hotspot-queue=no login-by=\\\r\n" +
		"    cookie,http-chap name=default smtp-server=0.0.0.0 split-user-domain=no use-radius=no\r\n" +
		"/ip hotspot user profile\r\n" +
		"set [ find default=yes ] add-mac-cookie=yes address-list=\"\" idle-timeout=none !insert-queue-before keepalive-timeout=2m mac-cookie-timeout=3d name=default !parent-queue !queue-type shared-users=1 \\\r\n" +
		"    status-autorefresh=1m transparent-proxy=no\r\n" +
		"/ip ipsec mode-config\r\n" +
		"set [ find default=yes ] name=request-only responder=no use-responder-dns=exclusively\r\n" +
		"/ip ipsec policy group\r\n" +
		"set [ find default=yes ] name=default\r\n" +
		"/ip ipsec profile\r\n" +
		"set [ find default=yes ] dh-group=modp2048,modp1024 dpd-interval=8s dpd-maximum-failures=4 enc-algorithm=aes-128,3des hash-algorithm=sha1 lifetime=1d name=default nat-traversal=yes ppk=no \\\r\n" +
		"    proposal-check=obey\r\n" +
		"/ip ipsec proposal\r\n" +
		"set [ find default=yes ] auth-algorithms=sha1 disabled=no enc-algorithms=aes-256-cbc,aes-192-cbc,aes-128-cbc lifetime=30m name=default pfs-group=modp1024\r\n" +
		"/ip smb users\r\n" +
		"set [ find default=yes ] disabled=no name=guest read-only=yes\r\n" +
		"/ipv6 dhcp-relay option\r\n" +
		"set client_mac code=79 name=client_mac only-if-mac-available=yes value=\"0x0001\\$(CLIENT_MAC)\"\r\n";

	/// <summary><c>/export show-sensitive</c>.</summary>
	public static string ExportShowSensitive { get; } =
		"/export show-sensitive\r\n" +
		"\r# 2026-10-31 06:25:38 by RouterOS 7.23.8\r\n" +
		"# system id = XXXXXXXXXXX\r\n" +
		"#\r\n" +
		"/interface ethernet\r\n" +
		"set [ find default-name=ether1 ] disable-running-check=no\r\n" +
		"/ip dhcp-client\r\n" +
		"add interface=ether1 name=client1\r\n" +
		"\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary><c>/export hide-sensitive</c>.</summary>
	public static string ExportHideSensitive { get; } =
		"/export hide-sensitive\r\n" +
		"\r# 2026-10-31 06:25:39 by RouterOS 7.23.8\r\n" +
		"# system id = XXXXXXXXXXX\r\n" +
		"#\r\n" +
		"/interface ethernet\r\n" +
		"set [ find default-name=ether1 ] disable-running-check=no\r\n" +
		"/ip dhcp-client\r\n" +
		"add interface=ether1 name=client1\r\n" +
		"\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary><c>/export compact</c>.</summary>
	public static string ExportCompact { get; } =
		"/export compact\r\n" +
		"\r# 2026-10-31 06:25:41 by RouterOS 7.23.8\r\n" +
		"# system id = XXXXXXXXXXX\r\n" +
		"#\r\n" +
		"/interface ethernet\r\n" +
		"set [ find default-name=ether1 ] disable-running-check=no\r\n" +
		"/ip dhcp-client\r\n" +
		"add interface=ether1 name=client1\r\n" +
		"\r\r\r\u001b[9999B[admin@CHR] > ";
}
