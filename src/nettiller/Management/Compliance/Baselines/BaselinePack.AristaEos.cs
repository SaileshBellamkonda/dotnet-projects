// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance.Baselines;

// The rules of Arista EOS.
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
internal static partial class BaselinePack
{
	private const string ARISTA_EOS = """
		{
			"id": "arista-eos-telnet-off",
			"title": "The Telnet server is off (not checked on a real device)",
			"severity": "high",
			"appliesTo": { "deviceTypes": [ "arista_eos" ] },
			"check": {
				"kind": "section", "literal": "management telnet", "requireSection": false, "checks": [
					{ "kind": "absent", "literal": "no shutdown" }
				]
			},
			"remediation": "Enter 'management telnet' and set 'shutdown'."
		},
		{
			"id": "arista-eos-eapi-no-http",
			"title": "The command API does not answer over plain HTTP (not checked on a real device)",
			"severity": "high",
			"appliesTo": { "deviceTypes": [ "arista_eos" ] },
			"check": {
				"kind": "section", "literal": "management api http-commands", "requireSection": false, "checks": [
					{ "kind": "absent", "literal": "protocol http" }
				]
			},
			"remediation": "Set 'no protocol http' under 'management api http-commands' and use HTTPS."
		},
		{
			"id": "arista-eos-ssh-idle-timeout",
			"title": "Idle SSH sessions are closed (not checked on a real device)",
			"severity": "medium",
			"appliesTo": { "deviceTypes": [ "arista_eos" ] },
			"check": {
				"kind": "section", "literal": "management ssh", "requireSection": true, "checks": [
					{ "kind": "present", "literal": "idle-timeout" },
					{ "kind": "absent", "literal": "idle-timeout 0" }
				]
			},
			"remediation": "Set 'idle-timeout' to a few minutes under 'management ssh'."
		},
		{
			"id": "arista-eos-console-idle-timeout",
			"title": "Idle console sessions are closed (not checked on a real device)",
			"severity": "medium",
			"appliesTo": { "deviceTypes": [ "arista_eos" ] },
			"check": {
				"kind": "section", "literal": "management console", "requireSection": true, "checks": [
					{ "kind": "present", "literal": "idle-timeout" },
					{ "kind": "absent", "literal": "idle-timeout 0" }
				]
			},
			"remediation": "Set 'idle-timeout' to a few minutes under 'management console'."
		},
		{
			"id": "arista-eos-no-snmp-community",
			"title": "No SNMP community is configured (not checked on a real device)",
			"severity": "high",
			"appliesTo": { "deviceTypes": [ "arista_eos" ] },
			"check": { "kind": "absent", "literal": "snmp-server community" },
			"remediation": "Remove the communities and use SNMP version 3 with authentication and privacy."
		},
		{
			"id": "arista-eos-logging-host",
			"title": "Log messages are sent to a server (not checked on a real device)",
			"severity": "medium",
			"appliesTo": { "deviceTypes": [ "arista_eos" ] },
			"check": { "kind": "present", "regex": "^logging (vrf [^ ]+ )?host " },
			"remediation": "Name a log server with 'logging host'."
		},
		{
			"id": "arista-eos-ntp-server",
			"title": "The clock follows a time server (not checked on a real device)",
			"severity": "medium",
			"appliesTo": { "deviceTypes": [ "arista_eos" ] },
			"check": { "kind": "present", "literal": "ntp server" },
			"remediation": "Name a time server with 'ntp server'."
		},
		{
			"id": "arista-eos-aaa-login-authentication",
			"title": "Logins are authenticated by an AAA method list (not checked on a real device)",
			"severity": "medium",
			"appliesTo": { "deviceTypes": [ "arista_eos" ] },
			"check": { "kind": "present", "literal": "aaa authentication login" },
			"remediation": "Add an 'aaa authentication login' method list."
		},
		{
			"id": "arista-eos-aaa-exec-authorization",
			"title": "Exec sessions are authorized (not checked on a real device)",
			"severity": "medium",
			"appliesTo": { "deviceTypes": [ "arista_eos" ] },
			"check": { "kind": "present", "literal": "aaa authorization exec" },
			"remediation": "Add an 'aaa authorization exec' method list."
		},
		{
			"id": "arista-eos-aaa-exec-accounting",
			"title": "Exec sessions are accounted (not checked on a real device)",
			"severity": "low",
			"appliesTo": { "deviceTypes": [ "arista_eos" ] },
			"check": { "kind": "present", "literal": "aaa accounting exec" },
			"remediation": "Add 'aaa accounting exec' with a server group that keeps the records."
		},
		{
			"id": "arista-eos-root-login-off",
			"title": "The root account cannot log in (not checked on a real device)",
			"severity": "high",
			"appliesTo": { "deviceTypes": [ "arista_eos" ] },
			"check": { "kind": "absent", "literal": "aaa root" },
			"remediation": "Set 'no aaa root'."
		},
		{
			"id": "arista-eos-no-remote-login-without-password",
			"title": "Accounts without a password cannot log in over the network (not checked on a real device)",
			"severity": "critical",
			"appliesTo": { "deviceTypes": [ "arista_eos" ] },
			"check": { "kind": "absent", "literal": "aaa authentication policy local allow-nopassword-remote-login" },
			"remediation": "Remove 'aaa authentication policy local allow-nopassword-remote-login' and give every account a password."
		},
		{
			"id": "arista-eos-login-lockout",
			"title": "Repeated login failures lock the account out (not checked on a real device)",
			"severity": "medium",
			"appliesTo": { "deviceTypes": [ "arista_eos" ] },
			"check": { "kind": "present", "literal": "aaa authentication policy lockout" },
			"remediation": "Set 'aaa authentication policy lockout' with the failures and the duration."
		},
		{
			"id": "arista-eos-password-length",
			"title": "New passwords have a shortest length (not checked on a real device)",
			"severity": "medium",
			"appliesTo": { "deviceTypes": [ "arista_eos" ] },
			"check": {
				"kind": "section", "literal": "management security", "requireSection": true, "checks": [
					{ "kind": "present", "regex": " length [0-9]+$" }
				]
			},
			"remediation": "Set a minimum password length under 'management security'."
		},
		{
			"id": "arista-eos-login-banner",
			"title": "A banner is shown before the login (not checked on a real device)",
			"severity": "low",
			"appliesTo": { "deviceTypes": [ "arista_eos" ] },
			"check": { "kind": "present", "literal": "banner login" },
			"remediation": "Set 'banner login' with a notice about authorized use."
		}
		""";

	static partial void AddAristaEos(List<string> rules) => rules.Add(ARISTA_EOS);
}
