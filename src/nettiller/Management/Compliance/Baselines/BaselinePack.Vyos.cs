// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance.Baselines;

// The rules of VyOS, whose configuration is a list of set commands.
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
internal static partial class BaselinePack
{
	private const string VYOS = """
		{
			"id": "vyos-telnet-off",
			"title": "The Telnet server is off (not checked on a real device)",
			"severity": "high",
			"appliesTo": { "deviceTypes": [ "vyos" ] },
			"check": { "kind": "absent", "literal": "set service telnet" },
			"remediation": "Delete 'service telnet' and use SSH."
		},
		{
			"id": "vyos-ssh-keys-only",
			"title": "SSH takes keys and no passwords (not checked on a real device)",
			"severity": "high",
			"appliesTo": { "deviceTypes": [ "vyos" ] },
			"check": { "kind": "present", "literal": "set service ssh disable-password-authentication" },
			"remediation": "Set 'service ssh disable-password-authentication' after every user has a key."
		},
		{
			"id": "vyos-ssh-listen-address",
			"title": "SSH listens on chosen addresses only (not checked on a real device)",
			"severity": "medium",
			"appliesTo": { "deviceTypes": [ "vyos" ] },
			"check": { "kind": "present", "literal": "set service ssh listen-address" },
			"remediation": "Set 'service ssh listen-address' to the management address."
		},
		{
			"id": "vyos-no-snmp-community",
			"title": "No SNMP community is configured (not checked on a real device)",
			"severity": "high",
			"appliesTo": { "deviceTypes": [ "vyos" ] },
			"check": { "kind": "absent", "literal": "set service snmp community" },
			"remediation": "Delete the communities and use SNMP version 3 with authentication and privacy."
		},
		{
			"id": "vyos-remote-syslog",
			"title": "Log messages are sent to a server (not checked on a real device)",
			"severity": "medium",
			"appliesTo": { "deviceTypes": [ "vyos" ] },
			"check": { "kind": "present", "regex": "^set system syslog (host|remote) " },
			"remediation": "Name a log server under 'system syslog'."
		},
		{
			"id": "vyos-ntp-server",
			"title": "The clock follows a time server (not checked on a real device)",
			"severity": "medium",
			"appliesTo": { "deviceTypes": [ "vyos" ] },
			"check": { "kind": "present", "literal": "set service ntp server" },
			"remediation": "Name a time server with 'service ntp server'."
		},
		{
			"id": "vyos-login-banner",
			"title": "A banner is shown before the login (not checked on a real device)",
			"severity": "low",
			"appliesTo": { "deviceTypes": [ "vyos" ] },
			"check": { "kind": "present", "literal": "set system login banner pre-login" },
			"remediation": "Set 'system login banner pre-login' with a notice about authorized use."
		},
		{
			"id": "vyos-login-timeout",
			"title": "Idle logins are ended (not checked on a real device)",
			"severity": "medium",
			"appliesTo": { "deviceTypes": [ "vyos" ] },
			"check": { "kind": "present", "literal": "set system login timeout" },
			"remediation": "Set 'system login timeout' in seconds."
		},
		{
			"id": "vyos-default-user-removed",
			"title": "The user of the installation image is gone (not checked on a real device)",
			"severity": "high",
			"appliesTo": { "deviceTypes": [ "vyos" ] },
			"check": { "kind": "absent", "literal": "set system login user vyos" },
			"remediation": "Create named users and delete 'system login user vyos'."
		},
		{
			"id": "vyos-source-route-off",
			"title": "Source routed packets are dropped (not checked on a real device)",
			"severity": "medium",
			"appliesTo": { "deviceTypes": [ "vyos" ] },
			"check": { "kind": "absent", "literal": "set firewall global-options ip-src-route 'enable'" },
			"remediation": "Set 'firewall global-options ip-src-route disable'."
		},
		{
			"id": "vyos-receive-redirects-off",
			"title": "ICMP redirects that arrive are ignored (not checked on a real device)",
			"severity": "medium",
			"appliesTo": { "deviceTypes": [ "vyos" ] },
			"check": { "kind": "absent", "literal": "set firewall global-options receive-redirects 'enable'" },
			"remediation": "Set 'firewall global-options receive-redirects disable'."
		},
		{
			"id": "vyos-send-redirects-off",
			"title": "No ICMP redirects are sent (not checked on a real device)",
			"severity": "low",
			"appliesTo": { "deviceTypes": [ "vyos" ] },
			"check": { "kind": "present", "literal": "set firewall global-options send-redirects 'disable'" },
			"remediation": "Set 'firewall global-options send-redirects disable'."
		},
		{
			"id": "vyos-source-validation",
			"title": "Packets from an address with no way back are dropped (not checked on a real device)",
			"severity": "medium",
			"appliesTo": { "deviceTypes": [ "vyos" ] },
			"check": { "kind": "present", "regex": "^set firewall global-options source-validation '(strict|loose)'" },
			"remediation": "Set 'firewall global-options source-validation' to strict or loose."
		},
		{
			"id": "vyos-syn-cookies",
			"title": "SYN cookies stay on (not checked on a real device)",
			"severity": "medium",
			"appliesTo": { "deviceTypes": [ "vyos" ] },
			"check": { "kind": "absent", "literal": "set firewall global-options syn-cookies 'disable'" },
			"remediation": "Set 'firewall global-options syn-cookies enable'."
		},
		{
			"id": "vyos-broadcast-ping-off",
			"title": "Echo requests to a broadcast address are ignored (not checked on a real device)",
			"severity": "low",
			"appliesTo": { "deviceTypes": [ "vyos" ] },
			"check": { "kind": "absent", "literal": "set firewall global-options broadcast-ping 'enable'" },
			"remediation": "Set 'firewall global-options broadcast-ping disable'."
		}
		""";

	static partial void AddVyos(List<string> rules) => rules.Add(VYOS);
}
