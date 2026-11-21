// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Templates.TextExtract.Conformance;

namespace GoldBull.NetTiller.Templates.TextExtract.Suggestion;

/// <summary>
/// The samples of the suggestion tests: recorded outputs from the curated fixtures, and small outputs written for one shape each.
/// </summary>
internal static class SuggestionSamples
{
	/// <summary>The <c>show ospf neighbor</c> output of a router: a table whose header has as many words as a row has cells, in CRLF text, with a line after the table.</summary>
	internal const string OSPF_NEIGHBOR = "juniper_junos/show_ospf_neighbor/juniper_junos_show_ospf_neighbor.raw";

	/// <summary>The <c>show module</c> output of a switch: a table with a separator line, header names of two words and rows that start with a space.</summary>
	internal const string MODULE = "cisco_ios/show_module/cisco_ios_show_module5.raw";

	/// <summary>The <c>show version</c> output of a router: key and value lines among free text.</summary>
	internal const string XR_VERSION = "cisco_xr/show_version/cisco_xr_show_version2.raw";

	/// <summary>The <c>show ip bgp summary</c> output: a table with ten columns between free text lines.</summary>
	internal const string BGP_SUMMARY = "vyatta_vyos/show_ip_bgp_summary/vyatta_vyos_show_ip_bgp_summary.raw";

	/// <summary>The monitor output of an Ethernet port: key and value lines with aligned keys and an empty value.</summary>
	internal const string PORT_MONITOR = "mikrotik_routeros/interface_ethernet_monitor_name_once/mikrotik_routeros_interface_ethernet_monitor_name_once2.raw";

	/// <summary>A table with a separator line below a header of single words.</summary>
	internal const string SEPARATED_TABLE = "Port  Status  Vlan\n----  ------  ----\nEt1   up      10\nEt2   down    20\n";

	/// <summary>A table without a header line.</summary>
	internal const string HEADERLESS_TABLE = "Et1 up 10\nEt2 down 20\n";

	/// <summary>A table with two rows, a key and value line before it and one after it.</summary>
	internal const string TABLE_WITH_PREFACE = "Host: sw1\nSite: lab\nPort Status Vlan\nEt1 up 10\nEt2 down 20\nEt3 up 30\n";

	/// <summary>Three key and value lines and a table of two rows: the key and value lines are the larger shape.</summary>
	internal const string KEYS_WITH_SMALL_TABLE = "Host: sw1\nSite: lab\nOwner: ops\nPort Status Vlan\nEt1 up 10\nEt2 down 20\n";

	/// <summary>A table with one column of each type that a suggestion can infer, and one text column.</summary>
	internal const string TYPED_TABLE =
		"Flag Count Big Size Ipsix Mac Time Ipfour Name\n"
		+ "yes 12 18446744073709551615 10K 2001:db8::1 aabb.ccdd.eeff 1h30m 10.0.0.1 alpha\n"
		+ "no 7 18446744073709551614 512 fe80::2 0011.2233.4455 00:05:30 10.0.0.2 beta\n";

	/// <summary>Two interface blocks that each start with the line of the key <c>Interface</c>.</summary>
	internal const string INTERFACE_BLOCKS = "Interface: Gi0/1\n  Status: up\n  Mtu: 1500\nInterface: Gi0/2\n  Status: down\n  Mtu: 9000\n";

	/// <summary>One block in which the key <c>Address</c> occurs twice.</summary>
	internal const string REPEATED_KEY = "Name: sw1\nAddress: 10.0.0.1\nAddress: 10.0.0.2\n";

	/// <summary>Two lines with the separator <c>=</c>.</summary>
	internal const string EQUALS_KEYS = "Mode = fast\nLimit = 5\n";

	/// <summary>Reads a curated fixture as the test project holds it.</summary>
	/// <param name="relativePath">The path below the curated fixtures, with forward slashes.</param>
	/// <returns>The text of the fixture.</returns>
	internal static string Read(string relativePath)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(relativePath);

		return Utf8Text.ReadAllText(Path.Combine(ConformanceLocations.CuratedFixturesDirectory, relativePath.Replace('/', Path.DirectorySeparatorChar)));
	}
}
