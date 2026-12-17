// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.Fixtures;

/// <summary>
/// The catalogue that maps every SSH device type of the driver registry to a transcript simulator and the expectations of its tests.
/// </summary>
/// <remarks>
/// The catalogue is checked against <see cref="AllDrivers.Registry"/> (see <c>ScriptedDeviceCatalogueTests</c>): a device type that a
/// future driver registers and that has no scenario here fails that test, so a new driver cannot silently miss the real-SSH suite.
/// </remarks>
internal static partial class DeviceScenarios
{
	private const string PASSWORD_LINE = "username admin password 0 hunter2pass";

	private const string ENABLE_LINE = "enable secret 5 $1$vK3d$Qm4zTb8LcWn2PdYe6RjXa1";

	private const string COMMUNITY_LINE = "snmp-server community S3cretComm RO";

	private static readonly string[] _iosAliases = ["cisco_xe", "cisco_ioswlc"];

	private static readonly string[] _vyosAliases = ["vyatta_vyos", "brocade_vyos"];

	private static readonly string[] _genericAliases = ["generic_termserver", "terminal_server"];

	private static readonly Lazy<IReadOnlyList<DeviceScenario>> _all = new(Build);

	private static readonly RedactionCase _junosConfig = new(
		"show configuration",
		[
			"version 21.4R3-S2.3;",
			"system {",
			"    root-authentication {",
			"        encrypted-password \"$6$abcdefgh$ijklmnopqrstuvwxyz0123456789\"; ## SECRET-DATA",
			"    }",
			"}",
			"snmp {",
			"    community S3cretComm {",
			"        authorization read-only;",
			"    }",
			"}",
		],
		["$6$abcdefgh$ijklmnopqrstuvwxyz0123456789", "S3cretComm"]);

	private static readonly RedactionCase _panosConfig = new(
		"show config running",
		[
			"<config version=\"10.1.0\">",
			"  <mgt-config><users><entry name=\"admin\"><phash>$1$abcdefgh$ijklmnopqrstuvwx</phash></entry></users></mgt-config>",
			"  <snmp-setting><access-setting><version><v2c><snmp-community-string>S3cretComm</snmp-community-string></v2c></version></access-setting></snmp-setting>",
			"</config>",
		],
		["$1$abcdefgh$ijklmnopqrstuvwx", "S3cretComm"]);

	private static readonly RedactionCase _fortinetConfig = new(
		"show full-configuration",
		[
			"config system admin",
			"    edit \"admin\"",
			"        set password ENC SH2abcdefghijklmnopqrstuv",
			"    next",
			"end",
		],
		["SH2abcdefghijklmnopqrstuv"]);

	private static readonly RedactionCase _huaweiConfig = new(
		"display current-configuration",
		[
			"#",
			"sysname HUAWEI",
			"#",
			"local-user admin password cipher %^%#abcdefghijklmnop%^%#",
			"snmp-agent community read cipher S3cretComm",
			"#",
			"return",
		],
		["abcdefghijklmnop", "S3cretComm"]);

	// The shape of FRR's "show running-config" (a captured one has no secrets, so these lines are added): vty and enable passwords, a BGP neighbor password, an OSPF digest key.
	private static readonly RedactionCase _frrConfig = new(
		"show running-config",
		[
			"Building configuration...",
			"Current configuration:",
			"!",
			"frr version 10.7.1_git",
			"frr defaults traditional",
			"hostname n1",
			"password FrrVtyPw42",
			"enable password FrrEnablePw42",
			"!",
			"router bgp 65001",
			" neighbor 10.0.0.2 password BgpNbrPw77",
			"exit",
			"!",
			"interface eth1",
			" ip ospf message-digest-key 1 md5 OspfMd5Key99",
			"exit",
			"!",
			"end",
		],
		["FrrVtyPw42", "FrrEnablePw42", "BgpNbrPw77", "OspfMd5Key99"]);

	// The shapes SR Linux prints its secrets in ($aes1$ blobs for a TLS key and an SNMP community, a yescrypt hash for a user); the values are made up (see NokiaSrlCaptures).
	private static readonly RedactionCase _nokiaSrlConfig = new("info from running /", NokiaSrlCaptures.InfoRunningSecretShapes, NokiaSrlCaptures.InfoRunningSecrets);

	// Brace format, as "show configuration" prints it. A real VyOS 2026.03 prints the trap community in clear (VyosCaptures.ShowConfigurationLines), unlike the hash, which it masks itself.
	private static readonly RedactionCase _vyosConfig = new(
		"show configuration",
		[
			"service {",
			"    snmp {",
			"        trap-target 192.0.2.5 {",
			"            community SECRETTRAP",
			"        }",
			"    }",
			"}",
			"system {",
			"    login {",
			"        user vyos {",
			"            authentication {",
			"                encrypted-password $6$abcdefgh$ijklmnopqrstuvwxyz0123",
			"            }",
			"        }",
			"    }",
			"}",
		],
		["$6$abcdefgh$ijklmnopqrstuvwxyz0123", "SECRETTRAP"]);

	/// <summary>Gets every scenario, primary ones and aliases, ordered by device type.</summary>
	public static IReadOnlyList<DeviceScenario> All => _all.Value;

	/// <summary>Gets the device types of every scenario, ordered.</summary>
	public static IReadOnlyList<string> DeviceTypes => [.. All.Select(static scenario => scenario.DeviceType)];

	/// <summary>Gets the scenarios that own a simulator (not aliases), as xunit theory data.</summary>
	public static TheoryData<string> PrimaryTheoryData => [.. All.Where(static scenario => scenario.IsPrimary).Select(static scenario => scenario.DeviceType)];

	/// <summary>Gets every scenario, aliases included, as xunit theory data.</summary>
	public static TheoryData<string> AllTheoryData => [.. DeviceTypes];

	/// <summary>Gets the primary scenarios that have a configuration mode, as xunit theory data.</summary>
	public static TheoryData<string> ConfigurableTheoryData => [.. All.Where(static scenario => scenario.IsPrimary && scenario.Config is not null).Select(static scenario => scenario.DeviceType)];

	/// <summary>Gets the primary scenarios that print a configuration, as xunit theory data.</summary>
	public static TheoryData<string> RedactableTheoryData => [.. All.Where(static scenario => scenario.IsPrimary && scenario.Redaction is not null).Select(static scenario => scenario.DeviceType)];

	/// <summary>Gets the primary scenarios with an enable mode (or <c>sudo</c>), as xunit theory data.</summary>
	public static TheoryData<string> EnableTheoryData => [.. All.Where(static scenario => scenario.IsPrimary && scenario.HasEnable).Select(static scenario => scenario.DeviceType)];

	/// <summary>Gets the primary scenarios that use a commit model, as xunit theory data.</summary>
	public static TheoryData<string> CommitModelTheoryData => [.. All.Where(static scenario => scenario.IsPrimary && scenario.Config is { CommitModel: true }).Select(static scenario => scenario.DeviceType)];

	/// <summary>Finds the scenario of a device type.</summary>
	/// <param name="deviceType">The registered device type.</param>
	/// <returns>The scenario.</returns>
	public static DeviceScenario For(string deviceType) =>
		All.FirstOrDefault(scenario => string.Equals(scenario.DeviceType, deviceType, StringComparison.Ordinal))
		?? throw new ArgumentOutOfRangeException(nameof(deviceType), deviceType, "No scripted scenario for this device type.");

	private static List<DeviceScenario> Build()
	{
		List<DeviceScenario> scenarios = [];

		DeviceScenario ios = Ios("cisco_ios");
		scenarios.Add(ios);
		scenarios.AddRange(_iosAliases.Select(alias => ios with { DeviceType = alias, IsPrimary = false }));
		scenarios.Add(Nxos());
		scenarios.Add(Xr());
		scenarios.Add(Asa());
		scenarios.Add(Eos());
		scenarios.Add(Frr());
		scenarios.Add(NokiaSrl());
		scenarios.Add(MikroTik());

		DeviceScenario junos = Junos("juniper_junos");
		scenarios.Add(junos);
		scenarios.Add(junos with { DeviceType = "juniper", IsPrimary = false });
		scenarios.Add(Panos());
		scenarios.Add(Fortinet());

		DeviceScenario huawei = Huawei("huawei", vrpv8: false);
		scenarios.Add(huawei);
		scenarios.Add(huawei with { DeviceType = "huawei_vrp", IsPrimary = false });
		scenarios.Add(Huawei("huawei_vrpv8", vrpv8: true));

		DeviceScenario vyos = Vyos("vyos");
		scenarios.Add(vyos);
		scenarios.AddRange(_vyosAliases.Select(alias => vyos with { DeviceType = alias, IsPrimary = false }));

		scenarios.Add(Linux());

		DeviceScenario generic = Generic("generic");
		scenarios.Add(generic);
		scenarios.AddRange(_genericAliases.Select(alias => generic with { DeviceType = alias, IsPrimary = false }));

		return [.. scenarios.OrderBy(static scenario => scenario.DeviceType, StringComparer.Ordinal)];
	}

	private static ConfigOptions Plain() => new() { SaveAfter = false };

	private static ConfigOptions Committing() => new() { CommitAfter = true };
}
