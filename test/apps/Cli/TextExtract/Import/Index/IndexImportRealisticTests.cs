// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.Apps.Cli.TextExtract.Import.Index.IndexImportSupport;

namespace GoldBull.Apps.Cli.TextExtract.Import.Index;

/// <summary>
/// Tests of the index importer on invented lines shaped like the ones of the bundled collection (Appendix A.7): a comment header,
/// indented comments, a bare <c>#</c>, template sets, the two hostname columns, completion groups inside alternations,
/// non-capturing groups and trailing anchors, a trailing blank line, and an index with thousands of entries. The expected
/// catalog texts are worked out by hand from sections 3.5 and 3.7 of docs/dev/textextract/converter-spec.md.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class IndexImportRealisticTests
{
	/// <summary>Completion groups inside alternations, groups and anchors in the style of the bundled index (Appendix A.7), for invented commands: the command and the pattern it becomes.</summary>
	public static TheoryData<string, string> BundledStyleCommands => new()
	{
		{ @"sh[[ow]] (po[[rts]] st[[atus]]|po[[rts]])$", @"sh(o(w)?)? (po(r(t(s)?)?)? st(a(t(u(s)?)?)?)?|po(r(t(s)?)?)?)$" },
		{ @"sh[[ow]] (?:ip[[v6]] ro[[ute]]|ro[[ute]] ev[[ent]]) su[[mmary]]", @"sh(o(w)?)? (?:ip(v(6)?)? ro(u(t(e)?)?)?|ro(u(t(e)?)?)? ev(e(n(t)?)?)?) su(m(m(a(r(y)?)?)?)?)?" },
		{ @"sh[[ow]] cl[[ock-skew]]", @"sh(o(w)?)? cl(o(c(k(-(s(k(e(w)?)?)?)?)?)?)?)?" },
		{ @"sh[[ow]] sw[[itch]]( me[[mbers]])?\s*$", @"sh(o(w)?)? sw(i(t(c(h)?)?)?)?( me(m(b(e(r(s)?)?)?)?)?)?\s*$" },
		{ @"lst ap in[[fo]] (\d+\s*|\d+ \d+ \d+\s*)\s*[[all]] *$", @"lst ap in(f(o)?)? (\d+\s*|\d+ \d+ \d+\s*)\s*(a(l(l)?)?)? *$" },
		{ @"sh[[ow]] lo[[g]] (\d+ )?ta[[il]]", @"sh(o(w)?)? lo(g)? (\d+ )?ta(i(l)?)?" },
		{ @"sh[[ow]] vl[[an]] i[[d]](?: tag n[[ame]] )?b[[rief]]", @"sh(o(w)?)? vl(a(n)?)? i(d)?(?: tag n(a(m(e)?)?)? )?b(r(i(e(f)?)?)?)?" },
		{ @"sh[[ow]] ne[[ighbor]] i[[nfo]] a[[dj-node]] .+", @"sh(o(w)?)? ne(i(g(h(b(o(r)?)?)?)?)?)? i(n(f(o)?)?)? a(d(j(-(n(o(d(e)?)?)?)?)?)?)? .+" },
		{ @"get[[ id]]", @"get( (i(d)?)?)?" },
	};

	private static string Sample()
	{
		return Marked("""
				# A fictional index for the realistic-sample tests.
				# The platforms in it are invented.
				#
				<SP><SP># Every command in it is made up.
				<TAB># It only exercises the converter.<SP><SP>
				<SP># Nothing in it comes from a real device
				Template, Hostname, Platform, Command

				zephyr_os_show_uptime.textfsm, .*, zephyr_os, up[[time]]

				quark_sw_show_ports_status.textfsm, .*, quark_sw, sh[[ow]] po[[rts]] st[[atus]]$
				quark_sw_show_ports_counters.textfsm, .*^, quark_sw, sh[[ow]] po[[rts]] (co[[unters]]|er[[rors]])

				nimbus_net_show_peers.textfsm:nimbus_net_show_peers_detail.textfsm:nimbus_net_show_peers_stats.textfsm, .*, nimbus_net, sh[[ow]] pe[[ers]]
				nimbus_net_show_route_table.textfsm, .*, (nimbus|cirrus)_net, show (?:ip|ipv6) ro[[ute]]( vrf \S+)?

				orchid_ap_list_clients.textfsm, .*, orchid_ap, ls cl[[ients]] \d+ *$
				orchid_ap_list_radios.textfsm:orchid_ap_list_radios_detail.textfsm, .*, orchid_ap, ls ra[[dios]] \d*\s*[[all]]

				<SP><SP># the invented firewall platform
				vesper_fw_show_rules.textfsm, .*, vesper_fw, sh[[ow]] ru[[les]] (inbound|outbound)\s*$
				vesper_fw_show_zones.textfsm, .*^, vesper_fw, sh[[ow]] zo[[nes]] \S+

				plume_x_get_status.textfsm, .*, plume_x, get s[[tatus]]
				""") + "\n";
	}

	private static string SampleCatalog()
	{
		return Legacy("""
				catalog 1

				# A fictional index for the realistic-sample tests.
				# The platforms in it are invented.
				#
				# Every command in it is made up.
				# It only exercises the converter.
				# Nothing in it comes from a real device

				entry `zephyr_os` `up(t(i(m(e)?)?)?)?` uses zephyr_os_show_uptime

				entry `quark_sw` `sh(o(w)?)? po(r(t(s)?)?)? st(a(t(u(s)?)?)?)?$` uses quark_sw_show_ports_status
				entry `quark_sw` `sh(o(w)?)? po(r(t(s)?)?)? (co(u(n(t(e(r(s)?)?)?)?)?)?|er(r(o(r(s)?)?)?)?)` uses quark_sw_show_ports_counters

				entry `nimbus_net` `sh(o(w)?)? pe(e(r(s)?)?)?` uses nimbus_net_show_peers, nimbus_net_show_peers_detail, nimbus_net_show_peers_stats
				entry `(nimbus|cirrus)_net` `show (?:ip|ipv6) ro(u(t(e)?)?)?( vrf \S+)?` uses nimbus_net_show_route_table

				entry `orchid_ap` `ls cl(i(e(n(t(s)?)?)?)?)? \d+ *$` uses orchid_ap_list_clients
				entry `orchid_ap` `ls ra(d(i(o(s)?)?)?)? \d*\s*(a(l(l)?)?)?` uses orchid_ap_list_radios, orchid_ap_list_radios_detail

				# the invented firewall platform
				entry `vesper_fw` `sh(o(w)?)? ru(l(e(s)?)?)? (inbound|outbound)\s*$` uses vesper_fw_show_rules
				entry `vesper_fw` `sh(o(w)?)? zo(n(e(s)?)?)? \S+` uses vesper_fw_show_zones

				entry `plume_x` `get s(t(a(t(u(s)?)?)?)?)?` uses plume_x_get_status
				""") + "\n";
	}

	/// <summary>A command written like the ones of the bundled index becomes the expected pattern, and the catalog reader accepts it.</summary>
	/// <param name="command">The command as written in the legacy index.</param>
	/// <param name="pattern">The pattern it becomes.</param>
	[Theory]
	[MemberData(nameof(BundledStyleCommands))]
	public void Convert_CommandInTheStyleOfTheBundledIndex_BecomesTheExpectedPattern(string command, string pattern)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(command);
		ArgumentNullException.ThrowIfNull(pattern);
		string legacy = HEADER_LINE + "\nx.textfsm, .*, p, " + command + "\n";

		// Act
		ImportResult result = ConvertIndex(legacy);

		// Assert
		AssertConverted(result, "catalog 1\n\nentry `p` `" + pattern + "` uses x\n");
	}

	/// <summary>A fictional sample index in the style of the bundled one, header comments included, converts to the expected catalog.</summary>
	[Fact]
	public void Convert_SampleIndexInTheStyleOfTheBundledOne_ProducesTheExpectedCatalog()
	{
		// Act
		ImportResult result = ConvertIndex(Sample());

		// Assert
		AssertConverted(result, SampleCatalog());
	}

	/// <summary>The converted sample is read back by the catalog reader with the expected entries, and its entries are found by the commands the device would be given.</summary>
	[Fact]
	public void Convert_SampleIndexInTheStyleOfTheBundledOne_FindsEntriesByPlatformAndCommand()
	{
		// Arrange
		ImportResult result = ConvertIndex(Sample());
		TemplateCatalog catalog = TemplateCatalog.Parse(result.Text!).Catalog!;

		// Act
		CatalogEntry? setEntry = catalog.Find("nimbus_net", "sh pe");
		CatalogEntry? alternativePlatform = catalog.Find("cirrus_net", "show ipv6 rou vrf blue");
		CatalogEntry? insideAlternation = catalog.Find("quark_sw", "sh po er");
		CatalogEntry? anchored = catalog.Find("orchid_ap", "ls cli 12");
		CatalogEntry? anchoredTooLong = catalog.Find("orchid_ap", "ls cli 12 extra");
		CatalogEntry? unknownPlatform = catalog.Find("nimbus_netx", "show peers");

		// Assert
		Assert.Equal(
			["nimbus_net_show_peers", "nimbus_net_show_peers_detail", "nimbus_net_show_peers_stats"],
			Assert.IsType<CatalogEntry>(setEntry).TemplateNames);
		Assert.Equal(["nimbus_net_show_route_table"], Assert.IsType<CatalogEntry>(alternativePlatform).TemplateNames);
		Assert.Equal(["quark_sw_show_ports_counters"], Assert.IsType<CatalogEntry>(insideAlternation).TemplateNames);
		Assert.Equal(["orchid_ap_list_clients"], Assert.IsType<CatalogEntry>(anchored).TemplateNames);
		Assert.Null(anchoredTooLong);
		Assert.Null(unknownPlatform);
	}

	/// <summary>An index of thousands of entries converts, and the catalog reader accepts every one of them.</summary>
	[Fact]
	public void Convert_ThousandsOfEntries_AreAllConverted()
	{
		// Arrange
		const int COUNT = 3000;
		StringBuilder legacy = new(HEADER_LINE);
		legacy.Append('\n');
		for (int i = 0; i < COUNT; i++)
		{
			string number = i.ToString(CultureInfo.InvariantCulture);
			legacy.Append('t').Append(number).Append(".textfsm, .*, p").Append(number).Append(", sh[[ow]] x").Append(number).Append('\n');
		}

		// Act
		ImportResult result = ConvertIndex(legacy.ToString());

		// Assert
		Assert.True(result.Succeeded);
		Assert.Empty(result.Diagnostics);
		TemplateCatalog catalog = TemplateCatalog.Parse(result.Text!).Catalog!;
		Assert.Equal(COUNT, catalog.Entries.Count);
		Assert.Equal(["t2999"], catalog.Entries[COUNT - 1].TemplateNames);
		Assert.Equal("sh(o(w)?)? x2999", catalog.Entries[COUNT - 1].CommandPattern);
	}
}
