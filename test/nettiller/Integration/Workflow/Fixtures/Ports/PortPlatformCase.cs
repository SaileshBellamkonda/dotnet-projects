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

/// <summary>
/// One platform of the PortDown simulation matrix: its device type, the names of the port under test, the commands the flow sends, and the expectations that differ by
/// platform. It is theory data (a test receives the <see cref="Key"/> and looks the case up), modelled on <c>ConfigCase</c>.
/// </summary>
/// <remarks>
/// <para>
/// The command templates are copies of the built-in port-state profiles of <c>NetTiller.Profiles</c>, the profiles the <c>Port/Profile</c> step serves to the flow, written out here so that what the simulation
/// expects does not follow the code under test: a change to a profile fails the rows of the platform that changed, which is the point.
/// </para>
/// <para>
/// To add a platform: add a <see cref="PortDialect"/> member, an arm in <see cref="PortStatusRenderer"/> (its wording, including "not found") and in <c>SimulatedPortDevices.CreateScript</c>
/// (the transcript simulator that plays it), a new syntax to <see cref="PortConfigLine"/> if its configuration lines are not one of the known shapes, and one entry in <see cref="All"/>.
/// Then name its key in the <c>Platforms</c> of a test class: a new class deriving from <c>PortDownSimulatedBounceTests</c> (every scenario of the matrix) or <c>PortDownSimulatedCoreTests</c> (the
/// vendor-dependent scenarios only, for a platform whose driver is slow), with the extra theories its capabilities call for. <c>PortSimulationTests</c> fails when a case is run by no class, and
/// when a case is run by more than one.
/// </para>
/// </remarks>
internal sealed record PortPlatformCase
{
	private static readonly Lazy<IReadOnlyList<PortPlatformCase>> _all = new(Build);

	/// <summary>Gets the device type the target names, which is also the key of the case.</summary>
	public required string DeviceType { get; init; }

	/// <summary>Gets the CLI dialect.</summary>
	public required PortDialect Dialect { get; init; }

	/// <summary>Gets the full name of the port under test, as the platform prints it.</summary>
	public required string LongName { get; init; }

	/// <summary>Gets an abbreviation of <see cref="LongName"/> the platform accepts and resolves to it, or <see langword="null"/> when there is none (a physical Junos port, VyOS, Linux).</summary>
	public string? ShortName { get; init; }

	/// <summary>Gets a port name that the built-in deny list protects (management, loopback), which the device has and which is down.</summary>
	public required string ProtectedName { get; init; }

	/// <summary>Gets a name no port of the device has.</summary>
	public required string MissingName { get; init; }

	/// <summary>Gets the status command, with <c>{0}</c> for the interface.</summary>
	public required string StatusCommand { get; init; }

	/// <summary>Gets the diagnostic commands the flow runs, with <c>{0}</c> for the interface; the first is the status command.</summary>
	public required IReadOnlyList<string> DiagnosticCommands { get; init; }

	/// <summary>Gets the lines that shut an interface down, with <c>{0}</c> for the interface; empty when PortDown only diagnoses the platform.</summary>
	public IReadOnlyList<string> ShutdownLines { get; init; } = [];

	/// <summary>Gets the lines that bring an interface up again, with <c>{0}</c> for the interface; empty when PortDown only diagnoses the platform.</summary>
	public IReadOnlyList<string> NoShutdownLines { get; init; } = [];

	/// <summary>Gets whether a change is only a candidate until a <c>commit</c> activates it.</summary>
	public bool CommitModel { get; init; }

	/// <summary>Gets whether the platform has no bounce without an allow pattern (Linux).</summary>
	public bool NeedsAllow { get; init; }

	/// <summary>Gets whether the platform shares its candidate configuration and so needs the explicit opt-in to commit (Junos).</summary>
	public bool NeedsOptIn { get; init; }

	/// <summary>Gets whether PortDown remediates the platform (<see langword="false"/>: it only diagnoses PAN-OS and Fortinet).</summary>
	public bool SupportsRemediation { get; init; } = true;

	/// <summary>Gets whether the platform has an err-disabled state its profile recognises.</summary>
	public bool HasErrDisabled { get; init; }

	/// <summary>
	/// Gets whether the driver enters the platform's configuration-mode wrapper in every session, whatever the session does (the ASA driver enters configuration mode to set the terminal
	/// width, the Linux driver runs <c>sudo -s</c>), so that entering it says nothing about a change.
	/// </summary>
	public bool EntersWrapperInEverySession { get; init; }

	/// <summary>Gets whether the case only repeats another case's profile under an alias device type; its rows are limited to the one scenario that proves the alias.</summary>
	public bool IsAlias { get; init; }

	/// <summary>Gets the command that detects the device type, or <see langword="null"/> when the simulator does not answer one.</summary>
	public string? DetectCommand { get; init; }

	/// <summary>Gets what the simulator prints for <see cref="DetectCommand"/>.</summary>
	public IReadOnlyList<string> DetectOutput { get; init; } = [];

	/// <summary>Gets the error code a refused shutdown line ends the bounce with.</summary>
	public string RejectedShutdownErrorCode { get; init; } = DeviceErrorCodes.CONFIG_REJECTED;

	/// <summary>
	/// Gets whether a refused shutdown line leaves the bounce for an operator. A platform that rolls the refusal back in the same session (IOS-like), a commit-model platform whose
	/// refused line was the only line sent (Junos, VyOS: nothing earlier can be on the device), and a commit-model platform whose private candidate is discarded when the session
	/// ends (IOS XR, VRPv8, even though <c>interface X</c> was accepted before the refused line: it went into a candidate that is gone, which the worker reports as a retained count of
	/// zero) do not; the default is <see langword="false"/>, and a platform would set it only if a refused line could leave part of the change on the device (see <c>ConfigPushPolicy</c>).
	/// </summary>
	public bool RejectedShutdownRequiresOperator { get; init; }

	/// <summary>Gets a value indicating whether the simulated device takes options after the account name at login (RouterOS), which the driver of the platform appends; the default is <see langword="false"/>.</summary>
	public bool AcceptsLoginOptions { get; init; }

	/// <summary>Gets every case, aliases included.</summary>
	public static IReadOnlyList<PortPlatformCase> All => _all.Value;

	/// <summary>Gets the key of the case, which names a theory row.</summary>
	public string Key => DeviceType;

	/// <summary>Gets the Linux name the port under test has in the interface state.</summary>
	public string LinuxName => Dialect is PortDialect.VyOs or PortDialect.Linux ? LongName : "eth1";

	/// <summary>Gets the Linux name of the protected port in the interface state.</summary>
	public string ProtectedLinuxName => Dialect is PortDialect.VyOs or PortDialect.Linux ? ProtectedName : "eth0";

	/// <summary>Gets whether the profile reads the device's own name for an interface from the status output.</summary>
	public bool ReportsDeviceName => Dialect is not (PortDialect.VyOs or PortDialect.Linux or PortDialect.PaloAlto or PortDialect.Fortinet or PortDialect.RouterOs);

	/// <summary>
	/// Gets the lines <c>/system resource print without-paging</c> printed on a real RouterOS 7.23.8 at the sized login (every line padded with spaces to the same width), without the echo of the command and the prompt.
	/// unverified: not captured at the login without options, which is the login of a detection session (it uses the generic device type); the lines are under 80 columns, so the wrap at 80 columns that the login
	/// without options shows for long lines would not apply to them.
	/// </summary>
	/// <returns>The lines of the listing.</returns>
	private static string[] RouterOsResourceLines()
	{
		string capture = MikroTikCaptures.SizedSystemResourcePrintWithoutPaging;
		int start = capture.IndexOf("\r\n", StringComparison.Ordinal) + "\r\n".Length;
		int end = capture.LastIndexOf("\r\n\r\r\r\u001b[9999B", StringComparison.Ordinal);
		return [.. capture[start..end].TrimStart('\r').Split("\r\n")];
	}

	/// <summary>Gets the case of a device type.</summary>
	/// <param name="deviceType">The device type, which is the key.</param>
	/// <returns>The case.</returns>
	public static PortPlatformCase For(string deviceType) =>
		All.FirstOrDefault(candidate => string.Equals(candidate.DeviceType, deviceType, StringComparison.Ordinal))
		?? throw new ArgumentOutOfRangeException(nameof(deviceType), deviceType, "No port platform case for this device type.");

	/// <summary>Gets the keys of the cases that satisfy a condition, as theory data (aliases are left out unless the condition asks for them).</summary>
	/// <param name="condition">The condition.</param>
	/// <returns>The theory data.</returns>
	public static TheoryData<string> Keys(Func<PortPlatformCase, bool> condition)
	{
		ArgumentNullException.ThrowIfNull(condition);

		return [.. All.Where(condition).Select(static candidate => candidate.Key)];
	}

	/// <summary>Renders a template for an interface name.</summary>
	/// <param name="template">The template, with <c>{0}</c> for the interface.</param>
	/// <param name="name">The interface name.</param>
	/// <returns>The command or line.</returns>
	public static string Render(string template, string name)
	{
		ArgumentNullException.ThrowIfNull(template);
		ArgumentNullException.ThrowIfNull(name);

		return template.Replace("{0}", name, StringComparison.Ordinal);
	}

	/// <summary>Renders the diagnostic commands for an interface name.</summary>
	/// <param name="name">The interface name.</param>
	/// <returns>The commands, in the order the flow runs them.</returns>
	public IReadOnlyList<string> Diagnostics(string name) => [.. DiagnosticCommands.Select(template => Render(template, name))];

	/// <summary>Renders the lines of a complete bounce for an interface name: the shutdown lines, then the lines that undo them.</summary>
	/// <param name="name">The interface name.</param>
	/// <returns>The lines, in order.</returns>
	public IReadOnlyList<string> Bounce(string name) => [.. ShutdownLines.Select(template => Render(template, name)), .. NoShutdownLines.Select(template => Render(template, name))];

	/// <summary>Gets the shutdown line a refusal strikes (the last of the shutdown lines: <c>shutdown</c>, or the one <c>set ... disable</c>).</summary>
	public string RejectedShutdownLine => Render(ShutdownLines[^1], LongName);

	/// <inheritdoc/>
	public override string ToString() => Key;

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

	private static IReadOnlyList<string> HuaweiDiagnostics { get; } =
	[
		"display interface {0}",
		"display interface description {0}",
		"display transceiver interface {0} verbose",
		"display poe power-state interface {0}",
		"display lldp neighbor interface {0}",
		"display logbuffer | include {0}",
	];
}
