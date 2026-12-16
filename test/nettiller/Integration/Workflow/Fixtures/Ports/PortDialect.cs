// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Workflow;

/// <summary>
/// The CLI dialect of a simulated port device: which transcript simulator plays it, how its status output reads, and how its configuration lines change an interface.
/// </summary>
internal enum PortDialect
{
	/// <summary>Cisco IOS and IOS XE (<c>CiscoIosScript</c>).</summary>
	Ios,

	/// <summary>Cisco NX-OS (<c>NxosScript</c>).</summary>
	NxOs,

	/// <summary>Cisco IOS XR (<c>XrScript</c>, commit model).</summary>
	Xr,

	/// <summary>Cisco ASA (<c>AsaScript</c>).</summary>
	Asa,

	/// <summary>Arista EOS (<c>EosScript</c>).</summary>
	Eos,

	/// <summary>Juniper Junos (<c>JunosScript</c>, commit model, shared candidate).</summary>
	Junos,

	/// <summary>Palo Alto PAN-OS (<c>PanosScript</c>, diagnostics only).</summary>
	PaloAlto,

	/// <summary>Fortinet FortiOS (<c>FortinetScript</c>, diagnostics only).</summary>
	Fortinet,

	/// <summary>Huawei VRP (<c>HuaweiScript</c>).</summary>
	Huawei,

	/// <summary>Huawei VRPv8 (<c>HuaweiScript</c> with a commit model).</summary>
	HuaweiV8,

	/// <summary>VyOS (<c>VyosScript</c>, commit model).</summary>
	VyOs,

	/// <summary>A Linux host (<c>LinuxShellScript</c>), configured with <c>ip link</c>.</summary>
	Linux,

	/// <summary>FRRouting <c>vtysh</c> (<c>FrrScript</c>, no commit model).</summary>
	Frr,

	/// <summary>Nokia SR Linux (<c>NokiaSrlScript</c>, a private candidate that <c>commit stay</c> activates).</summary>
	NokiaSrl,

	/// <summary>MikroTik RouterOS 7 (<c>MikroTikScript</c>: no configuration mode, no commit; <c>/interface disable</c> takes effect when Enter is pressed).</summary>
	RouterOs,
}
