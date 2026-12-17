// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Workflow;

internal sealed partial record PortPlatformCase
{
	private static List<PortPlatformCase> Build()
	{
		PortPlatformCase ios = new()
		{
			DeviceType = "cisco_ios",
			Dialect = PortDialect.Ios,
			LongName = "GigabitEthernet0/1",
			ShortName = "Gi0/1",
			ProtectedName = "Loopback0",
			MissingName = "GigabitEthernet0/99",
			StatusCommand = "show interfaces {0}",
			DiagnosticCommands =
			[
				"show interfaces {0}",
				"show interfaces {0} description",
				"show interfaces {0} counters errors",
				"show interfaces {0} status",
				"show interfaces {0} transceiver detail",
				"show power inline {0} detail",
				"show lldp neighbors {0} detail",
				"show cdp neighbors {0} detail",
				"show logging | include {0}",
			],
			ShutdownLines = ["interface {0}", "shutdown"],
			NoShutdownLines = ["interface {0}", "no shutdown"],
			HasErrDisabled = true,
			DetectCommand = "show version",
			DetectOutput = ["Cisco IOS Software, C2960X Software (C2960X-UNIVERSALK9-M), Version 15.2(4)E10, RELEASE SOFTWARE (fc2)", "router uptime is 1 week"],
		};

		return
		[
			ios,
			ios with { DeviceType = "cisco_xe", IsAlias = true, DetectCommand = null, DetectOutput = [] },
			new()
			{
				DeviceType = "cisco_nxos",
				Dialect = PortDialect.NxOs,
				LongName = "Ethernet1/1",
				ShortName = "Eth1/1",
				ProtectedName = "mgmt0",
				MissingName = "Ethernet1/99",
				StatusCommand = "show interface {0}",
				DiagnosticCommands =
				[
					"show interface {0}",
					"show interface {0} description",
					"show interface {0} counters errors",
					"show interface {0} status",
					"show interface {0} transceiver details",
					"show lldp neighbors interface {0} detail",
					"show cdp neighbors interface {0} detail",
					"show logging logfile | include {0}",
				],
				ShutdownLines = ["interface {0}", "shutdown"],
				NoShutdownLines = ["interface {0}", "no shutdown"],
				HasErrDisabled = true,
				DetectCommand = "show version",
				DetectOutput = ["Cisco Nexus Operating System (NX-OS) Software", "  NXOS: version 9.3(8)"],
			},
			new()
			{
				DeviceType = "cisco_asa",
				Dialect = PortDialect.Asa,
				LongName = "GigabitEthernet0/0",
				ShortName = "Gi0/0",
				ProtectedName = "Management0/0",
				EntersWrapperInEverySession = true,
				MissingName = "GigabitEthernet0/9",
				StatusCommand = "show interface {0}",
				DiagnosticCommands = ["show interface {0}", "show interface {0} detail", "show logging | include {0}"],
				ShutdownLines = ["interface {0}", "shutdown"],
				NoShutdownLines = ["interface {0}", "no shutdown"],
				DetectCommand = "show version",
				DetectOutput = ["Cisco Adaptive Security Appliance Software Version 9.16(4)"],
			},
			new()
			{
				DeviceType = "arista_eos",
				Dialect = PortDialect.Eos,
				LongName = "Ethernet1",
				ShortName = "Et1",
				ProtectedName = "Management1",
				MissingName = "Ethernet99",
				StatusCommand = "show interfaces {0}",
				DiagnosticCommands =
				[
					"show interfaces {0}",
					"show interfaces {0} description",
					"show interfaces {0} counters errors",
					"show interfaces {0} status",
					"show interfaces {0} phy detail",
					"show interfaces {0} transceiver detail",
					"show lldp neighbors {0} detail",
					"show logging | include {0}",
				],
				ShutdownLines = ["interface {0}", "shutdown"],
				NoShutdownLines = ["interface {0}", "no shutdown"],
				HasErrDisabled = true,
				DetectCommand = "show version",
				DetectOutput = ["Arista vEOS-lab", "Software image version: 4.31.2F"],
			},
			new()
			{
				DeviceType = "huawei",
				Dialect = PortDialect.Huawei,
				LongName = "GigabitEthernet0/0/1",
				ShortName = "GE0/0/1",
				ProtectedName = "MEth0/0/1",
				MissingName = "GigabitEthernet0/0/99",
				StatusCommand = "display interface {0}",
				DiagnosticCommands = HuaweiDiagnostics,
				ShutdownLines = ["interface {0}", "shutdown"],
				NoShutdownLines = ["interface {0}", "undo shutdown"],
				HasErrDisabled = true,
				DetectCommand = "display version",
				DetectOutput = ["Huawei Versatile Routing Platform Software", "VRP (R) software, Version 5.170"],
			},
			new()
			{
				DeviceType = "huawei_vrp",
				Dialect = PortDialect.Huawei,
				LongName = "GigabitEthernet0/0/1",
				ShortName = "GE0/0/1",
				ProtectedName = "MEth0/0/1",
				MissingName = "GigabitEthernet0/0/99",
				StatusCommand = "display interface {0}",
				DiagnosticCommands = HuaweiDiagnostics,
				ShutdownLines = ["interface {0}", "shutdown"],
				NoShutdownLines = ["interface {0}", "undo shutdown"],
				HasErrDisabled = true,
				IsAlias = true,
			},
			new()
			{
				DeviceType = "cisco_xr",
				Dialect = PortDialect.Xr,
				LongName = "GigabitEthernet0/0/0/0",
				ShortName = "Gi0/0/0/0",
				ProtectedName = "MgmtEth0/RP0/CPU0/0",
				MissingName = "GigabitEthernet0/0/0/99",
				StatusCommand = "show interfaces {0}",
				DiagnosticCommands =
				[
					"show interfaces {0}",
					"show controllers {0} stats",
					"show lldp neighbors {0} detail",
					"show cdp neighbors {0} detail",
					"show logging | include {0}",
				],
				ShutdownLines = ["interface {0}", "shutdown"],
				NoShutdownLines = ["interface {0}", "no shutdown"],
				CommitModel = true,
				DetectCommand = "show version",
				DetectOutput = ["Cisco IOS XR Software, Version 7.5.2", "router uptime is 3 days"],
			},
			new()
			{
				DeviceType = "juniper_junos",
				Dialect = PortDialect.Junos,
				LongName = "ge-0/0/1",
				ProtectedName = "fxp0",
				MissingName = "ge-0/0/99",
				StatusCommand = "show interfaces {0}",
				DiagnosticCommands =
				[
					"show interfaces {0}",
					"show interfaces descriptions {0}",
					"show interfaces diagnostics optics {0}",
					"show poe interface {0}",
					"show lldp neighbors interface {0}",
					"show interfaces {0} extensive",
					"show log messages | match {0} | last 50",
				],
				ShutdownLines = ["set interfaces {0} disable"],
				NoShutdownLines = ["delete interfaces {0} disable"],
				CommitModel = true,
				NeedsOptIn = true,
				DetectCommand = "show version",
				DetectOutput = ["Hostname: junos1", "Model: vmx", "JUNOS Software Release [21.4R3-S2.3]"],
			},
			new()
			{
				DeviceType = "juniper",
				Dialect = PortDialect.Junos,
				LongName = "ge-0/0/1",
				ProtectedName = "fxp0",
				MissingName = "ge-0/0/99",
				StatusCommand = "show interfaces {0}",
				DiagnosticCommands =
				[
					"show interfaces {0}",
					"show interfaces descriptions {0}",
					"show interfaces diagnostics optics {0}",
					"show poe interface {0}",
					"show lldp neighbors interface {0}",
					"show interfaces {0} extensive",
					"show log messages | match {0} | last 50",
				],
				ShutdownLines = ["set interfaces {0} disable"],
				NoShutdownLines = ["delete interfaces {0} disable"],
				CommitModel = true,
				NeedsOptIn = true,
				IsAlias = true,
			},
			new()
			{
				DeviceType = "huawei_vrpv8",
				Dialect = PortDialect.HuaweiV8,
				LongName = "GigabitEthernet0/0/1",
				ShortName = "GE0/0/1",
				ProtectedName = "MEth0/0/1",
				MissingName = "GigabitEthernet0/0/99",
				StatusCommand = "display interface {0}",
				DiagnosticCommands = HuaweiDiagnostics,
				ShutdownLines = ["interface {0}", "shutdown"],
				NoShutdownLines = ["interface {0}", "undo shutdown"],
				CommitModel = true,
				HasErrDisabled = true,
			},
			new()
			{
				DeviceType = "vyos",
				Dialect = PortDialect.VyOs,
				LongName = "eth1",
				ProtectedName = "lo",
				MissingName = "eth99",
				DetectCommand = "show version",
				DetectOutput =
				[
					"Version:          VyOS 2026.03",
					"Release train:    circinus",
					"Release flavor:   generic",
					"",
					"Built by:         autobuild@vyos.net",
					"Architecture:     x86_64",
					"Copyright:        VyOS maintainers and contributors",
				],
				StatusCommand = "show interfaces ethernet {0}",
				DiagnosticCommands =
				[
					"show interfaces ethernet {0}",
					"show interfaces ethernet {0} physical",
					"show lldp neighbors interface {0}",
					"show log | match {0}",
				],
				ShutdownLines = ["set interfaces ethernet {0} disable"],
				NoShutdownLines = ["delete interfaces ethernet {0} disable"],
				CommitModel = true,
			},
			new()
			{
				DeviceType = "linux",
				Dialect = PortDialect.Linux,
				LongName = "eth1",
				ProtectedName = "lo",
				MissingName = "eth99",
				StatusCommand = "ip link show {0}",
				DiagnosticCommands = ["ip link show {0}", "ip -s link show {0}", "ethtool {0}", "ethtool -S {0}"],
				ShutdownLines = ["ip link set dev {0} down"],
				NoShutdownLines = ["ip link set dev {0} up"],
				NeedsAllow = true,
				EntersWrapperInEverySession = true,
				DetectCommand = "uname -a",
				DetectOutput = ["Linux linux01 6.8.0-45-generic #45-Ubuntu SMP x86_64 GNU/Linux"],
				RejectedShutdownErrorCode = DeviceErrorCodes.VERIFY_FAILED,
			},
			new()
			{
				// FRR has no abbreviation for an interface name (vtysh abbreviates commands, not interfaces), so there is no short name and no Duplicate row; no SshMapperTable
				// signature detects it, so there is no detection command; eth0 is the management interface of a containerlab node, protected by the profile
				// alone (ManagementInterfacePatterns), because the built-in deny list does not name it. A shutdown is not staged: it takes effect at once.
				DeviceType = "frr",
				Dialect = PortDialect.Frr,
				LongName = "eth1",
				ProtectedName = "eth0",
				MissingName = "eth9",
				StatusCommand = "show interface {0}",
				DiagnosticCommands = ["show interface {0}"],
				ShutdownLines = ["interface {0}", "shutdown"],
				NoShutdownLines = ["interface {0}", "no shutdown"],
			},
			new()
			{
				// SR Linux has no abbreviation for an interface name and no SshMapperTable signature (see frr); the change is a "set" in a private candidate that "commit stay"
				// activates, so the platform is a commit model whose candidate is not shared (no opt-in). mgmt0 is protected by the built-in deny list; "system0" only by the
				// profile's ManagementInterfacePatterns (a test names it by overriding ProtectedName).
				DeviceType = "nokia_srl",
				Dialect = PortDialect.NokiaSrl,
				LongName = "ethernet-1/1",
				ProtectedName = "mgmt0",
				MissingName = "ethernet-1/99",
				StatusCommand = "show interface {0}",
				DiagnosticCommands =
				[
					"show interface {0}",
					"show interface {0} detail",
					"info from state interface {0}",
					"show system lldp neighbor | grep {0}",
				],
				ShutdownLines = ["set / interface {0} admin-state disable"],
				NoShutdownLines = ["set / interface {0} admin-state enable"],
				CommitModel = true,
			},
			new()
			{
				// RouterOS has no configuration mode and no commit: a command takes effect when Enter is pressed, so a shutdown is not staged and the device never enters a mode. It accepts only the exact name of an
				// interface (no abbreviation) and prints no name of its own to read; "lo" is protected by the built-in deny list. The status read lists the one interface (a filter in print: one line for an interface
				// the device has, nothing at all for one it does not have, no error). The probe of the detection is the resource print without paging, which the device accepts.
				DeviceType = "mikrotik_routeros",
			AcceptsLoginOptions = true,
				Dialect = PortDialect.RouterOs,
				LongName = "ether2",
				ProtectedName = "lo",
				MissingName = "ether99",
				StatusCommand = "/interface print terse without-paging where name={0}",
				DiagnosticCommands = ["/interface print terse without-paging where name={0}", "/interface print without-paging where name={0}"],
				ShutdownLines = ["/interface disable {0}"],
				NoShutdownLines = ["/interface enable {0}"],
				DetectCommand = "/system resource print without-paging",
				DetectOutput = RouterOsResourceLines(),
			},
			new()
			{
				DeviceType = "paloalto_panos",
				Dialect = PortDialect.PaloAlto,
				LongName = "ethernet1/1",
				ProtectedName = "ethernet1/2",
				MissingName = "ethernet1/99",
				StatusCommand = "show interface {0}",
				DiagnosticCommands = ["show interface {0}", "show counter interface {0}", "show lldp neighbors {0}"],
				SupportsRemediation = false,
				DetectCommand = "show system info",
				DetectOutput = ["hostname: PA-VM", "model: PA-VM", "sw-version: 10.1.6"],
			},
			new()
			{
				DeviceType = "fortinet",
				Dialect = PortDialect.Fortinet,
				LongName = "port1",
				ProtectedName = "port2",
				MissingName = "port99",
				StatusCommand = "get system interface physical {0}",
				DiagnosticCommands = ["get system interface physical {0}", "diagnose hardware deviceinfo nic {0}"],
				SupportsRemediation = false,
				DetectCommand = "get system status",
				DetectOutput = ["Version: FortiGate-VM64 v7.0.5", "Hostname: FGT-01"],
			},
		];
	}
}
