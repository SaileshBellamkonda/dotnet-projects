// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Contracts;

namespace GoldBull.NetTiller.Core.Detection;

public sealed partial class SignatureDeviceTypeDetectorTests
{
	/// <summary>Gets the replies to <c>show version</c> that identify Junos, one fingerprint alone each, and the look-alikes that do not.</summary>
	public static TheoryData<string, string> JunosReplies => new()
	{
		{ "Junos: 21.4R3-S3.4", JUNOS },
		{ "JUNOS Software Release [21.4R3-S3.4]", JUNOS },
		{ "JUNOS 21.4R3-S3.4 Software", JUNOS },
		{ "JUNOS Base OS Software Suite [20220718.0aa0a47_builder_stable_11]", JUNOS },
		{ "JUNOS Routing Software Suite [21.4R3-S3.4]", JUNOS },
		{ "JUNOS runtime software suite [21.4R3-S3.4]", JUNOS },
		{ "JUNOS OS Kernel 64-bit XEN [20220718.0aa0a47_builder_stable_11]", JUNOS },
		{ "JUNOS Base Version [21.4R3-S3.4]", string.Empty },
		{ "junos os kernel 64-bit xen [20220718]", JUNOS },
		{ "Hostname: vsrx\r\nModel: vsrx\r\nJunos: 21.4R3-S3.4", JUNOS },
		{ "  Junos: 21.4R3-S3.4", string.Empty },
		{ "Model: vsrx Junos: 21.4R3-S3.4", string.Empty },
		{ "xJunos: 21.4R3-S3.4", string.Empty },
		{ "JUNOS Base OS boot [20220718.0aa0a47_builder_stable_11]", string.Empty },
		{ "JUNOS Software", string.Empty },
		{ "JUNOS", string.Empty },
		{ "Junos Evolved: 22.1R1", string.Empty },
		{ "Junos OS Evolved", string.Empty },
	};

	/// <summary>Gets the replies to <c>get system status</c> that identify FortiOS and the look-alikes that do not.</summary>
	public static TheoryData<string, string> FortinetReplies => new()
	{
		{ "Version: FortiOS-VM64 v7.2.5,build1517", "fortinet=90" },
		{ "Version: FortiGate-VM64 v7.2.5,build1517", "fortinet=90" },
		{ "Version: FortiWiFi-60E v6.4.9,build1137", string.Empty },
		{ "Version: FortiProxy-VM64 v7.0.5", string.Empty },
		{ "Version: FortiAnalyzer-VM64 v7.0.5", string.Empty },
		{ "Version: FortiSwitch-124E v7.0.5", string.Empty },
		{ "Fortinet", string.Empty },
	};

	/// <summary>Gets the replies to <c>show version</c> that identify NX-OS and the look-alikes that do not.</summary>
	public static TheoryData<string, string> NxosReplies => new()
	{
		{ "Cisco Nexus Operating System", "cisco_nxos=90" },
		{ "Software: NX-OS", "cisco_nxos=90" },
		{ "NX-OSX", string.Empty },
		{ "XNX-OS", string.Empty },
		{ "Nexus", string.Empty },
		{ "NXOS: version 9.3", string.Empty },
	};

	/// <summary>Gets the replies to <c>show version</c> that identify EOS and the look-alikes that do not.</summary>
	public static TheoryData<string, string> AristaReplies => new()
	{
		{ "Arista DCS-7150S-64-CL-F", "arista_eos=90" },
		{ "vEOS", "arista_eos=90" },
		{ "Arista vEOS\r\nHardware version:\r\nSoftware image version: 4.28.0F", "arista_eos=90" },
		{ "cEOS", string.Empty },
		{ "Aristas", string.Empty },
		{ "xvEOS", string.Empty },
		{ "vEOSx", string.Empty },
		{ "Hardware version:", string.Empty },
		{ "Software image version: 4.28.0F", string.Empty },
	};

	/// <summary>Gets the replies to <c>show version</c> that identify an ASA and the look-alikes that do not.</summary>
	public static TheoryData<string, string> AsaReplies => new()
	{
		{ "Cisco Adaptive Security Appliance Software Version 9.16(2)", "cisco_asa=90" },
		{ "Cisco ASA", "cisco_asa=90" },
		{ "Cisco ASAv", string.Empty },
		{ "Adaptive Security Appliance Software Version 9.8(4)", string.Empty },
		{ "Cisco Firepower Threat Defense", string.Empty },
		{ "ASA Version 9.16(2)", string.Empty },
	};

	/// <summary>Gets the replies to <c>show version</c> that identify IOS or IOS XR and the look-alikes that do not.</summary>
	public static TheoryData<string, string> CiscoReplies => new()
	{
		{ "Cisco Internetwork Operating System Software", "cisco_ios=90" },
		{ "Cisco IOS Software, C2960 Software (C2960-LANBASEK9-M), Version 12.2(55)SE12", "cisco_ios=90" },
		{ "Cisco IOS XE Software, Version 17.06.03", "cisco_ios=90" },
		{ "Cisco IOS XR Software, Version 7.5.2", "cisco_xr=90" },
		{ "Cisco IOS XRv 9000", "cisco_xr=90" },
		{ "Cisco IOS Software\r\nCisco IOS XR Software", "cisco_ios=90;cisco_xr=90" },
		{ "Cisco IOS", string.Empty },
		{ "Cisco Internetwork Operating System", string.Empty },
		{ "Cisco IOS-XE software", string.Empty },
		{ "IOS (tm) 3600 Software (C3640-JS-M), Version 12.2(15)T", string.Empty },
		{ "IOS XR Software", string.Empty },
		{ "Cisco IOS-XR Software", string.Empty },
	};

	/// <summary>Gets the replies to <c>display version</c> that identify VRP or VRPv8 and the look-alikes that do not.</summary>
	public static TheoryData<string, string> HuaweiReplies => new()
	{
		{ "VRP (R) software, Version 5.170 (AR2200 V200R010C10SPC800)", "huawei=75" },
		{ "Huawei Versatile Routing Platform Software", "huawei=75" },
		{ "VRP (R) software, Version 8", "huawei_vrpv8=90;huawei=75" },
		{ "VRP (R) software, Version 8.", "huawei_vrpv8=90;huawei=75" },
		{ "VRP (R) software, Version 8.0", "huawei_vrpv8=90;huawei=75" },
		{ "VRP (R) software, Version 8.150 (CE6850EI V200R005C10SPC800)", "huawei_vrpv8=90;huawei=75" },
		{ "VRP (R) software, Version 7.1", "huawei=75" },
		{ "VRP (R) software, Version 9.0", "huawei=75" },
		{ "VRP (R) software, Version 18.1", "huawei=75" },
		{ "VRP (R) software, Version 80.1", "huawei=75" },
		{ "VRP (R) software, Version  8.0", "huawei=75" },
		{ "VRP (R) software, Version 5.170 (X V800R021C10SPC600)", "huawei=75" },
		{ "Huawei Versatile Routing Platform Software, Version 8.150", "huawei=75" },
		{ "VRP software", string.Empty },
		{ "VRP(R) software", string.Empty },
		{ "Huawei Versatile Routing Platform", string.Empty },
		{ "Huawei VRP", string.Empty },
		{ "HUAWEI CE6850", string.Empty },
		{ "Uptime is 1 day, 2 hours", string.Empty },
	};

	/// <summary>Gets the replies to <c>uname -a</c> that identify a Linux host and the look-alikes that do not.</summary>
	public static TheoryData<string, string> LinuxReplies => new()
	{
		{ "Linux host 6", "linux=75" },
		{ "linux host 6.8.0", "linux=75" },
		{ "Linux host 6.8.0-45-generic #45-Ubuntu SMP PREEMPT_DYNAMIC Fri Aug 30 12:02:04 UTC 2024 x86_64 GNU/Linux", "linux=75" },
		{ "Linux router 4.19.0-amd64 #1", "linux=75" },
		{ "Linux router unknown #1", string.Empty },
		{ "Linux host", string.Empty },
		{ "Linux", string.Empty },
		{ "  Linux host 6.8.0", string.Empty },
		{ "xLinux host 6.8.0", string.Empty },
		{ "Darwin host 23.0.0 Darwin Kernel Version 23.0.0", string.Empty },
		{ "FreeBSD host 13.2-RELEASE FreeBSD 13.2-RELEASE", string.Empty },
		{ "SunOS host 5.11 11.4.0.15.0 sun4v sparc", string.Empty },
	};

	/// <summary>Gets the replies to <c>show system info</c> that identify PAN-OS and the look-alikes that do not.</summary>
	public static TheoryData<string, string> PanosReplies => new()
	{
		{ "model: PA-VM", "paloalto_panos=90" },
		{ "model:  PA-3220", "paloalto_panos=90" },
		{ "model:\tPA-220", "paloalto_panos=90" },
		{ "hostname: PA-VM\r\nmodel: Panorama\r\nsw-version: 10.2.3", "paloalto_panos=90" },
		{ "model:PA-220", string.Empty },
		{ "model PA-VM", string.Empty },
		{ "model: M-200", string.Empty },
		{ "sw-version: 10.2.3", string.Empty },
		{ "palo alto networks", string.Empty },
	};

	/// <summary>
	/// Gets the replies to the resource print that identify MikroTik RouterOS 7 and the look-alikes that do not: the standard output of the capture (RouterOS <c>7.23.8</c>), the listing the interactive session printed
	/// to <c>/system resource print without-paging</c> (every line padded with spaces), the same listing with another version (synthetic: the version line substituted in the capture), a Linux kernel line, and the version
	/// line alone.
	/// </summary>
	public static TheoryData<string, string> RouterOsReplies
	{
		get
		{
			string resource = MikroTikCaptures.ExecSystemResourcePrint.TrimEnd('\r', '\n');
			return new()
			{
				{ resource, ROUTEROS },
				{ DetectionDevices.ResourcePrintListing(), ROUTEROS },
				{ resource.Replace("7.23.8 (long-term)", "7.26beta1", StringComparison.Ordinal), ROUTEROS },
				{ resource.Replace("7.23.8 (long-term)", "7.16.2", StringComparison.Ordinal), ROUTEROS },
				{ resource.ToUpperInvariant(), ROUTEROS },
				{ "Linux host 6.8.0-45-generic #45-Ubuntu SMP PREEMPT_DYNAMIC Fri Aug 30 12:02:04 UTC 2024 x86_64 x86_64 x86_64 GNU/Linux", string.Empty },
				{ "                  version: 7.23.8 (long-term)", string.Empty },
			};
		}
	}

	/// <summary>Gets the phrases that mark a reply as the rejection of the command.</summary>
	public static TheoryData<string> RejectionPhrases =>
	[
		"Invalid input",
		"Invalid command",
		"Unrecognized command",
		"Unknown command",
		"Unknown action",
		"Ambiguous command",
		"command not found",
		"syntax error",
		"Incorrect usage",
		"Parsing error",
		"INVALID INPUT",
	];

	/// <summary>Gets the phrases that look like a rejection but are not one.</summary>
	public static TheoryData<string> NonRejectionPhrases =>
	[
		"Invalid syntax.",
		"Incomplete command",
		"Command fail",
		"Error:",
		"command parse error",
	];

	/// <summary>Gets the position and the platform of every device whose command is a signature of the platforms of the fingerprints, for theory data.</summary>
	public static TheoryData<int, string> SignatureDeviceIndexes
	{
		get
		{
			string[] platforms = ["cisco_ios", "cisco_nxos", "cisco_xr", "cisco_asa", "arista_eos", "juniper_junos", "paloalto_panos", "fortinet", "huawei", "huawei_vrpv8", "linux", "mikrotik_routeros"];
			TheoryData<int, string> data = [];
			for (int index = 0; index < DetectionDevices.All.Count; index++)
			{
				if (platforms.Contains(DetectionDevices.All[index].Platform))
				{
					data.Add(index, DetectionDevices.All[index].Platform);
				}
			}

			return data;
		}
	}
}
