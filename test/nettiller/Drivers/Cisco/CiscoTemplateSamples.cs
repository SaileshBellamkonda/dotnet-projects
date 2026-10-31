// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

// ----------------------------------------------------------------------------------
// Third-party content, not covered by the MIT License above
//
// Parts:      the lines of the four device outputs (_iosLines, _xrLines, _nxosLines, _asaLines) and the first
//             record list of each sample
// Source:     ntc-templates v9.3.0, tests/ (https://github.com/networktocode/ntc-templates)
// Copyright:  2015 Jason Edelman <jason@networktocode.com>, Network to Code, LLC
// License:    Apache License, Version 2.0 (http://www.apache.org/licenses/LICENSE-2.0)
// Changes:    the outputs are written as C# string literals, their text unchanged; the record lists restate the
//             reference YAML of the same fixtures
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Cisco;

/// <summary>
/// The four real device outputs that the tests of the Cisco template packs parse, one for each platform, with the records that the packs parse them to, as fixed literals.
/// </summary>
/// <remarks>
/// <para>
/// Each output is a fixture of the curated conformance set of the template engine (the platform of the fixture, its command and its raw file), copied here so that the tests of this package do not depend on the files of another test project. The records are written
/// as lines: a text column is <c>name=value</c>, a list column is <c>name[]=first|second</c>, text columns first and then list columns, each group in ordinal order of the column name, which is the lower-case name of the field.
/// </para>
/// </remarks>
internal static class CiscoTemplateSamples
{
	private static readonly string[] _iosLines =
	[
		"Number of APs: 1",
		"",
		"AP Name                            Slots    AP Model  Ethernet MAC    Radio MAC       Location                          Country     IP Address                                 State         ",
		"-------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------",
		"device-name                         2      9120AXI   0000.0000.000a  000a.000a.0000  default location                  US          1.1.1.1                            Registered",
	];

	private static readonly string[] _xrLines =
	[
		"Tue Sep 10 11:01:51.930 UTC",
		"Cisco IOS XR Software, Version 6.5.1",
		"Copyright (c) 2013-2018 by Cisco Systems, Inc.",
		"",
		"Build Information:",
		" Built By     : ahoang",
		" Built On     : Wed Aug  8 17:29:38 PDT 2018",
		" Built Host   : iox-ucs-019",
		" Workspace    : /auto/srcarchive17/prod/6.5.1/xrv9k/ws",
		" Version      : 6.5.1",
		" Location     : /opt/cisco/XR/packages/",
		"",
		"cisco IOS-XRv 9000 () processor",
		"System uptime is 1 minute",
	];

	private static readonly string[] _nxosLines =
	[
		"PIM Neighbor Status for VRF \"default\"",
		"Neighbor        Interface            Uptime    Expires   DR       Bidir-  BFD    ECMP Redirect",
		"                                                         Priority Capable State     Capable",
		"192.0.2.2       Ethernet1/1.10       1w1d      00:01:17  1        no     n/a     no",
		"",
		"PIM Neighbor Status for VRF \"red\"",
		"Neighbor        Interface            Uptime    Expires   DR       Bidir-  BFD    ECMP Redirect",
		"                                                         Priority Capable State     Capable",
		"192.0.2.3       Ethernet1/1.20       1w1d      00:01:33  1        no     n/a     no",
		"",
	];

	private static readonly string[] _asaLines =
	[
		"Failover On",
		"Failover unit Primary",
		"Failover LAN Interface: failover GigabitEthernet0/4 (up)",
		"Reconnect timeout 0:00:00",
		"Unit Poll frequency 1 seconds, holdtime 15 seconds",
		"Interface Poll frequency 5 seconds, holdtime 25 seconds",
		"Interface Policy 1",
		"Monitored Interfaces 3 of 1049 maximum",
		"MAC Address Move Notification Interval not set",
		"Version: Ours 98.1(1)86, Mate 98.1(1)86",
		"Serial Number: Ours JAF1610APKQ, Mate JAF1610ALGM",
		"Last Failover at: 12:52:34 UTC Apr 26 2017",
		"This host: Primary - Active",
		"Active time: 87 (sec)",
		"slot 0: ASA5585-SSP-10 hw/sw rev (2.0/98.1(1)86) status (Up Sys)",
		"Interface inside (10.86.118.1): Normal (Monitored)",
		"Interface outside (192.168.77.1): No Link (Waiting)",
		"Interface dmz (192.168.67.1): No Link (Waiting)",
		"slot 1: empty",
		"slot 1: empty",
		"Other host: Secondary - Standby Ready",
		"Active time: 0 (sec)",
		"slot 0: ASA5585-SSP-10 hw/sw rev (2.0/98.1(1)86) status (Up Sys)",
		"Interface inside (10.86.118.2): Normal (Waiting)",
		"Interface outside (192.168.77.2): No Link (Waiting)",
		"Interface dmz (192.168.67.2): No Link (Waiting)",
		"slot 1: empty",
		"slot 1: empty",
		" ",
		"Stateful Failover Logical Update Statistics",
		"Link : failover GigabitEthernet0/4 (up)",
		"Stateful Obj xmit xerr rcv rerr",
		"General 22 0 6 0",
		"sys cmd 6 0 6 0",
		"up time 0 0 0 0",
		"RPC services 0 0 0 0",
		"TCP conn 0 0 0 0",
		"UDP conn 0 0 0 0",
		"ARP tbl 14 0 0 0",
		"Xlate_Timeout 0 0 0 0",
		"IPv6 ND tbl 0 0 0 0",
		"VPN IKEv1 SA 0 0 0 0",
		"VPN IKEv1 P2 0 0 0 0",
		"VPN IKEv2 SA 0 0 0 0",
		"VPN IKEv2 P2 0 0 0 0",
		"VPN CTCP upd 0 0 0 0",
		"VPN SDI upd 0 0 0 0",
		"VPN DHCP upd 0 0 0 0",
		"SIP Session 0 0 0 0",
		"SIP Tx 0 0 0 0",
		"SIP Pinhole 0 0 0 0",
		"Route Session 0 0 0 0",
		"Router ID 1 0 0 0",
		"User-Identity 1 0 0 0",
		"CTS SGTNAME 0 0 0 0",
		"CTS PAC 0 0 0 0",
		"TrustSec-SXP 0 0 0 0",
		"IPv6 Route 0 0 0 0",
		"STS Table 0 0 0 0",
		" ",
		"Logical Update Queue Information",
		"Cur Max Total",
		"Recv Q: 0 5 6",
		"Xmit Q: 0 27 86",
	];

	/// <summary>Gets the sample of the IOS pack: the output of <c>show ap summary</c> and its 1 record.</summary>
	internal static CiscoTemplateSample Ios { get; } = new(
		"ios",
		"cisco_ios",
		"show ap summary",
		OutputOf(_iosLines),
		[
			["ap_model=9120AXI", "ap_name=device-name", "country=US", "ip_address=1.1.1.1", "location=default location", "mac_address=0000.0000.000a", "radio_mac=000a.000a.0000", "regulatory_domain=", "slot=2", "state=Registered"],
		],
		"cisco_ios_show_ap_summary",
		"""
		textextract 1

		field AP_COUNT `\d+`

		at-end discard

		state Start
			match `Number\s+of\s+APs:\s+{{AP_COUNT}}\s*$` then emit
		""",
		[
			["ap_count=1"],
		]);

	/// <summary>Gets the sample of the IOS XR pack: the output of <c>show version</c> and its 1 record.</summary>
	internal static CiscoTemplateSample Xr { get; } = new(
		"xr",
		"cisco_xr",
		"show version",
		OutputOf(_xrLines),
		[
			["build_host=iox-ucs-019", "hardware=IOS-XRv 9000", "label=", "location=/opt/cisco/XR/packages/", "uptime=1 minute", "version=6.5.1"],
		],
		"cisco_xr_show_version",
		"""
		textextract 1

		field RELEASE `\S+`

		at-end discard

		state Start
			match `Cisco\s+IOS\s+XR\s+Software,\s+Version\s+{{RELEASE}}\s*$` then emit
		""",
		[
			["release=6.5.1"],
		]);

	/// <summary>Gets the sample of the NX-OS pack: the output of <c>show ip pim neighbor vrf all</c> and its 2 records.</summary>
	internal static CiscoTemplateSample Nxos { get; } = new(
		"nxos",
		"cisco_nxos",
		"show ip pim neighbor vrf all",
		OutputOf(_nxosLines),
		[
			["bfd_state=n/a", "bidir_capable=no", "dr_priority=1", "ecmp_redirect_capable=no", "expires=00:01:17", "interface=Ethernet1/1.10", "neighbor=192.0.2.2", "uptime=1w1d", "vrf=default"],
			["bfd_state=n/a", "bidir_capable=no", "dr_priority=1", "ecmp_redirect_capable=no", "expires=00:01:33", "interface=Ethernet1/1.20", "neighbor=192.0.2.3", "uptime=1w1d", "vrf=red"],
		],
		"cisco_nxos_show_ip_pim_neighbor_vrf_all",
		"""
		textextract 1

		field VRF `\w+`

		at-end discard

		state Start
			match `PIM\s+Neighbor\s+Status\s+for\s+VRF\s+"{{VRF}}"\s*$` then emit
		""",
		[
			["vrf=default"],
			["vrf=red"],
		]);

	/// <summary>Gets the sample of the ASA pack: the output of <c>show failover</c> and its 1 record.</summary>
	internal static CiscoTemplateSample Asa { get; } = new(
		"asa",
		"cisco_asa",
		"show failover",
		OutputOf(_asaLines),
		[
			["lan_intf=GigabitEthernet0/4", "lan_intf_name=failover", "lan_intf_state=up", "role=Primary", "state=On", "sw_version=98.1(1)86", "sw_version_mate=98.1(1)86", "failover_group[]=None", "interfaces[]=inside|outside|dmz", "interfaces_context[]=None|None|None", "interfaces_context_mate[]=None|None|None", "interfaces_mate[]=inside|outside|dmz", "interfaces_state[]=Monitored|Waiting|Waiting", "interfaces_state_mate[]=Waiting|Waiting|Waiting", "interfaces_status[]=Normal|No Link|No Link", "interfaces_status_mate[]=Normal|No Link|No Link", "last_failover_day[]=26", "last_failover_month[]=Apr", "last_failover_time[]=12:52:34", "last_failover_timezone[]=UTC", "last_failover_year[]=2017", "service_state[]=Active", "service_state_mate[]=Standby Ready", "ssp_model[]=ASA5585-SSP-10", "ssp_model_mate[]=ASA5585-SSP-10", "ssp_slot[]=0", "ssp_slot_mate[]=0", "ssp_status[]=Up", "ssp_status_mate[]=Up"],
		],
		"cisco_asa_show_failover",
		"""
		textextract 1

		field ROLE `\S+`

		at-end discard

		state Start
			match `Failover\s+unit\s+{{ROLE}}\s*$` then emit
		""",
		[
			["role=Primary"],
		]);

	/// <summary>Gets the four samples in the order IOS, IOS XR, NX-OS and ASA.</summary>
	internal static IReadOnlyList<CiscoTemplateSample> All { get; } = [Ios, Xr, Nxos, Asa];

	/// <summary>Finds the sample of a platform by its short name.</summary>
	/// <param name="key">The short name: <c>ios</c>, <c>xr</c>, <c>nxos</c> or <c>asa</c>.</param>
	/// <returns>The sample.</returns>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="key"/> names no sample.</exception>
	internal static CiscoTemplateSample Of(string key) => key switch
	{
		"ios" => Ios,
		"xr" => Xr,
		"nxos" => Nxos,
		"asa" => Asa,
		_ => throw new ArgumentOutOfRangeException(nameof(key), key, "Unknown key."),
	};

	/// <summary>Writes the records that a parser returned as lines, in the form that <see cref="CiscoTemplateSample.Records"/> uses.</summary>
	/// <param name="outcome">The outcome of the parse.</param>
	/// <returns>One list of lines for each record.</returns>
	internal static string[][] LinesOf(ParseOutcome outcome)
	{
		ArgumentNullException.ThrowIfNull(outcome);

		return
		[
			.. outcome.Records.Select(static parsed => (string[])
			[
				.. parsed.Values.OrderBy(static pair => pair.Key, StringComparer.Ordinal).Select(static pair => pair.Key + "=" + pair.Value),
				.. parsed.ListValues.OrderBy(static pair => pair.Key, StringComparer.Ordinal).Select(static pair => pair.Key + "[]=" + string.Join('|', pair.Value)),
			]),
		];
	}

	private static string OutputOf(string[] lines) => string.Join('\n', lines) + "\n";
}
