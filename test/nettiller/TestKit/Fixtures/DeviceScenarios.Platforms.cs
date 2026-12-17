// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.Fixtures;

internal static partial class DeviceScenarios
{
	private static DeviceScenario Ios(string deviceType) => new()
	{
		DeviceType = deviceType,
		ShowCommand = "show version",
		ShowExpected = "15.2(4)M",
		HasEnable = true,
		Create = () =>
		{
			CiscoIosScript script = new("router", ScriptedCredentials.SECRET, startPrivileged: false);
			script.ShowOutputs["show version"] = ["Cisco IOS Software, Version 15.2(4)M", "router uptime is 1 week"];
			script.ShowOutputs["show running-config"] = [.. IosLikeRedaction("router").Output];
			return new ScriptedDevice(script.Attach, () => script.AppliedConfig, () => script.AppliedConfig, () => [], () => script.SaveCount, () => script.LoggedOut, script.ShowOutputs, script.RejectedConfig);
		},
		Config = new ConfigCase
		{
			Lines = ["interface GigabitEthernet0/1", "description uplink"],
			Options = Plain(),
			RejectedLine = "bogus nonsense",
			ErrorPattern = "Invalid input",
			SupportsSave = true,
		},
		Redaction = IosLikeRedaction("HOST"),
	};

	private static DeviceScenario Nxos() => new()
	{
		DeviceType = "cisco_nxos",
		ShowCommand = "show version",
		ShowExpected = "NX-OS",
		HasEnable = true,
		Create = () =>
		{
			NxosScript script = new("switch", ScriptedCredentials.SECRET, startPrivileged: false);
			script.ShowOutputs["show version"] = ["Cisco Nexus Operating System (NX-OS) Software", "  NXOS: version 9.3(8)"];
			script.ShowOutputs["show running-config"] = [.. IosLikeRedaction("switch").Output];
			return new ScriptedDevice(script.Attach, () => script.AppliedConfig, () => script.AppliedConfig, () => [], () => script.SaveCount, () => script.LoggedOut, script.ShowOutputs, script.RejectedConfig);
		},
		Config = new ConfigCase
		{
			Lines = ["interface Ethernet1/1", "description uplink"],
			Options = Plain(),
			RejectedLine = "bogus nonsense",
			ErrorPattern = "Invalid command",
			SupportsSave = true,
		},
		Redaction = IosLikeRedaction("HOST"),
	};

	private static DeviceScenario Asa() => new()
	{
		DeviceType = "cisco_asa",
		ShowCommand = "show version",
		ShowExpected = "9.16(4)",
		HasEnable = true,

		// Without a secret the ASA driver logs in to privileged mode with the "login" command, so the prompt is privileged either way.
		PromptBeforeEnable = "#",
		Create = () =>
		{
			AsaScript script = new("ciscoasa", ScriptedCredentials.SECRET, ScriptedCredentials.USER, ScriptedCredentials.PASSWORD, startPrivileged: false);
			script.ShowOutputs["show version"] = ["Cisco Adaptive Security Appliance Software Version 9.16(4)"];
			script.ShowOutputs["show running-config"] = [.. IosLikeRedaction("ciscoasa").Output];
			return new ScriptedDevice(script.Attach, () => script.AppliedConfig, () => script.AppliedConfig, () => [], () => script.SaveCount, () => script.LoggedOut, script.ShowOutputs, script.RejectedConfig);
		},
		Config = new ConfigCase
		{
			Lines = ["interface GigabitEthernet0/1", "description uplink"],
			Options = Plain(),
			RejectedLine = "bogus nonsense",
			ErrorPattern = "Invalid input",
			SupportsSave = true,
		},
		Redaction = IosLikeRedaction("HOST"),
	};

	private static DeviceScenario Eos() => new()
	{
		DeviceType = "arista_eos",
		ShowCommand = "show version",
		ShowExpected = "vEOS",
		HasEnable = true,
		Create = () =>
		{
			EosScript script = new("arista1", ScriptedCredentials.SECRET, startPrivileged: false);
			script.ShowOutputs["show version"] = ["Arista vEOS-lab", "Software image version: 4.31.2F"];
			script.ShowOutputs["show running-config"] = [.. IosLikeRedaction("arista1").Output];
			return new ScriptedDevice(script.Attach, () => script.AppliedConfig, () => script.AppliedConfig, () => [], () => script.SaveCount, () => script.LoggedOut, script.ShowOutputs, script.RejectedConfig);
		},
		Config = new ConfigCase
		{
			Lines = ["interface Ethernet1", "description uplink"],
			Options = Plain(),
			RejectedLine = "bogus nonsense",
			ErrorPattern = "Invalid input",
			SupportsSave = true,
		},
		Redaction = IosLikeRedaction("HOST"),
	};

	private static DeviceScenario Frr() => new()
	{
		DeviceType = "frr",
		ShowCommand = "show version",
		ShowExpected = "FRRouting 10.7.1",
		Create = () =>
		{
			FrrScript script = new("n1");
			script.ShowOutputs["show version"] = ["FRRouting 10.7.1_git (n1) on Linux(6.6.87.2-microsoft-standard-WSL2).", "Copyright 1996-2005 Kunihiro Ishiguro, et al."];
			script.ShowOutputs[_frrConfig.Command] = [.. _frrConfig.Output];
			return new ScriptedDevice(script.Attach, () => script.AppliedConfig, () => script.AppliedConfig, () => [], () => script.SaveCount, () => script.LoggedOut, script.ShowOutputs, script.RejectedConfig);
		},
		Config = new ConfigCase
		{
			Lines = ["interface eth1", "description uplink"],
			Options = Plain(),
			RejectedLine = "bogus nonsense",
			ErrorPattern = "% Unknown command",
			SupportsSave = true,
		},
		Redaction = _frrConfig,
	};

	private static DeviceScenario NokiaSrl() => new()
	{
		DeviceType = "nokia_srl",
		ShowCommand = "show version",
		ShowExpected = "SR Linux",
		Create = () =>
		{
			NokiaSrlScript script = new("n1", ScriptedCredentials.USER);
			script.ShowOutputs["show version"] = NokiaSrlCaptures.Body(NokiaSrlCaptures.ShowVersion).Split('\n');
			script.ShowOutputs[_nokiaSrlConfig.Command] = [.. _nokiaSrlConfig.Output];
			return new ScriptedDevice(script.Attach, () => [.. script.Candidate, .. script.Running], () => script.Running, () => script.Commits, () => script.SaveCount, () => script.LoggedOut, script.ShowOutputs, script.RejectedConfig);
		},
		Config = new ConfigCase
		{
			Lines = ["set / system information location \"nt-it\"", "set / system information contact \"noc\""],
			Options = Committing(),
			RejectedLine = "set / bogus-path foo",
			ErrorPattern = "Parsing error",
			CommitModel = true,
		},
		Redaction = _nokiaSrlConfig,
	};

	// RouterOS has no configuration mode and nothing to commit or save: a line takes effect when it is entered. The login name carries options after a plus sign, so the server accepts them.
	private static DeviceScenario MikroTik() => new()
	{
		DeviceType = "mikrotik_routeros",
		ShowCommand = "/system resource print",
		ShowExpected = "version: 7.23.8",
		AcceptsLoginOptions = true,
		Create = () =>
		{
			MikroTikScript script = new("CHR", ScriptedCredentials.USER);
			return new ScriptedDevice(script.Attach, () => script.Applied, () => script.Applied, () => [], () => 0, () => script.LoggedOut, script.ShowOutputs, script.RejectedConfig);
		},
		Config = new ConfigCase
		{
			Lines = ["/interface bridge add name=br-lab", "/interface vlan add name=vlan-lab vlan-id=10 interface=br-lab"],
			Options = Plain(),
			RejectedLine = "/bogus",
			ErrorPattern = "bad command name",
		},
	};

	private static DeviceScenario Xr() => new()
	{
		DeviceType = "cisco_xr",
		ShowCommand = "show version",
		ShowExpected = "7.5.2",
		Create = () =>
		{
			XrScript script = new("router");
			script.ShowOutputs["show version"] = ["Cisco IOS XR Software, Version 7.5.2", "router uptime is 3 days"];
			script.ShowOutputs["show running-config"] = [.. IosLikeRedaction("router").Output];
			return new ScriptedDevice(script.Attach, () => [.. script.Candidate, .. script.Running], () => script.Running, () => script.Commits, () => 0, () => script.LoggedOut, script.ShowOutputs, script.RejectedConfig);
		},
		Config = new ConfigCase
		{
			Lines = ["interface GigabitEthernet0/0/0/0", "description uplink"],
			Options = Committing(),
			RejectedLine = "bogus nonsense",
			ErrorPattern = "Invalid input",
			CommitModel = true,
		},
		Redaction = IosLikeRedaction("HOST"),
	};

	private static DeviceScenario Junos(string deviceType) => new()
	{
		DeviceType = deviceType,
		ShowCommand = "show version",
		ShowExpected = "Junos: 21.4R3",
		Create = () =>
		{
			JunosScript script = new("junos1", ScriptedCredentials.USER);
			script.ShowOutputs["show version"] = ["Hostname: junos1", "Junos: 21.4R3-S2.3"];
			script.ShowOutputs[_junosConfig.Command] = [.. _junosConfig.Output];
			return new ScriptedDevice(script.Attach, () => [.. script.Candidate, .. script.Running], () => script.Running, () => script.Commits, () => 0, () => script.LoggedOut, script.ShowOutputs, script.RejectedConfig);
		},
		Config = new ConfigCase
		{
			Lines = ["set interfaces ge-0/0/0 description uplink"],
			Options = Committing(),
			RejectedLine = "set bogus nonsense",
			ErrorPattern = "syntax error",
			CommitModel = true,
		},
		Redaction = _junosConfig,
	};

	private static DeviceScenario Panos() => new()
	{
		DeviceType = "paloalto_panos",
		ShowCommand = "show system info",
		ShowExpected = "PA-VM",
		// The simulated commit takes 30 s of fake time; shorten it and let the pump cover it.
		DelayedOutputWindow = TimeSpan.FromSeconds(10),
		Create = () =>
		{
			PanosScript script = new("PA-VM", ScriptedCredentials.USER) { CommitDuration = TimeSpan.FromSeconds(3) };
			script.ShowOutputs["show system info"] = ["hostname: PA-VM", "model: PA-VM", "sw-version: 10.1.6"];
			script.ShowOutputs[_panosConfig.Command] = [.. _panosConfig.Output];
			return new ScriptedDevice(script.Attach, () => [.. script.Candidate, .. script.Running], () => script.Running, () => script.Commits, () => 0, () => script.LoggedOut, script.ShowOutputs, script.RejectedConfig);
		},
		Config = new ConfigCase
		{
			Lines = ["set deviceconfig system hostname fw1"],
			Options = Committing(),
			RejectedLine = "set bogus nonsense",
			ErrorPattern = "Invalid syntax",
			CommitModel = true,
		},
		Redaction = _panosConfig,
	};

	private static DeviceScenario Fortinet() => new()
	{
		DeviceType = "fortinet",
		ShowCommand = "get system status",
		ShowExpected = "FortiGate-VM64",
		Create = () =>
		{
			FortinetScript script = new("FGT-01");
			script.ShowOutputs["get system status"] = ["Version: FortiGate-VM64 v7.0.5", "Hostname: FGT-01"];
			script.ShowOutputs[_fortinetConfig.Command] = [.. _fortinetConfig.Output];
			return new ScriptedDevice(script.Attach, () => script.AppliedConfig, () => script.AppliedConfig, () => [], () => 0, () => script.LoggedOut, script.ShowOutputs, script.RejectedConfig);
		},
		Config = new ConfigCase
		{
			Lines = ["config system interface", "edit port1", "set alias uplink", "next", "end"],
			Options = Plain(),
			RejectedLine = "set bogus nonsense",
			ErrorPattern = "command parse error|Command fail",
		},
		Redaction = _fortinetConfig,
	};

	private static DeviceScenario Huawei(string deviceType, bool vrpv8) => new()
	{
		DeviceType = deviceType,
		ShowCommand = "display version",
		ShowExpected = "VRP",
		Create = () =>
		{
			HuaweiScript script = new("HUAWEI", vrpv8);
			script.ShowOutputs["display version"] = ["Huawei Versatile Routing Platform Software", "VRP (R) software, Version 5.170"];
			script.ShowOutputs[_huaweiConfig.Command] = [.. _huaweiConfig.Output];
			return new ScriptedDevice(
				script.Attach,
				() => script.AppliedConfig,
				() => vrpv8 ? script.Running : script.AppliedConfig,
				() => script.Commits,
				() => script.SaveCount,
				() => script.LoggedOut,
				script.ShowOutputs,
				script.RejectedConfig);
		},
		Config = new ConfigCase
		{
			Lines = ["interface GigabitEthernet0/0/1", "description uplink"],
			Options = vrpv8 ? Committing() : Plain(),
			RejectedLine = "bogus nonsense",
			ErrorPattern = "Unrecognized command",
			CommitModel = vrpv8,
			SupportsSave = !vrpv8,
		},
		Redaction = _huaweiConfig,
	};

	private static DeviceScenario Vyos(string deviceType) => new()
	{
		DeviceType = deviceType,
		ShowCommand = "show version",
		ShowExpected = "VyOS 1.3.3",
		Create = () =>
		{
			VyosScript script = new("vyos", ScriptedCredentials.USER);
			script.ShowOutputs["show version"] = ["Version:          VyOS 1.3.3", "Release train:    equuleus"];
			script.ShowOutputs[_vyosConfig.Command] = [.. _vyosConfig.Output];
			return new ScriptedDevice(script.Attach, () => [.. script.Candidate, .. script.Running], () => script.Running, () => script.Commits, () => script.SaveCount, () => script.LoggedOut, script.ShowOutputs, script.RejectedConfig);
		},
		Config = new ConfigCase
		{
			Lines = ["set system host-name edge"],
			Options = Committing(),
			RejectedLine = "set bogus nonsense",

			// What a real VyOS prints for a rejected set (VyosCaptures.SET_BOGUS_PATH): "Configuration path: [bogus] is not valid" and "Set failed".
			ErrorPattern = "Set failed",
			CommitModel = true,
		},
		Redaction = _vyosConfig,
	};

	private static DeviceScenario Linux() => new()
	{
		DeviceType = "linux",
		ShowCommand = "uname -sr",
		ShowExpected = "Linux 6.8.0",
		HasEnable = true,
		PromptBeforeEnable = "$",
		Create = () =>
		{
			LinuxShellScript script = new(ScriptedCredentials.USER, "linux01", ScriptedCredentials.SECRET);
			script.Outputs["uname -sr"] = ["Linux 6.8.0-45-generic"];
			script.Outputs["cat /etc/app.conf"] = ["db_host=10.0.0.5", "password=hunter2pass"];
			return new ScriptedDevice(script.Attach, () => [], () => [], () => [], () => 0, () => script.LoggedOut, script.Outputs, null);
		},
		Redaction = new RedactionCase("cat /etc/app.conf", ["db_host=10.0.0.5", "password=hunter2pass"], ["hunter2pass"], ExplicitCommand: true),
	};

	private static DeviceScenario Generic(string deviceType) => new()
	{
		DeviceType = deviceType,
		ShowCommand = "show clock",
		ShowExpected = "12:00:00 UTC",
		Create = () =>
		{
			CiscoIosScript script = new("router", ScriptedCredentials.SECRET, startPrivileged: true);
			script.ShowOutputs["show clock"] = ["12:00:00 UTC"];
			return new ScriptedDevice(script.Attach, () => script.AppliedConfig, () => script.AppliedConfig, () => [], () => script.SaveCount, () => script.LoggedOut, script.ShowOutputs, script.RejectedConfig);
		},
	};

	private static string[] IosLikeConfig(string hostname) =>
	[
		"Building configuration...",
		string.Concat("hostname ", hostname),
		ENABLE_LINE,
		PASSWORD_LINE,
		COMMUNITY_LINE,
		"end",
	];

	private static RedactionCase IosLikeRedaction(string hostname) =>
		new("show running-config", IosLikeConfig(hostname), ["$1$vK3d$Qm4zTb8LcWn2PdYe6RjXa1", "hunter2pass", "S3cretComm"]);
}
