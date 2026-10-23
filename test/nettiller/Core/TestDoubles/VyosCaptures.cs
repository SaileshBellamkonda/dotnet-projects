// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Verbatim transcripts of a real VyOS CLI over SSH, the fixtures the <c>vyos</c> driver, the redaction corpus and the detection tests are written against.
/// </summary>
/// <remarks>
/// <para>
/// Provenance: image <c>ghcr.io/gold-bull/vyos-stream:latest</c> (VyOS 2026.03, release train <c>circinus</c>, build UUID <c>3969e1c7-a4bb-459a-ac7f-54749c153d21</c>,
/// build commit <c>1cac4fd63750b0</c>; the image digest was not recorded), deployed with <c>ContainerLab</c> as <c>kind: vyosnetworks_vyos</c> with node name <c>n1</c>,
/// captured on 2026-10-09 through an SSH.NET shell stream logged in as <c>admin</c>. Each member is the byte stream that arrived after one input line (or at login), with
/// the line breaks the device sent: <c>\r\n</c>, and <c>\r\r\n</c> after the <c>[edit]</c> context line and after <c>Last login</c>. The prompts are the device's:
/// <c>admin@n1:~$ </c> in operational mode (the host name is the node name) and <c>[edit]\r\r\nadmin@n1# </c> in configuration mode, both with a trailing space.
/// </para>
/// <para>
/// Not verbatim, on purpose: the two PKI certificate lines are cut to their first 72 characters (the real ones are about 1.3 kB of public base64), and the secret values of the
/// <c>show configuration commands</c> capture (the PKI private key, the API key, and the SHA-512 hashes of the lab users) are replaced by made-up values of the same shape,
/// so that no real key material is stored. The values <c>BGPSECRET</c> and <c>SECRETTRAP</c> are the made-up inputs of the capture session itself.
/// </para>
/// <para>
/// Two timing facts are modeled by the members and not by the text: the prompt after a <c>commit</c> arrives late (more than 2.5 s later, in a later chunk), so a commit reply is
/// given as its body (<see cref="COMMIT_FAILED"/>, <see cref="COMMIT_WITH_WARNING"/>) and the prompt that follows it (<see cref="CONFIG_PROMPT"/>) separately. A <c>set</c> that VyOS
/// rejects answers at once with the text of <see cref="SET_BOGUS_PATH"/>; a <c>set</c> that only fails at commit time is accepted silently (<see cref="SET_ACCEPTED"/>).
/// </para>
/// </remarks>
internal static class VyosCaptures
{
	/// <summary>The login user of the captures.</summary>
	public const string USER = "admin";

	/// <summary>The host name of the captures, which is the containerlab node name.</summary>
	public const string HOST = "n1";

	/// <summary>The base prompt the driver derives: <c>user@hostname</c>.</summary>
	public const string BASE_PROMPT = "admin@n1";

	/// <summary>The operational prompt, with its trailing space.</summary>
	public const string OPERATIONAL_PROMPT = "admin@n1:~$ ";

	/// <summary>The configuration-mode prompt: the <c>[edit]</c> context line ends in <c>\r\r\n</c>, then the prompt with its trailing space.</summary>
	public const string CONFIG_PROMPT = "[edit]\r\r\nadmin@n1# ";

	/// <summary>The long banner the device prints at login, up to the first prompt.</summary>
	public const string INITIAL =
		"Welcome to VyOS!\r\n"
		+ "\r\n"
		+ "   ┌── ┐\r\n"
		+ "   . VyOS 2026.03\r\n"
		+ "   └ ──┘  circinus\r\n"
		+ "\r\n"
		+ " * Documentation:  https://docs.vyos.io/en/latest\r\n"
		+ " * Project news:   https://blog.vyos.io\r\n"
		+ " * Bug reports:    https://vyos.dev\r\n"
		+ "\r\n"
		+ "You can change this banner using \"set system login banner post-login\" command.\r\n"
		+ "\r\n"
		+ "VyOS is a free software distribution that includes multiple components,\r\n"
		+ "you can check individual component licenses under /usr/share/doc/*/copyright\r\n"
		+ "\r\n"
		+ "---\r\n"
		+ "WARNING: This is a technology preview for future LTS release and may contain\r\n"
		+ "         unaddressed issues. Consider carefully before using it in production.\r\n"
		+ "\r\n"
		+ "\r\n"
		+ OPERATIONAL_PROMPT;

	/// <summary>The banner of a later login: the same text plus the <c>Last login</c> line, which ends in <c>\r\r\n</c>.</summary>
	public const string INITIAL_RELOGIN =
		"Welcome to VyOS!\r\n"
		+ "\r\n"
		+ "   ┌── ┐\r\n"
		+ "   . VyOS 2026.03\r\n"
		+ "   └ ──┘  circinus\r\n"
		+ "\r\n"
		+ " * Documentation:  https://docs.vyos.io/en/latest\r\n"
		+ " * Project news:   https://blog.vyos.io\r\n"
		+ " * Bug reports:    https://vyos.dev\r\n"
		+ "\r\n"
		+ "You can change this banner using \"set system login banner post-login\" command.\r\n"
		+ "\r\n"
		+ "VyOS is a free software distribution that includes multiple components,\r\n"
		+ "you can check individual component licenses under /usr/share/doc/*/copyright\r\n"
		+ "\r\n"
		+ "---\r\n"
		+ "WARNING: This is a technology preview for future LTS release and may contain\r\n"
		+ "         unaddressed issues. Consider carefully before using it in production.\r\n"
		+ "\r\n"
		+ "\r\n"
		+ "Last login: Fri Oct  9 12:51:13 2026 from 192.168.127.1\r\r\n"
		+ OPERATIONAL_PROMPT;

	/// <summary>The reply to <c>set terminal width 512</c> (silent).</summary>
	public const string SET_TERMINAL_WIDTH = "set terminal width 512\r\n" + OPERATIONAL_PROMPT;

	/// <summary>The reply to <c>set terminal length 0</c> (silent).</summary>
	public const string SET_TERMINAL_LENGTH = "set terminal length 0\r\n" + OPERATIONAL_PROMPT;

	/// <summary>The reply to <c>show version</c> in operational mode.</summary>
	public const string SHOW_VERSION =
		"show version\r\n"
		+ "Version:          VyOS 2026.03\r\n"
		+ "Release train:    circinus\r\n"
		+ "Release flavor:   generic\r\n"
		+ "\r\n"
		+ "Built by:         autobuild@vyos.net\r\n"
		+ "Built on:         Wed 18 Mar 2026 20:03 UTC\r\n"
		+ "Build UUID:       3969e1c7-a4bb-459a-ac7f-54749c153d21\r\n"
		+ "Build commit ID:  1cac4fd63750b0\r\n"
		+ "\r\n"
		+ "Architecture:     x86_64\r\n"
		+ "Boot via:         livecd\r\n"
		+ "System type:      Microsoft Hyper-V guest\r\n"
		+ "\r\n"
		+ "Hardware vendor:  Unknown\r\n"
		+ "Hardware model:   Unknown\r\n"
		+ "Hardware S/N:     Unknown\r\n"
		+ "Hardware UUID:    Unknown\r\n"
		+ "\r\n"
		+ "Copyright:        VyOS maintainers and contributors\r\n"
		+ OPERATIONAL_PROMPT;

	/// <summary>The reply to <c>uname -a</c>: the VyOS shell is a Linux shell, which is why the <c>linux</c> detection signature matches a VyOS device too.</summary>
	public const string UNAME_A =
		"uname -a\r\n"
		+ "Linux n1 6.6.87.2-microsoft-standard-WSL2 #1 SMP PREEMPT_DYNAMIC Thu Jun  5 18:30:46 UTC 2025 x86_64 GNU/Linux\r\n"
		+ OPERATIONAL_PROMPT;

	/// <summary>The reply to <c>configure</c>.</summary>
	public const string CONFIGURE = "configure\r\n" + CONFIG_PROMPT;

	/// <summary>The reply to <c>set bogus path</c>: a rejected line, as VyOS really prints it (not <c>Invalid command</c>).</summary>
	public const string SET_BOGUS_PATH =
		"set bogus path\r\n"
		+ "\r\n"
		+ "  Configuration path: [bogus] is not valid\r\n"
		+ "  Set failed\r\n"
		+ "\r\n"
		+ CONFIG_PROMPT;

	/// <summary>The reply to <c>set system snmp community SECRETCOMM authorization ro</c>: a second rejected line (SNMP lives under <c>service snmp</c> on this release).</summary>
	public const string SET_SNMP_UNDER_SYSTEM =
		"set system snmp community SECRETCOMM authorization ro\r\n"
		+ "\r\n"
		+ "  Configuration path: system [snmp] is not valid\r\n"
		+ "  Set failed\r\n"
		+ "\r\n"
		+ CONFIG_PROMPT;

	/// <summary>The reply to <c>set interfaces ethernet eth9 description x</c>: accepted silently, although the interface does not exist; it fails at commit.</summary>
	public const string SET_ACCEPTED = "set interfaces ethernet eth9 description x\r\n" + CONFIG_PROMPT;

	/// <summary>The reply to a <c>commit</c> that failed validation, without the prompt (which arrives later; see <see cref="CONFIG_PROMPT"/>).</summary>
	public const string COMMIT_FAILED =
		"commit\r\n"
		+ "[ interfaces ethernet eth9 ]\r\n"
		+ "Interface \"eth9\" does not exist!\r\n"
		+ "[[interfaces ethernet eth9]] failed\r\n"
		+ "[ protocols bgp ]\r\n"
		+ "BGP system-as number must be defined!\r\n"
		+ "[[protocols bgp]] failed\r\n"
		+ "Commit failed\r\n";

	/// <summary>The reply to a <c>commit comment "nt it"</c> that succeeded with a warning, without the prompt (which arrives later).</summary>
	public const string COMMIT_WITH_WARNING =
		"commit comment \"nt it\"\r\n"
		+ "[ protocols bgp ]\r\n"
		+ "\r\n"
		+ "WARNING: BGP neighbor \"192.0.2.9\" requires address-family!\r\n"
		+ "\r\n"
		+ "\r\n";

	/// <summary>The reply to a <c>set</c> of a value the device already holds, without the prompt: a note that looks like the rejection of <see cref="SET_BOGUS_PATH"/> but says <c>already exists</c>. Captured on 2026-10-24 on the same build, through a NetTiller session.</summary>
	public const string SET_ALREADY_EXISTS =
		"\r\n"
		+ "  Configuration path: [interfaces loopback lo description nt-live-idem] already exists\r\n"
		+ "\r\n";

	/// <summary>The reply to a <c>commit</c> with nothing staged, without the prompt (which follows within 100 ms). Captured on 2026-10-24 on the same build, through a NetTiller session.</summary>
	public const string COMMIT_NO_CHANGES =
		"commit\r\n"
		+ "No configuration changes to commit\r\n";

	/// <summary>The reply to <c>compare</c> when nothing changed since the last commit.</summary>
	public const string COMPARE_CLEAN =
		"compare\r\n"
		+ "No changes between working and active configurations.\r\n"
		+ "\r\n"
		+ CONFIG_PROMPT;

	/// <summary>The reply to <c>exit</c> with uncommitted changes: the first prompt is the stale one of the previous command, then the refusal.</summary>
	public const string EXIT_REFUSED =
		"exit\r\n"
		+ CONFIG_PROMPT
		+ "exit\r\n"
		+ "Cannot exit: configuration modified.\r\n"
		+ "Use 'exit discard' to discard the changes and exit.\r\n"
		+ CONFIG_PROMPT;

	/// <summary>The reply to <c>exit discard</c>: back in operational mode.</summary>
	public const string EXIT_DISCARD = "exit discard\r\nexit\r\n" + OPERATIONAL_PROMPT;

	/// <summary>The reply to <c>exit</c> after a commit that was not saved: the stale prompt, a warning, and operational mode.</summary>
	public const string EXIT_AFTER_COMMIT =
		"exit\r\n"
		+ CONFIG_PROMPT
		+ "exit\r\n"
		+ "Warning: configuration changes have not been saved.\r\n"
		+ "exit\r\n"
		+ OPERATIONAL_PROMPT;

	/// <summary>
	/// The reply to <c>save</c>: nothing but the prompt. VyOS 2026.03 prints no <c>Done</c>. The save did work: <c>/config/config.boot</c> held the committed change afterwards, and <c>compare saved</c>
	/// printed <c>No changes between working and saved configurations.</c> (the earlier driver required <c>Done</c> and so rejected every real save).
	/// </summary>
	public const string SAVE = "save\r\n" + CONFIG_PROMPT;

	/// <summary>
	/// The reply to <c>save</c> when the file cannot be written (captured with <c>chattr +i /config/config.boot</c> set from inside the node): one line of free text, then the prompt. The
	/// unsaved-changes warning of <see cref="EXIT_AFTER_COMMIT"/> is NOT printed by the <c>exit</c> that follows a failed save, so the warning cannot be used to tell a failed save from a good one.
	/// </summary>
	public const string SAVE_FAILED =
		"save\r\n"
		+ "failed to write config file, write_file_atomic: rename [Errno 1] Operation not permitted: '/opt/vyatta/etc/config/tmpl8u5b6u9' -> '/opt/vyatta/etc/config/config.boot'\r\n"
		+ CONFIG_PROMPT;

	/// <summary>The reply to <c>compare saved</c> right after a successful <c>save</c>.</summary>
	public const string COMPARE_SAVED_CLEAN =
		"compare saved\r\n"
		+ "No changes between working and saved configurations.\r\n"
		+ "\r\n"
		+ CONFIG_PROMPT;

	/// <summary>The reply to <c>show interfaces ethernet eth9</c> for an interface the node does not have: empty (nothing but the echo and the prompt).</summary>
	public const string SHOW_INTERFACE_MISSING = "show interfaces ethernet eth9\r\n" + OPERATIONAL_PROMPT;

	/// <summary>The reply to <c>show lldp neighbors interface eth0</c> when LLDP is not configured.</summary>
	public const string SHOW_LLDP_NOT_CONFIGURED = "show lldp neighbors interface eth0\r\nLLDP is not configured\r\n" + OPERATIONAL_PROMPT;

	/// <summary>
	/// Gets the lines of <c>show configuration</c> (brace format, what the driver retrieves) after the capture session had configured an SNMP trap target, a BGP neighbor with a password and a second
	/// user. VyOS masks <c>password</c>, <c>key</c> and <c>encrypted-password</c> itself with sixteen asterisks, but prints <c>community</c> under <c>trap-target</c> in clear.
	/// </summary>
	public static IReadOnlyList<string> ShowConfigurationLines { get; } =
	[
		"interfaces {",
		"    ethernet eth0 {",
		"        address 172.18.0.3/16",
		"        address fd00:699:5acb:9d49::3/64",
		"        description \"Management Interface\"",
		"        offload {",
		"            gso",
		"            sg",
		"            tso",
		"        }",
		"    }",
		"    loopback lo {",
		"    }",
		"}",
		"pki {",
		"    ca clab {",
		"        certificate MIIDlTCCAn2gAwIBAgICB+MwDQYJKoZIhvcNAQELBQAwXDELMAkGA1UEBhMCVVMxCTAHBgNV",
		"    }",
		"    certificate self {",
		"        certificate MIID2DCCAsCgAwIBAgICBnowDQYJKoZIhvcNAQELBQAwXDELMAkGA1UEBhMCVVMxCTAHBgNV",
		"        private {",
		"            key ****************",
		"        }",
		"    }",
		"}",
		"protocols {",
		"    bgp {",
		"        neighbor 192.0.2.9 {",
		"            password ****************",
		"            remote-as 65002",
		"        }",
		"        system-as 65001",
		"    }",
		"}",
		"service {",
		"    https {",
		"        api {",
		"            keys {",
		"                id admin {",
		"                    key ****************",
		"                }",
		"            }",
		"            rest {",
		"            }",
		"        }",
		"        certificates {",
		"            ca-certificate clab",
		"            certificate self",
		"        }",
		"        listen-address 0.0.0.0",
		"    }",
		"    ntp {",
		"        allow-client {",
		"            address 127.0.0.0/8",
		"            address 169.254.0.0/16",
		"            address 10.0.0.0/8",
		"            address 172.16.0.0/12",
		"            address 192.168.0.0/16",
		"            address ::1/128",
		"            address fe80::/10",
		"            address fc00::/7",
		"        }",
		"        server time1.vyos.net {",
		"        }",
		"        server time2.vyos.net {",
		"        }",
		"        server time3.vyos.net {",
		"        }",
		"    }",
		"    snmp {",
		"        trap-target 192.0.2.5 {",
		"            community SECRETTRAP",
		"        }",
		"    }",
		"    ssh {",
		"        listen-address 0.0.0.0",
		"    }",
		"}",
		"system {",
		"    config-management {",
		"        commit-revisions 100",
		"    }",
		"    host-name n1",
		"    login {",
		"        user admin {",
		"            authentication {",
		"                encrypted-password ****************",
		"            }",
		"        }",
		"        user np1 {",
		"            authentication {",
		"                encrypted-password ****************",
		"            }",
		"        }",
		"    }",
		"    syslog {",
		"        local {",
		"            facility all {",
		"                level info",
		"            }",
		"            facility local7 {",
		"                level debug",
		"            }",
		"        }",
		"    }",
		"}",
	];

	/// <summary>Gets the secrets of <see cref="ShowConfigurationLines"/> that the device does not mask itself.</summary>
	public static IReadOnlyList<string> ShowConfigurationSecrets { get; } = ["SECRETTRAP"];

	/// <summary>
	/// Gets the lines of <c>show configuration commands</c> (set format) of the same configuration. In this format VyOS masks nothing: the BGP password, the SNMP community, the
	/// hashes and the PKI private key are printed in clear. The driver does not retrieve this format; the made-up secret values are listed in <see cref="ShowConfigurationCommandsSecrets"/>.
	/// </summary>
	public static IReadOnlyList<string> ShowConfigurationCommandsLines { get; } =
	[
		"set interfaces ethernet eth0 address '172.18.0.3/16'",
		"set interfaces ethernet eth0 address 'fd00:699:5acb:9d49::3/64'",
		"set interfaces ethernet eth0 description 'Management Interface'",
		"set interfaces ethernet eth0 offload gso",
		"set interfaces ethernet eth0 offload sg",
		"set interfaces ethernet eth0 offload tso",
		"set interfaces loopback lo",
		"set pki ca clab certificate 'MIIDlTCCAn2gAwIBAgICB+MwDQYJKoZIhvcNAQELBQAwXDELMAkGA1UEBhMCVVMxCTAHBgNV'",
		"set pki certificate self certificate 'MIID2DCCAsCgAwIBAgICBnowDQYJKoZIhvcNAQELBQAwXDELMAkGA1UEBhMCVVMxCTAHBgNV'",
		"set pki certificate self private key 'MIIEvgIBADANBgkqhkiG9w0BAQEFAASCBKgwFakeVyosPkiPrivateKeyBodyAAAAAAAAAAAAAAAAAAAAAAAAAAAA'",
		"set protocols bgp neighbor 192.0.2.9 password 'BGPSECRET'",
		"set protocols bgp neighbor 192.0.2.9 remote-as '65002'",
		"set protocols bgp system-as '65001'",
		"set service https api keys id admin key 'VyosApiKeyValue'",
		"set service https api rest",
		"set service https certificates ca-certificate 'clab'",
		"set service https certificates certificate 'self'",
		"set service https listen-address '0.0.0.0'",
		"set service ntp allow-client address '127.0.0.0/8'",
		"set service ntp server time1.vyos.net",
		"set service snmp trap-target 192.0.2.5 community 'SECRETTRAP'",
		"set service ssh listen-address '0.0.0.0'",
		"set system config-management commit-revisions '100'",
		"set system host-name 'n1'",
		"set system login user admin authentication encrypted-password '$6$rounds=656000$VyosSaltAdmin01$VyosAdminHashValueAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA'",
		"set system login user np1 authentication encrypted-password '$6$rounds=656000$VyosSaltNp1Usr$VyosNp1HashValueBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBB'",
		"set system syslog local facility all level 'info'",
		"set system syslog local facility local7 level 'debug'",
	];

	/// <summary>Gets the secrets of <see cref="ShowConfigurationCommandsLines"/>.</summary>
	public static IReadOnlyList<string> ShowConfigurationCommandsSecrets { get; } =
	[
		"MIIEvgIBADANBgkqhkiG9w0BAQEFAASCBKgwFakeVyosPkiPrivateKeyBodyAAAAAAAAAAAAAAAAAAAAAAAAAAAA",
		"BGPSECRET",
		"VyosApiKeyValue",
		"$6$rounds=656000$VyosSaltAdmin01$VyosAdminHashValueAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA",
		"$6$rounds=656000$VyosSaltNp1Usr$VyosNp1HashValueBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBB",
		"SECRETTRAP",
	];

	/// <summary>Gets what a command printed: the lines between the command echo and the prompt that ends the capture, joined with <c>\n</c>.</summary>
	/// <param name="capture">A capture of one operational command, for example <see cref="SHOW_VERSION"/>.</param>
	/// <returns>The output lines. Written without the driver, as a check on <c>StripPrompt</c> and <c>StripCommandEcho</c>.</returns>
	public static string Body(string capture)
	{
		ArgumentNullException.ThrowIfNull(capture);

		string[] lines = capture.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');

		// The first line is the echo; the last is the prompt (no line break follows it).
		return string.Join('\n', lines[1..^1]);
	}
}
