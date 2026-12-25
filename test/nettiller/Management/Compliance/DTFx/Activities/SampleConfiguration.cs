// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance.DTFx.Activities;

/// <summary>
/// A small Cisco IOS configuration and the rule pack that it is checked against: one rule passes on it and one rule
/// fails on it, with one line of evidence.
/// </summary>
internal static class SampleConfiguration
{
	/// <summary>The line that fails the rule <see cref="NO_TELNET"/>.</summary>
	internal const string TELNET_LINE = " transport input telnet";

	/// <summary>A secret that the built-in redaction of the platform masks.</summary>
	internal const string COMMUNITY = "Branch-Read-7";

	/// <summary>A secret that only the branch domain masks, by a pattern of its own.</summary>
	internal const string BRANCH_TOKEN = "Tok-99-Secret";

	/// <summary>The configuration.</summary>
	internal const string TEXT = "hostname edge\r\n"
		+ "service password-encryption\r\n"
		+ "snmp-server community " + COMMUNITY + " RO\r\n"
		+ "branch-token " + BRANCH_TOKEN + "\r\n"
		+ "line vty 0 4\r\n"
		+ TELNET_LINE + "\r\n"
		+ "end\r\n";

	/// <summary>The identifier of the rule pack.</summary>
	internal const string RULE_PACK = "lab";

	/// <summary>The rule that passes.</summary>
	internal const string ENCRYPTION = "password-encryption";

	/// <summary>The rule that fails.</summary>
	internal const string NO_TELNET = "no-telnet";

	/// <summary>The rule pack.</summary>
	internal const string PACK_JSON = """
		{
			"id": "lab",
			"version": "1.0",
			"rules": [
				{ "id": "password-encryption", "title": "Passwords are encrypted", "severity": "medium", "check": { "kind": "present", "literal": "service password-encryption" } },
				{ "id": "no-telnet", "title": "No Telnet on the lines", "severity": "high", "check": { "kind": "absent", "regex": "^transport input telnet" } }
			]
		}
		""";
}
