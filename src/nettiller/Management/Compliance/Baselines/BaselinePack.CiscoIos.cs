// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance.Baselines;

// The rules of Cisco IOS and IOS XE.
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
internal static partial class BaselinePack
{
	private const string CISCO_IOS = """
		{
			"id": "cisco-ios-enable-secret",
			"title": "The enable password is stored as a secret (not checked on a real device)",
			"severity": "high",
			"appliesTo": { "deviceTypes": [ "cisco_ios", "cisco_xe" ] },
			"check": { "kind": "present", "literal": "enable secret" },
			"remediation": "Set the enable password with 'enable secret' and remove 'enable password'."
		},
		{
			"id": "cisco-ios-user-password",
			"title": "No local user has a password in place of a secret (not checked on a real device)",
			"severity": "high",
			"appliesTo": { "deviceTypes": [ "cisco_ios", "cisco_xe" ] },
			"check": { "kind": "absent", "literal": "username <any> password" },
			"remediation": "Define the user again with 'secret' instead of 'password'."
		},
		{
			"id": "cisco-ios-privileged-user-password",
			"title": "No local user with a privilege level has a password in place of a secret (not checked on a real device)",
			"severity": "high",
			"appliesTo": { "deviceTypes": [ "cisco_ios", "cisco_xe" ] },
			"check": { "kind": "absent", "literal": "username <any> privilege <any> password" },
			"remediation": "Define the user again with 'secret' instead of 'password'."
		},
		{
			"id": "cisco-ios-password-encryption",
			"title": "Passwords in the configuration are not stored as clear text (not checked on a real device)",
			"severity": "medium",
			"appliesTo": { "deviceTypes": [ "cisco_ios", "cisco_xe" ] },
			"check": { "kind": "present", "literal": "service password-encryption" },
			"remediation": "Enable 'service password-encryption'. It hides passwords from a reader only, so prefer secrets."
		},
		{
			"id": "cisco-ios-aaa-new-model",
			"title": "The AAA access control model is on (not checked on a real device)",
			"severity": "high",
			"appliesTo": { "deviceTypes": [ "cisco_ios", "cisco_xe" ] },
			"check": { "kind": "present", "literal": "aaa new-model" },
			"remediation": "Enable 'aaa new-model' and name how logins are authenticated."
		},
		{
			"id": "cisco-ios-aaa-login-authentication",
			"title": "Logins are authenticated by an AAA method list (not checked on a real device)",
			"severity": "medium",
			"appliesTo": { "deviceTypes": [ "cisco_ios", "cisco_xe" ] },
			"check": { "kind": "present", "literal": "aaa authentication login" },
			"remediation": "Add an 'aaa authentication login' method list."
		},
		{
			"id": "cisco-ios-aaa-exec-accounting",
			"title": "Exec sessions are accounted (not checked on a real device)",
			"severity": "low",
			"appliesTo": { "deviceTypes": [ "cisco_ios", "cisco_xe" ] },
			"check": { "kind": "present", "literal": "aaa accounting exec" },
			"remediation": "Add 'aaa accounting exec' with a server group that keeps the records."
		},
		{
			"id": "cisco-ios-ssh-version-2",
			"title": "SSH is set to version 2 (not checked on a real device)",
			"severity": "high",
			"appliesTo": { "deviceTypes": [ "cisco_ios", "cisco_xe" ] },
			"check": { "kind": "present", "literal": "ip ssh version 2" },
			"remediation": "Set 'ip ssh version 2'."
		},
		{
			"id": "cisco-ios-vty-ssh-only",
			"title": "Virtual terminal lines accept SSH only (not checked on a real device)",
			"severity": "high",
			"appliesTo": { "deviceTypes": [ "cisco_ios", "cisco_xe" ] },
			"check": {
				"kind": "section", "literal": "line vty", "requireSection": true, "checks": [
					{ "kind": "present", "literal": "transport input ssh" },
					{ "kind": "absent", "literal": "transport input ssh <any>" }
				]
			},
			"remediation": "Set 'transport input ssh' on every virtual terminal line."
		},
		{
			"id": "cisco-ios-line-idle-timeout",
			"title": "No terminal line stays open without input for ever (not checked on a real device)",
			"severity": "medium",
			"appliesTo": { "deviceTypes": [ "cisco_ios", "cisco_xe" ] },
			"check": {
				"kind": "section", "literal": "line", "requireSection": true, "checks": [
					{ "kind": "absent", "literal": "exec-timeout 0 0" },
					{ "kind": "absent", "literal": "no exec-timeout" }
				]
			},
			"remediation": "Give every line an 'exec-timeout' of a few minutes."
		},
		{
			"id": "cisco-ios-vty-access-class",
			"title": "Virtual terminal lines take connections from listed addresses only (not checked on a real device)",
			"severity": "medium",
			"appliesTo": { "deviceTypes": [ "cisco_ios", "cisco_xe" ] },
			"check": {
				"kind": "section", "literal": "line vty", "requireSection": true, "checks": [
					{ "kind": "present", "literal": "access-class <any> in" }
				]
			},
			"remediation": "Apply an access list with 'access-class <name> in' on every virtual terminal line."
		},
		{
			"id": "cisco-ios-login-banner",
			"title": "A banner is shown before the login (not checked on a real device)",
			"severity": "low",
			"appliesTo": { "deviceTypes": [ "cisco_ios", "cisco_xe" ] },
			"check": { "kind": "present", "literal": "banner login" },
			"remediation": "Set 'banner login' with a notice about authorized use."
		},
		{
			"id": "cisco-ios-http-server-off",
			"title": "The plain HTTP server is off (not checked on a real device)",
			"severity": "high",
			"appliesTo": { "deviceTypes": [ "cisco_ios", "cisco_xe" ] },
			"check": { "kind": "absent", "literal": "ip http server" },
			"remediation": "Disable it with 'no ip http server'."
		},
		{
			"id": "cisco-ios-source-route-off",
			"title": "Source routed packets are dropped (not checked on a real device)",
			"severity": "medium",
			"appliesTo": { "deviceTypes": [ "cisco_ios", "cisco_xe" ] },
			"check": { "kind": "present", "literal": "no ip source-route" },
			"remediation": "Set 'no ip source-route'."
		},
		{
			"id": "cisco-ios-no-snmp-community",
			"title": "No SNMP community is configured (not checked on a real device)",
			"severity": "high",
			"appliesTo": { "deviceTypes": [ "cisco_ios", "cisco_xe" ] },
			"check": { "kind": "absent", "literal": "snmp-server community" },
			"remediation": "Remove the communities and use SNMP version 3 with authentication and privacy."
		},
		{
			"id": "cisco-ios-logging-host",
			"title": "Log messages are sent to a server (not checked on a real device)",
			"severity": "medium",
			"appliesTo": { "deviceTypes": [ "cisco_ios", "cisco_xe" ] },
			"check": { "kind": "present", "literal": "logging host" },
			"remediation": "Name a log server with 'logging host'."
		},
		{
			"id": "cisco-ios-ntp-server",
			"title": "The clock follows a time server (not checked on a real device)",
			"severity": "medium",
			"appliesTo": { "deviceTypes": [ "cisco_ios", "cisco_xe" ] },
			"check": { "kind": "present", "literal": "ntp server" },
			"remediation": "Name a time server with 'ntp server'."
		}
		""";

	static partial void AddCiscoIos(List<string> rules) => rules.Add(CISCO_IOS);
}
