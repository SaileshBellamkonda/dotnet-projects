// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Text;

namespace GoldBull.NetTiller.Management.Compliance;

/// <summary>
/// The tree of blocks that the parser makes of invented configurations. A tree is written here as one row for each line: its number, two dots for each block around
/// it, and its text.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class ConfigBlockParserTests
{
	[Fact]
	public void Parse_IndentedConfiguration_MakesBlocksFromTheIndentation()
	{
		const string TEXT =
			"hostname edge-1\r\n"
			+ "!\r\n"
			+ "interface Ethernet1\r\n"
			+ " description uplink\r\n"
			+ "\r\n"
			+ " ip address 192.0.2.1 255.255.255.0\r\n"
			+ "router bgp 65000\r\n"
			+ " address-family ipv4\r\n"
			+ "  neighbor 192.0.2.2 activate\r\n"
			+ " exit-address-family\r\n"
			+ "line vty 0 4";

		Assert.Equal(
			[
				"1 hostname edge-1",
				"2 !",
				"3 interface Ethernet1",
				"4 ..description uplink",
				"6 ..ip address 192.0.2.1 255.255.255.0",
				"7 router bgp 65000",
				"8 ..address-family ipv4",
				"9 ....neighbor 192.0.2.2 activate",
				"10 ..exit-address-family",
				"11 line vty 0 4",
			],
			Rows(ConfigBlockParser.Parse(TEXT)));
	}

	// Blocks of EOS step by three spaces, and a block may step back by less than it stepped in.
	[Fact]
	public void Parse_UnevenSteps_PutsALineBelowTheNearestLineWithLessIndentation()
	{
		const string TEXT = "management api\n   transport https\n      cipher strong\n    no shutdown\n   vrf MGMT\nend";

		Assert.Equal(
			["1 management api", "2 ..transport https", "3 ....cipher strong", "4 ....no shutdown", "5 ..vrf MGMT", "6 end"],
			Rows(ConfigBlockParser.Parse(TEXT)));
	}

	[Fact]
	public void Parse_Braces_MakesBlocksAndLeavesOutTheClosingLines()
	{
		const string TEXT =
			"system {\r\n"
			+ "    services {\r\n"
			+ "        ssh;\r\n"
			+ "    }\r\n"
			+ "    host-name edge-2;\r\n"
			+ "}\r\n"
			+ "snmp {\r\n"
			+ "community public {\r\n"
			+ "authorization read-only;\r\n"
			+ "}\r\n"
			+ "}";

		Assert.Equal(
			[
				"1 system {",
				"2 ..services {",
				"3 ....ssh;",
				"5 ..host-name edge-2;",
				"7 snmp {",
				"8 ..community public {",
				"9 ....authorization read-only;",
			],
			Rows(ConfigBlockParser.Parse(TEXT)));
	}

	// A brace that nothing closes, or that closes nothing, is text: a banner must not swallow the configuration after it.
	[Fact]
	public void Parse_BracesWithoutAPartner_AreOrdinaryLines()
	{
		const string TEXT = "banner motd ^C\n}\nkeep out {\n^C\nhostname edge-3";

		Assert.Equal(["1 banner motd ^C", "2 }", "3 keep out {", "4 ^C", "5 hostname edge-3"], Rows(ConfigBlockParser.Parse(TEXT)));
	}

	[Fact]
	public void Parse_FortiOsBlocks_KeepsTheirClosingWordsAsPrinted()
	{
		const string TEXT =
			"config system interface\r\n"
			+ "    edit \"port1\"\r\n"
			+ "        set allowaccess ping https\r\n"
			+ "    next\r\n"
			+ "end\r\n"
			+ "config system global\r\n"
			+ "    set admintimeout 5\r\n"
			+ "end";

		Assert.Equal(
			[
				"1 config system interface",
				"2 ..edit \"port1\"",
				"3 ....set allowaccess ping https",
				"4 ..next",
				"5 end",
				"6 config system global",
				"7 ..set admintimeout 5",
				"8 end",
			],
			Rows(ConfigBlockParser.Parse(TEXT)));
	}

	// A quoted value over several lines holds text of any indentation and braces, which shapes no block.
	[Fact]
	public void Parse_AQuotedValueOverSeveralLines_KeepsTheBlockAroundIt()
	{
		const string TEXT =
			"config system replacemsg http\r\n"
			+ "    edit \"block\"\r\n"
			+ "        set buffer \"<style>\r\n"
			+ "body {\r\n"
			+ "\\\"quoted\\\"\r\n"
			+ "}\r\n"
			+ "</style>\"\r\n"
			+ "        set format html\r\n"
			+ "    next\r\n"
			+ "end";

		Assert.Equal(
			[
				"1 config system replacemsg http",
				"2 ..edit \"block\"",
				"3 ....set buffer \"<style>",
				"4 ......body {",
				"5 ......\\\"quoted\\\"",
				"6 ......}",
				"7 ......</style>\"",
				"8 ....set format html",
				"9 ..next",
				"10 end",
			],
			Rows(ConfigBlockParser.Parse(TEXT)));
	}

	// A quote in a line that sets no value, and an inch mark inside a word, shape nothing.
	[Fact]
	public void Parse_AQuoteThatOpensNoValue_IsText()
	{
		const string TEXT = "interface Ethernet1\n description 12\" pipe\n set x 19\"\n mtu 9000\ninterface Ethernet2";

		Assert.Equal(
			["1 interface Ethernet1", "2 ..description 12\" pipe", "3 ..set x 19\"", "4 ..mtu 9000", "5 interface Ethernet2"],
			Rows(ConfigBlockParser.Parse(TEXT)));
	}

	// What follows a quote that nothing closes may be the rest of the value or configuration, so neither is assumed.
	[Fact]
	public void Parse_AQuoteThatNothingCloses_IsRefused()
	{
		InvalidDataException failure = Assert.Throws<InvalidDataException>(() => ConfigBlockParser.Parse("set x \"Zq9Mark\n mtu 9000"));

		Assert.Equal("Line 1 of the configuration opens a quoted value whose end cannot be told.", failure.Message);
	}

	[Fact]
	public void Parse_FlatSetLines_GivesEveryLineAtTheTop()
	{
		const string TEXT = "set system host-name edge-4\nset system services ssh\nset interfaces ge-0/0/0 unit 0\n";

		Assert.Equal(
			["1 set system host-name edge-4", "2 set system services ssh", "3 set interfaces ge-0/0/0 unit 0"],
			Rows(ConfigBlockParser.Parse(TEXT)));
	}

	[Theory]
	[InlineData("a\r\n b\r\nc")]
	[InlineData("a\r b\rc")]
	[InlineData("a  \n\tb \nc\n\n")]
	public void Parse_AnyLineEndingAndTabs_GivesTheSameTree(string text) => Assert.Equal(["1 a", "2 ..b", "3 c"], Rows(ConfigBlockParser.Parse(text)));

	[Theory]
	[InlineData("")]
	[InlineData(" \n\n")]
	public void Parse_NoLines_GivesNoNodes(string text) => Assert.Empty(ConfigBlockParser.Parse(text));

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void Parse_BlocksDeeperThanTheCap_IsRefused(bool braces)
	{
		string atTheCap = Nested(ConfigBlockParser.MAX_DEPTH, braces);
		string over = Nested(ConfigBlockParser.MAX_DEPTH + 1, braces);

		Assert.NotEmpty(ConfigBlockParser.Parse(atTheCap));
		InvalidDataException failure = Assert.Throws<InvalidDataException>(() => ConfigBlockParser.Parse(over));

		Assert.Equal("Line 65 of the configuration stands in more blocks than the parser takes.", failure.Message);
	}

	// The message names the line by its number and quotes nothing of it.
	[Fact]
	public void Parse_ALineLongerThanTheCap_IsRefused()
	{
		string atTheCap = new('x', ConfigBlockParser.MAX_LINE_LENGTH);

		Assert.Single(ConfigBlockParser.Parse(atTheCap));
		InvalidDataException failure = Assert.Throws<InvalidDataException>(() => ConfigBlockParser.Parse("a\n" + atTheCap + "x"));

		Assert.Equal("Line 2 of the configuration is longer than the parser takes.", failure.Message);
	}

	[Fact]
	public void Parse_MoreLinesThanTheCap_IsRefused()
	{
		string atTheCap = "a" + new string('\n', ConfigBlockParser.MAX_LINES - 1);

		Assert.Single(ConfigBlockParser.Parse(atTheCap));
		InvalidDataException failure = Assert.Throws<InvalidDataException>(() => ConfigBlockParser.Parse(atTheCap + "\nb"));

		Assert.Equal("The configuration has more lines than the parser takes.", failure.Message);
	}

	private static string Nested(int depth, bool braces)
	{
		StringBuilder text = new();
		for (int level = 0; level < depth; level++)
		{
			_ = braces ? text.Append("a {\n") : text.Append(' ', level).Append("a\n");
		}

		for (int level = 0; braces && level < depth; level++)
		{
			_ = text.Append("}\n");
		}

		return text.ToString();
	}

	private static List<string> Rows(IReadOnlyList<ConfigBlockNode> nodes)
	{
		List<string> rows = [];
		Add(nodes, 0);
		return rows;

		void Add(IReadOnlyList<ConfigBlockNode> level, int depth)
		{
			foreach (ConfigBlockNode node in level)
			{
				rows.Add(node.LineNumber.ToString(CultureInfo.InvariantCulture) + " " + new string('.', depth * 2) + node.Text);
				Add(node.Children, depth + 1);
			}
		}
	}
}
