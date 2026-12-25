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
			"remediation": "Set the enable password with 'enable secret'."
		},
		{
			"id": "cisco-ios-no-enable-password",
			"title": "No enable password is kept beside the secret (not checked on a real device)",
			"severity": "high",
			"appliesTo": { "deviceTypes": [ "cisco_ios", "cisco_xe" ] },
			"check": { "kind": "absent", "literal": "enable password" },
			"remediation": "Remove 'enable password' and keep 'enable secret' only."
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
			"id": "cisco-ios-user-nopassword",
			"title": "No local user can log in without a password (not checked on a real device)",
			"severity": "critical",
			"appliesTo": { "deviceTypes": [ "cisco_ios", "cisco_xe" ] },
			"check": {
				"kind": "absent", "lines": [
					{ "literal": "username <any> nopassword" },
					{ "literal": "username <any> privilege <any> nopassword" },
					{ "literal": "username <any> view <any> nopassword" },
					{ "literal": "username <any> privilege <any> view <any> nopassword" }
				]
			},
			"remediation": "Give every user a secret, or delete the user."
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
			"title": "Logins are authenticated by a default AAA method list (not checked on a real device)",
			"severity": "medium",
			"appliesTo": { "deviceTypes": [ "cisco_ios", "cisco_xe" ] },
			"check": { "kind": "present", "regex": "^aaa authentication login default( ([^nN ]|[nN]([^oO ]|[oO]([^nN ]|[nN][^eE ])))[^ ]*)+$" },
			"remediation": "Set 'aaa authentication login default' with methods that check the user, and no 'none'."
		},
		{
			"id": "cisco-ios-aaa-exec-accounting",
			"title": "Exec sessions are accounted by default (not checked on a real device)",
			"severity": "low",
			"appliesTo": { "deviceTypes": [ "cisco_ios", "cisco_xe" ] },
			"check": { "kind": "present", "regex": "^aaa accounting exec default( ([^nN ]|[nN]([^oO ]|[oO]([^nN ]|[nN][^eE ])))[^ ]*)+$" },
			"remediation": "Set 'aaa accounting exec default' with a server group that keeps the records, and not 'none'."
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
					{ "kind": "absent", "regex": "^exec-timeout 0( 0)?$" },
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
			"check": { "kind": "present", "regex": "^banner login +(\\^[A-Za-z]|[^ ^])$" },
			"remediation": "Set 'banner login' with a notice about authorized use."
		},
		{
			"id": "cisco-ios-http-server-off",
			"title": "The plain HTTP server is off (not checked on a real device)",
			"severity": "high",
			"appliesTo": { "deviceTypes": [ "cisco_ios", "cisco_xe" ] },
			"check": { "kind": "present", "literal": "no ip http server" },
			"remediation": "Set 'no ip http server'."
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
			"title": "No SNMP community and no version 1 or 2c receiver is configured (not checked on a real device)",
			"severity": "high",
			"appliesTo": { "deviceTypes": [ "cisco_ios", "cisco_xe" ] },
			"check": {
				"kind": "absent", "lines": [
					{ "literal": "snmp-server community" },
					@receivers@
				]
			},
			"remediation": "Remove the communities and the version 1 and 2c receivers, and use SNMP version 3 with authentication and privacy."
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

	static partial void AddCiscoIos(List<string> rules) => rules.Add(CISCO_IOS.Replace(RECEIVERS, ReceiverLines(), StringComparison.Ordinal));
}
