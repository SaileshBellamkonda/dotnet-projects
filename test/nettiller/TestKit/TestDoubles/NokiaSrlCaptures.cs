// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.TestDoubles;

/// <summary>
/// Verbatim transcripts of a real Nokia SR Linux CLI over SSH, the fixtures the <c>nokia_srl</c> driver, its simulator and its classifier tests are written against.
/// </summary>
/// <remarks>
/// <para>
/// Provenance: image <c>ghcr.io/nokia/srlinux:26.7.2</c> (software version <c>v26.7.2</c>), deployed with <c>ContainerLab</c> as <c>kind: nokia_srlinux</c> with one
/// link to a Linux peer, captured on 2026-10-09 through an SSH.NET shell stream (terminal <c>vt100</c>, 511 columns) logged in as <c>admin</c>. Each member is the byte
/// stream that arrived after one input line (or at login), with line breaks as the device sent them (<c>\r\n</c>, and <c>\r\r\n</c> before the plain CLI engine is
/// active). The ESC characters of the redraw phase are real. The width of the rule lines (511) is the width of the capture terminal.
/// </para>
/// <para>
/// Only <c>&lt;EQ&gt;</c> and <c>&lt;DASH&gt;</c> are not verbatim: they stand for a rule line of 511 <c>=</c> or <c>-</c> characters, to keep the source readable (see <see cref="Real"/>).
/// Secrets are never captured here: <see cref="InfoRunningSecretShapes"/> uses made-up values in the shapes the device prints.
/// </para>
/// </remarks>
internal static class NokiaSrlCaptures
{
	/// <summary>The width of a rule line in the captures.</summary>
	public const int RULE_WIDTH = 511;

	/// <summary>Gets a rule line of <c>=</c> characters as the captures print it.</summary>
	public static string EqualsRule { get; } = new('=', RULE_WIDTH);

	/// <summary>Gets a rule line of <c>-</c> characters as the captures print it.</summary>
	public static string DashRule { get; } = new('-', RULE_WIDTH);

	/// <summary>Gets lines of <c>info from running /</c> in the shapes the device prints its secrets, with made-up values (the real ones are encrypted lab credentials and are not stored).</summary>
	public static IReadOnlyList<string> InfoRunningSecretShapes { get; } =
	[
		"    !!! ACL rules allowing incoming tcp/57411 for the eda-discovery grpc server",
		"    system {",
		"        tls {",
		"            server-profile clab-profile {",
		"                key $aes1$FakeTlsKeyBlobAAAAAAAAAA=$FakeTlsKeyBlobBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBB",
		"            }",
		"        }",
		"        snmp {",
		"            access-group SNMPv2-RO-Community {",
		"                community-entry RO-Community {",
		"                    community $aes1$FakeCommunityBlobCC=$FakeCommunityBlobDDDDDD==",
		"                }",
		"            }",
		"        }",
		"        aaa {",
		"            authentication {",
		"                linuxadmin-user {",
		"                    password $y$j9T$FakeSaltAAAAAAAAAAAAAA/$FakeYescryptHashEEEEEEEEEEEEEEEEEEEEEEEEEEEEEEEEEEEEEEEEE",
		"                }",
		"            }",
		"        }",
		"    }",
	];

	/// <summary>Gets the secret values of <see cref="InfoRunningSecretShapes"/>.</summary>
	public static IReadOnlyList<string> InfoRunningSecrets { get; } =
	[
		"$aes1$FakeTlsKeyBlobAAAAAAAAAA=$FakeTlsKeyBlobBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBB",
		"$aes1$FakeCommunityBlobCC=$FakeCommunityBlobDDDDDD==",
		"$y$j9T$FakeSaltAAAAAAAAAAAAAA/$FakeYescryptHashEEEEEEEEEEEEEEEEEEEEEEEEEEEEEEEEEEEEEEEEE",
	];

	/// <summary>Gets what a command printed in a capture of the plain CLI engine: the lines between the command echo and the blank line, context line and prompt line that end the reply.</summary>
	/// <param name="capture">A capture of one command, for example <see cref="ShowVersion"/>.</param>
	/// <returns>The output lines, joined with <c>\n</c>; the blank lines the device printed inside the output are kept, the one above the context line is not.</returns>
	/// <remarks>Written without the driver, as a check on <c>StripPrompt</c> and <c>StripCommandEcho</c>.</remarks>
	public static string Body(string capture)
	{
		ArgumentNullException.ThrowIfNull(capture);

		string[] lines = capture.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
		return string.Join('\n', lines[1..^3]);
	}

	/// <summary>Replaces the rule-line placeholders of a transcript with rule lines of the captured width.</summary>
	/// <param name="transcript">The transcript with <c>&lt;EQ&gt;</c> and <c>&lt;DASH&gt;</c> placeholders.</param>
	/// <returns>The transcript as the device sent it.</returns>
	public static string Real(string transcript)
	{
		ArgumentNullException.ThrowIfNull(transcript);
		return transcript.Replace("<EQ>", EqualsRule, StringComparison.Ordinal).Replace("<DASH>", DashRule, StringComparison.Ordinal);
	}

	/// <summary>Banner and first prompt before the plain CLI engine: heavy ANSI redraw (capture 1, INITIAL).</summary>
	public static string Initial { get; } = Real(
		"Loading environment configuration file(s): ['/etc/opt/srlinux/srlinux.rc', '/home/admin/.srlinuxrc']\r\n" +
		"Welcome to the Nokia SR Linux CLI.\r\n" +
		"\u001b[?12l\u001b[?25h\u001b[6n\u001b[?2004h\u001b[?1l\u001b[?25l\u001b[0m\u001b[?7l\u001b[0m\u001b[J\u001b[0m\r\r\n" +
		"\r\r\n" +
		"\u001b[0m--{ running }--[  ]--\u001b[0m\r\r\n" +
		"\u001b[0mA:admin@n1#\u001b[11D\u001b[12C\u001b[?7h\u001b[0m\u001b[?12l\u001b[?25h\u001b[?25l\u001b[?7l\u001b[?7h\u001b[0m\u001b[?12l\u001b[?25h\u001b[?25l\u001b[?7l\u001b[?7h\u001b[0m\u001b[?12l\u001b[?25h\u001b[?25l\u001b[?7l\u001b[?7h\u001b[0m\u001b[?12l\u001b[?25h\u001b[?25l\u001b[?7l\u001b[?7h\u001b[0m\u001b[?12l\u001b[?25h\u001b[?25l\u001b[?7l\u001b[?7h\u001b[0m\u001b[?12l\u001b[?25h\u001b[?25l\u001b[?7l\u001b[?7h\u001b[0m\u001b[?12l\u001b[?25h\u001b[?25l\u001b[?7l\u001b[?7h\u001b[0m\u001b[?12l\u001b[?25h\u001b[?25l\u001b[?7l\u001b[?7h\u001b[0m\u001b[?12l\u001b[?25h\u001b[?25l\u001b[?7l\u001b[?7h\u001b[0m\u001b[?12l\u001b[?25h\u001b[?25l\u001b[?7l\u001b[?7h\u001b[0m\u001b[?12l\u001b[?25h\u001b[?25l\u001b[?7l\u001b[?7h\u001b[0m\u001b[?12l\u001b[?25h");

	/// <summary>Reply to <c>environment complete-on-space false</c> while the redraw engine is active (capture 1).</summary>
	public static string CompleteOnSpaceReply { get; } = Real(
		"\u001b[?25l\u001b[?7l\u001b[A\u001b[12D\u001b[0m--{ running }--[  ]--\u001b[0m\r\r\n" +
		"\u001b[0mA:admin@n1# environment complete-on-space false\u001b[?7h\u001b[0m\u001b[?12l\u001b[?25h\u001b[?25l\u001b[?7l\u001b[3A\u001b[47D\u001b[0m\u001b[J\u001b[0m\r\r\n" +
		"\r\r\n" +
		"\u001b[0m--{ running }--[  ]--\u001b[0m\r\r\n" +
		"\u001b[0mA:admin@n1# environment complete-on-space false\u001b[47D\u001b[0m\r\r\n" +
		"\u001b[J\u001b[?7h\u001b[0m\u001b[?12l\u001b[?25h\u001b[?2004lWarning: Terminal doesn't support cursor position requests (CPR).\r\n" +
		"\u001b[?2004h\u001b[?25l\u001b[0m\u001b[?7l\u001b[0m\u001b[J\u001b[0m\r\r\n" +
		"\r\r\n" +
		"\u001b[0m--{ running }--[  ]--\u001b[0m\r\r\n" +
		"\u001b[0mA:admin@n1#\u001b[11D\u001b[12C\u001b[?7h\u001b[0m\u001b[?12l\u001b[?25h");

	/// <summary>Reply to <c>environment cli-engine type basic</c>: the first clean prompt (capture 1).</summary>
	public static string BasicEngineReply { get; } = Real(
		"\u001b[?25l\u001b[?7l\u001b[A\u001b[12D\u001b[0m--{ running }--[  ]--\u001b[0m\r\r\n" +
		"\u001b[0mA:admin@n1# environment cli-engine type basic\u001b[?7h\u001b[0m\u001b[?12l\u001b[?25h\u001b[?25l\u001b[?7l\u001b[3A\u001b[45D\u001b[0m\u001b[J\u001b[0m\r\r\n" +
		"\r\r\n" +
		"\u001b[0m--{ running }--[  ]--\u001b[0m\r\r\n" +
		"\u001b[0mA:admin@n1# environment cli-engine type basic\u001b[45D\u001b[0m\r\r\n" +
		"\u001b[J\u001b[?7h\u001b[0m\u001b[?12l\u001b[?25h\u001b[?2004l\r\n" +
		"--{ running }--[  ]--\r\n" +
		"A:admin@n1# ");

	/// <summary><c>show version</c> (capture 1).</summary>
	public static string ShowVersion { get; } = Real(
		"show version\r\n" +
		"<DASH>\r\n" +
		"Hostname             : n1\r\n" +
		"Chassis Type         : 7220 IXR-D2L\r\n" +
		"Part Number          : Sim Part No.\r\n" +
		"Serial Number        : Sim Serial No.\r\n" +
		"System HW MAC Address: 1A:1A:00:FF:00:00\r\n" +
		"OS                   : SR Linux\r\n" +
		"Software Version     : v26.7.2\r\n" +
		"Build Number         : 519-g94fbd638fa8\r\n" +
		"Architecture         : x86_64\r\n" +
		"Last Booted          : 2026-10-09T12:37:48.512Z\r\n" +
		"Total Memory         : 32837836 kB\r\n" +
		"Free Memory          : 20543420 kB\r\n" +
		"<DASH>\r\n" +
		"\r\n" +
		"--{ running }--[  ]--\r\n" +
		"A:admin@n1# ");

	/// <summary><c>show interface ethernet-1/1</c>, port up (capture 1).</summary>
	public static string ShowInterfaceUp { get; } = Real(
		"show interface ethernet-1/1\r\n" +
		"<EQ>\r\n" +
		"ethernet-1/1 is up, speed 25G, type None\r\n" +
		"<DASH>\r\n" +
		"<EQ>\r\n" +
		"\r\n" +
		"--{ running }--[  ]--\r\n" +
		"A:admin@n1# ");

	/// <summary><c>show interface ethernet-1/9</c>, port without link, administratively disabled (capture 1).</summary>
	public static string ShowInterfaceAdminDown { get; } = Real(
		"show interface ethernet-1/9\r\n" +
		"<EQ>\r\n" +
		"ethernet-1/9 is down, reason port-admin-disabled\r\n" +
		"<DASH>\r\n" +
		"<EQ>\r\n" +
		"\r\n" +
		"--{ running }--[  ]--\r\n" +
		"A:admin@n1# ");

	/// <summary><c>show interface mgmt0</c>, with an indented subinterface block (capture 1).</summary>
	public static string ShowInterfaceMgmt0 { get; } = Real(
		"show interface mgmt0\r\n" +
		"<EQ>\r\n" +
		"mgmt0 is up, speed 1G, type None\r\n" +
		"  mgmt0.0 is up\r\n" +
		"    Network-instances:\r\n" +
		"      * Name: mgmt (ip-vrf)\r\n" +
		"    Encapsulation   : null\r\n" +
		"    Type            : None\r\n" +
		"    IPv4 addr    : 172.18.0.2/16 (dhcp, preferred)\r\n" +
		"    IPv6 addr    : fe80::181a:ff:fe00:0/64 (link-layer, preferred)\r\n" +
		"<DASH>\r\n" +
		"<EQ>\r\n" +
		"\r\n" +
		"--{ running }--[  ]--\r\n" +
		"A:admin@n1# ");

	/// <summary><c>show interface ethernet-1/1</c> after the Linux peer took its link down (capture 3).</summary>
	public static string ShowInterfacePeerDown { get; } = Real(
		"show interface ethernet-1/1\r\n" +
		"<EQ>\r\n" +
		"ethernet-1/1 is down, reason lower-layer-down\r\n" +
		"<DASH>\r\n" +
		"<EQ>\r\n" +
		"\r\n" +
		"--{ + running }--[  ]--\r\n" +
		"A:admin@n1# ");

	/// <summary><c>show interface ethernet-1/99</c>, a port that does not exist: two rule lines and nothing between them (capture 2).</summary>
	public static string ShowInterfaceMissing { get; } = Real(
		"show interface ethernet-1/99\r\n" +
		"<EQ>\r\n" +
		"<EQ>\r\n" +
		"\r\n" +
		"--{ running }--[  ]--\r\n" +
		"A:admin@n1# ");

	/// <summary><c>show interface ethernet-1/1.0</c>, a subinterface name: also rule lines only (capture 2).</summary>
	public static string ShowInterfaceSubinterfaceName { get; } = Real(
		"show interface ethernet-1/1.0\r\n" +
		"<EQ>\r\n" +
		"<EQ>\r\n" +
		"\r\n" +
		"--{ running }--[  ]--\r\n" +
		"A:admin@n1# ");

	/// <summary><c>show interface ethernet-1/1</c>, port up with an indented, configured subinterface block (capture 4).</summary>
	public static string ShowInterfaceUpWithSubinterface { get; } = Real(
		"show interface ethernet-1/1\r\n" +
		"<EQ>\r\n" +
		"ethernet-1/1 is up, speed 25G, type None\r\n" +
		"  ethernet-1/1.0 is up\r\n" +
		"    Network-instances:\r\n" +
		"      * Name: default (default)\r\n" +
		"    Encapsulation   : null\r\n" +
		"    Type            : routed\r\n" +
		"    IPv4 addr    : 10.9.9.1/24 (static, tentative)\r\n" +
		"<DASH>\r\n" +
		"<EQ>\r\n" +
		"\r\n" +
		"--{ + candidate private private-admin }--[  ]--\r\n" +
		"A:admin@n1# ");

	/// <summary><c>info from state interface ethernet-1/1 oper-state</c>, port up (capture 1).</summary>
	public static string InfoStateOperStateUp { get; } = Real(
		"info from state interface ethernet-1/1 oper-state\r\n" +
		"    oper-state up\r\n" +
		"\r\n" +
		"--{ running }--[  ]--\r\n" +
		"A:admin@n1# ");

	/// <summary><c>info from state interface ethernet-1/1 oper-state</c>, peer down (capture 3).</summary>
	public static string InfoStateOperStateDown { get; } = Real(
		"info from state interface ethernet-1/1 oper-state\r\n" +
		"    oper-state down\r\n" +
		"\r\n" +
		"--{ + running }--[  ]--\r\n" +
		"A:admin@n1# ");

	/// <summary><c>info from state interface ethernet-1/1 oper-down-reason</c>, peer down (capture 3).</summary>
	public static string InfoStateOperDownReason { get; } = Real(
		"info from state interface ethernet-1/1 oper-down-reason\r\n" +
		"    oper-down-reason lower-layer-down\r\n" +
		"\r\n" +
		"--{ + running }--[  ]--\r\n" +
		"A:admin@n1# ");

	/// <summary><c>info from state interface ethernet-1/99 oper-state</c>, a port that does not exist: empty (capture 3).</summary>
	public static string InfoStateOperStateMissing { get; } = Real(
		"info from state interface ethernet-1/99 oper-state\r\n" +
		"\r\n" +
		"--{ + running }--[  ]--\r\n" +
		"A:admin@n1# ");

	/// <summary><c>show system lldp neighbor</c> with no neighbour (capture 2).</summary>
	public static string LldpNeighborEmpty { get; } = Real(
		"show system lldp neighbor\r\n" +
		"  +------+----------+----------------------+---------------------+------------------------+----------------------+---------------+\r\n" +
		"  | Name | Neighbor | Neighbor System Name | Neighbor Chassis ID | Neighbor First Message | Neighbor Last Update | Neighbor Port |\r\n" +
		"  +======+==========+======================+=====================+========================+======================+===============+\r\n" +
		"  +------+----------+----------------------+---------------------+------------------------+----------------------+---------------+\r\n" +
		"\r\n" +
		"--{ running }--[  ]--\r\n" +
		"A:admin@n1# ");

	/// <summary><c>enter candidate private</c> into an empty candidate (capture 1).</summary>
	public static string EnterCandidate { get; } = Real(
		"enter candidate private\r\n" +
		"\r\n" +
		"--{ candidate private private-admin }--[  ]--\r\n" +
		"A:admin@n1# ");

	/// <summary><c>enter candidate private</c> when an earlier session left lines in the candidate (capture 4).</summary>
	public static string EnterCandidateNotEmpty { get; } = Real(
		"enter candidate private\r\n" +
		"Candidate 'private-admin' is not empty\r\n" +
		"\r\n" +
		"--{ +* candidate private private-admin }--[  ]--\r\n" +
		"A:admin@n1# ");

	/// <summary><c>set / interface ethernet-1/1 admin-state disable</c>: no output, the <c>*</c> flag appears (capture 1).</summary>
	public static string SetOk { get; } = Real(
		"set / interface ethernet-1/1 admin-state disable\r\n" +
		"\r\n" +
		"--{ * candidate private private-admin }--[  ]--\r\n" +
		"A:admin@n1# ");

	/// <summary><c>set / bogus-path foo</c>: a parse error that lists the options, including <c>'#'</c> (capture 1).</summary>
	public static string SetParsingError { get; } = Real(
		"set / bogus-path foo\r\n" +
		"Parsing error: Unknown token 'bogus-path'. Options are ['!!', '!!!', '#', '>', '>>', 'acl', 'bfd', 'interface', 'network-instance', 'platform', 'qos', 'routing-policy', 'system', 'tunnel', 'tunnel-interface', '|']\r\n" +
		"\r\n" +
		"--{ + candidate private private-admin }--[  ]--\r\n" +
		"A:admin@n1# ");

	/// <summary><c>commit stay</c> with changes (capture 1).</summary>
	public static string CommitOk { get; } = Real(
		"commit stay\r\n" +
		"All changes have been committed. Starting new transaction.\r\n" +
		"\r\n" +
		"--{ + candidate private private-admin }--[  ]--\r\n" +
		"A:admin@n1# ");

	/// <summary><c>commit stay</c> with an empty candidate (capture 1).</summary>
	public static string CommitNothing { get; } = Real(
		"commit stay\r\n" +
		"Nothing to commit. Starting new transaction.\r\n" +
		"\r\n" +
		"--{ + candidate private private-admin }--[  ]--\r\n" +
		"A:admin@n1# ");

	/// <summary><c>commit stay</c> of a line the device rejects at commit time; the candidate keeps its lines (capture 4).</summary>
	public static string CommitFailed { get; } = Real(
		"commit stay\r\n" +
		"Error in /network-instance[name=default]/interface[name=ethernet-1/1.0]:\r\n" +
		"    subinterface ethernet-1/1.0 not found\r\n" +
		"Error: Commit failed\r\n" +
		"\r\n" +
		"--{ +* candidate private private-admin }--[  ]--\r\n" +
		"A:admin@n1# ");

	/// <summary><c>discard stay</c> (capture 1).</summary>
	public static string DiscardOk { get; } = Real(
		"discard stay\r\n" +
		"All changes have been discarded. Starting new transaction.\r\n" +
		"\r\n" +
		"--{ + candidate private private-admin }--[  ]--\r\n" +
		"A:admin@n1# ");

	/// <summary><c>enter running</c> after a commit (capture 1).</summary>
	public static string EnterRunning { get; } = Real(
		"enter running\r\n" +
		"\r\n" +
		"--{ + running }--[  ]--\r\n" +
		"A:admin@n1# ");

	/// <summary><c>save startup</c> (capture 2).</summary>
	public static string SaveStartup { get; } = Real(
		"save startup\r\n" +
		"/system:\r\n" +
		"    Saved current running configuration as initial (startup) configuration '/etc/opt/srlinux/config.json'\r\n" +
		"\r\n" +
		"\r\n" +
		"--{ running }--[  ]--\r\n" +
		"A:admin@n1# ");

	/// <summary>An unknown top-level command (capture 2).</summary>
	public static string Frobnicate { get; } = Real(
		"frobnicate\r\n" +
		"Parsing error: Unknown token 'frobnicate'. Options are ['!', '#', '..', '/', 'acl', 'back', 'bash', 'bfd', 'cls', 'date', 'diff', 'echo', 'enter', 'environment', 'exit', 'file', 'help', 'history', 'info', 'interface', 'list', 'monitor', 'network-instance', 'passwd', 'ping', 'ping6', 'platform', 'pwc', 'qos', 'quit', 'references', 'routing-policy', 'save', 'show', 'source', 'ssh', 'system', 'tcptraceroute', 'tech-support', 'tools', 'traceroute', 'traceroute6', 'tree', 'tunnel', 'tunnel-interface', 'watch', '{']\r\n" +
		"\r\n" +
		"--{ running }--[  ]--\r\n" +
		"A:admin@n1# ");

	/// <summary><c>exit</c> inside a candidate with uncommitted changes: a no-op, the prompt is unchanged (capture 2).</summary>
	public static string ExitInCandidateWithChanges { get; } = Real(
		"exit\r\n" +
		"\r\n" +
		"--{ +* candidate private private-admin }--[  ]--\r\n" +
		"A:admin@n1# ");

	/// <summary><c>info from running / system information</c> after a commit of <c>location nt-it</c> (capture 2).</summary>
	public static string InfoRunningSystemInformation { get; } = Real(
		"info from running / system information\r\n" +
		"    location nt-it\r\n" +
		"\r\n" +
		"--{ + running }--[  ]--\r\n" +
		"A:admin@n1# ");
}
