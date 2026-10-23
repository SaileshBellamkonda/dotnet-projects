// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Detection;

/// <summary>
/// The device behind a detection test: what it prints at login, how it ends a line with its prompt, what it answers to the commands it knows, and what it says to the others.
/// </summary>
/// <remarks>
/// <para>
/// The replies of the three lab platforms (<c>nokia_srl</c>, <c>frr</c>, <c>vyos</c>) and of the shell are captures through a generic session of a real device; host names, addresses and times are made up. The
/// replies of the other platforms are written from the documented shape of their <c>show version</c>-style output and are <b>not</b> captured from a device: there is no lab image for them, so their signatures are
/// scripted only.
/// </para>
/// </remarks>
/// <param name="Platform">The platform the device is.</param>
/// <param name="Banner">What the device prints before its first prompt.</param>
/// <param name="Prompt">The prompt, with the line end before it.</param>
/// <param name="Replies">The output for each command the device knows.</param>
/// <param name="Unknown">What the device prints for a command it does not know.</param>
/// <param name="ExpectedAccuracy">The accuracy detection reports for the device.</param>
internal sealed record DetectionDevice(string Platform, string Banner, string Prompt, IReadOnlyDictionary<string, string> Replies, string Unknown, int ExpectedAccuracy)
{
	/// <summary>Attaches a scripted transport that behaves like the device.</summary>
	/// <param name="time">The fake clock.</param>
	/// <param name="withBanner">Whether the banner is printed at login.</param>
	/// <returns>The transport.</returns>
	internal ScriptedDeviceTransport Attach(ManualTimeProvider time, bool withBanner = true)
	{
		ScriptedDeviceTransport transport = new(time, Prompt);
		_ = transport.Emit((withBanner ? Banner : string.Empty) + Prompt);
		transport.Responder = write =>
		{
			string command = write.TrimEnd('\r', '\n');
			string output = Replies.TryGetValue(command, out string? reply) ? reply : Unknown;
			return [new ScriptChunk(command + "\r\n" + (output.Length == 0 ? string.Empty : output + "\r\n") + Prompt)];
		};
		return transport;
	}
}

/// <summary>
/// The devices of the detection tests.
/// </summary>
internal static class DetectionDevices
{
	private const string CISCO_UNKNOWN = "% Invalid input detected at '^' marker.";

	/// <summary>Gets Nokia SR Linux as a generic session sees it: a last-login line, a pause while the CLI starts, then the banner and the two-line prompt.</summary>
	internal static DetectionDevice Srl { get; } = new(
		"nokia_srl",
		"Last login: Sun Oct 25 04:43:32 2026 from 192.0.2.1\r\n\r\nLoading environment configuration file(s): ['/etc/opt/srlinux/srlinux.rc']\r\nWelcome to the Nokia SR Linux CLI.\r\n\r\n",
		"\r\n--{ running }--[  ]--\r\nA:admin@n1# ",
		Replies("show version", "-------------------------------------------------------------------------------\r\nHostname             : n1\r\nChassis Type         : 7220 IXR-D2L\r\nOS                   : SR Linux\r\nSoftware Version     : v26.7.2\r\n-------------------------------------------------------------------------------"),
		"Parsing error: Unknown token 'x'. Options are ['!', '#', '..', '/', 'acl', 'back', 'bash', 'bfd']",
		90);

	/// <summary>Gets FRRouting as a generic session sees it.</summary>
	internal static DetectionDevice Frr { get; } = new(
		"frr",
		"\r\n  FRRouting -- containerlab image\r\n\r\n% Can't open configuration file /etc/frr/vtysh.conf due to 'No such file or directory'.\r\n\r\nHello, this is FRRouting (version 10.7.1_git).\r\nCopyright 1996-2005 Kunihiro Ishiguro, et al.\r\n\r\n",
		"n1# ",
		Replies("show version", "FRRouting 10.7.1_git (n1) on Linux(6.6.87.2-microsoft-standard-WSL2).\r\nCopyright 1996-2005 Kunihiro Ishiguro, et al."),
		"% Unknown command: x",
		90);

	/// <summary>Gets VyOS as a generic session sees it: a bash login shell, which also answers <c>uname -a</c> with a Linux line.</summary>
	internal static DetectionDevice Vyos { get; } = new(
		"vyos",
		"Welcome to VyOS!\r\n\r\n * Documentation:  https://docs.vyos.io/en/latest\r\n\r\nLast login: Sun Oct 25 04:43:30 2026 from 192.0.2.1\r\n",
		"\r\nadmin@n1:~$ ",
		Replies("show version", "Version:          VyOS 2026.03\r\nRelease train:    circinus\r\nCopyright:        VyOS maintainers and contributors", "uname -a", "Linux n1 6.6.87.2-microsoft-standard-WSL2 #1 SMP PREEMPT_DYNAMIC Thu Jun  5 18:30:46 UTC 2025 x86_64 GNU/Linux"),
		"Invalid command: [x]",
		90);

	/// <summary>Gets a Linux shell.</summary>
	internal static DetectionDevice Linux { get; } = new(
		"linux",
		"Welcome to a lab host\r\n",
		"\r\nlab@host:~$ ",
		Replies("uname -a", "Linux host 6.8.0-45-generic #45-Ubuntu SMP PREEMPT_DYNAMIC Fri Aug 30 12:02:04 UTC 2024 x86_64 x86_64 x86_64 GNU/Linux"),
		"bash: x: command not found",
		75);

	/// <summary>
	/// Gets MikroTik RouterOS 7 as a generic session sees it: a login without options, so the prompt is drawn padded and again, and the reply to <c>/system resource print without-paging</c> is the listing the device
	/// printed to that command (with the padding of its lines). The device knows no other form of the probe: the plain <c>/system resource print</c> is answered as an unknown command here, because the probe of the
	/// platform is the form with the option, and a signature that sent the plain form would not be recognized.
	/// unverified: not captured at the login without options (the detection session logs in with the generic device type, so it never gets the options of the platform); the listing is the one printed at the
	/// sized login, and its lines are under 80 columns, so the wrap at 80 columns that the login without options shows for long lines would not apply to it.
	/// </summary>
	internal static DetectionDevice MikroTik { get; } = new(
		"mikrotik_routeros",
		string.Empty,
		"\r\n" + MikroTikCaptures.DefaultLoginWideBannerTail[MikroTikCaptures.DefaultLoginWideBannerTail.IndexOf("[admin@CHR]", StringComparison.Ordinal)..],
		Replies("/system resource print without-paging", ResourcePrintListing()),
		"bad command name x (line 1 column 1)",
		90);

	/// <summary>Gets the listing the device printed to the probe: the lines between the echo of the command and the prompt, as the device sent them (every line padded with spaces to the same width).</summary>
	/// <returns>The lines of the listing.</returns>
	internal static string ResourcePrintListing()
	{
		string capture = MikroTikCaptures.SizedSystemResourcePrintWithoutPaging;
		int start = capture.IndexOf("\r\n", StringComparison.Ordinal) + "\r\n".Length;
		int end = capture.LastIndexOf("\r\n\r\r\r\u001b[9999B", StringComparison.Ordinal);
		return capture[start..end].TrimStart('\r').TrimEnd('\r', '\n');
	}

	/// <summary>Gets every device, one per platform that carries signatures.</summary>
	internal static IReadOnlyList<DetectionDevice> All { get; } =
	[
		Srl,
		Frr,
		Vyos,
		Linux,
		MikroTik,
		new("cisco_ios", string.Empty, "\r\nrouter#", Replies("show version", "Cisco IOS Software, C2960 Software (C2960-LANBASEK9-M), Version 12.2(55)SE12, RELEASE SOFTWARE (fc1)\r\nCopyright (c) 1986-2016 by Cisco Systems, Inc."), CISCO_UNKNOWN, 90),
		new("cisco_ios", string.Empty, "\r\nrouter#", Replies("show version", "Cisco IOS XE Software, Version 17.06.03\r\nCisco IOS Software [Bengaluru], Virtual XE Software (X86_64_LINUX_IOSD-UNIVERSALK9-M), Version 17.6.3"), CISCO_UNKNOWN, 90),
		new("cisco_nxos", string.Empty, "\r\nswitch# ", Replies("show version", "Cisco Nexus Operating System (NX-OS) Software\r\nTAC support: http://www.cisco.com/tac"), CISCO_UNKNOWN, 90),
		new("cisco_xr", string.Empty, "\r\nRP/0/RP0/CPU0:xr# ", Replies("show version", "Cisco IOS XR Software, Version 7.5.2\r\nCopyright (c) 2013-2022 by Cisco Systems, Inc."), "% Invalid input detected at '^' marker.", 90),
		new("cisco_asa", string.Empty, "\r\nciscoasa# ", Replies("show version", "Cisco Adaptive Security Appliance Software Version 9.16(2)\r\nSSP Operating System Version 2.10(1.2)"), CISCO_UNKNOWN, 90),
		new("arista_eos", string.Empty, "\r\nswitch> ", Replies("show version", "Arista vEOS\r\nHardware version:\r\nSoftware image version: 4.28.0F"), "% Invalid input", 90),
		new("juniper_junos", string.Empty, "\r\nlab@vsrx> ", Replies("show version", "Hostname: vsrx\r\nModel: vsrx\r\nJunos: 21.4R3-S3.4\r\nJUNOS OS Kernel 64-bit XEN [20220718.0aa0a47_builder_stable_11]"), "unknown command.", 90),
		new("paloalto_panos", string.Empty, "\r\nadmin@PA-VM> ", Replies("show system info", "hostname: PA-VM\r\nip-address: 192.0.2.10\r\nmodel: PA-VM\r\nsw-version: 10.2.3"), "Unknown command: show", 90),
		new("fortinet", string.Empty, "\r\nFGT-VM64 # ", Replies("get system status", "Version: FortiGate-VM64-KVM v7.2.5,build1517,230731 (GA.F)\r\nVirus-DB: 1.00000(2018-04-09 18:07)"), "Unknown action 0", 90),
		new("huawei", string.Empty, "\r\n<HUAWEI>", Replies("display version", "Huawei Versatile Routing Platform Software\r\nVRP (R) software, Version 5.170 (AR2200 V200R010C10SPC800)\r\nCopyright (C) 2011-2020 HUAWEI TECH CO., LTD"), "Error: Unrecognized command found at '^' position.", 75),
		new("huawei_vrpv8", string.Empty, "\r\n<CE6850>", Replies("display version", "Huawei Versatile Routing Platform Software\r\nVRP (R) software, Version 8.150 (CE6850EI V200R005C10SPC800)\r\nCopyright (C) 2012-2020 Huawei Technologies Co., Ltd."), "Error: Unrecognized command found at '^' position.", 90),
	];

	/// <summary>Creates a scripted transport that answers nothing by itself.</summary>
	/// <param name="time">The fake clock.</param>
	/// <param name="prompt">The prompt printed by the default behaviour.</param>
	/// <returns>The transport.</returns>
	internal static ScriptedDeviceTransport Blank(ManualTimeProvider time, string prompt = "host$ ") => new(time, prompt);

	/// <summary>Gets a device by the platform it is and the order among the devices of the same platform.</summary>
	/// <param name="platform">The platform.</param>
	/// <param name="index">The zero-based position among the devices of that platform.</param>
	/// <returns>The device.</returns>
	internal static DetectionDevice Of(string platform, int index = 0) => All.Where(device => device.Platform == platform).ElementAt(index);

	private static Dictionary<string, string> Replies(params ReadOnlySpan<string> pairs)
	{
		Dictionary<string, string> replies = [];
		for (int index = 0; index < pairs.Length; index += 2)
		{
			replies[pairs[index]] = pairs[index + 1];
		}

		return replies;
	}
}
