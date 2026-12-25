// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance;

/// <summary>
/// The text of a banner is not configuration: a line of it must not satisfy a check, and it must not shape a block. Where the end of a banner cannot be told for
/// certain the whole text is refused, because a wrong end would hide configuration. Every banner here is invented.
/// </summary>
public sealed partial class ConfigBlockParserTests
{
	[Theory]
	[InlineData("cisco_ios")]
	[InlineData("cisco_xe")]
	[InlineData("CISCO_XR")]
	[InlineData("cisco_nxos")]
	public void Parse_DelimitedBanner_LeavesItsTextOutOfTheConfiguration(string deviceType)
	{
		const string TEXT = "hostname edge-1\nbanner motd ^C\nservice password-encryption\ninterface Loopback0\n {\n^C\ninterface Ethernet1\n no shutdown\n";

		Assert.Equal(["1 hostname edge-1", "2 banner motd ^C", "7 interface Ethernet1", "8 ..no shutdown"], Configuration(ConfigBlockParser.Parse(TEXT, deviceType)));
	}

	// What follows the delimiter on the first line is already the text of the banner.
	[Theory]
	[InlineData("banner login ^C service password-encryption ^C", "banner login ^C")]
	[InlineData("banner motd ^Cservice password-encryption^C", "banner motd ^C")]
	[InlineData("banner motd \u0003service password-encryption\u0003", "banner motd \u0003")]
	[InlineData("banner motd #service password-encryption#", "banner motd #")]
	public void Parse_BannerOnOneLine_KeepsOnlyItsCommand(string line, string command) =>
		Assert.Equal(["1 " + command, "2 hostname edge-1"], Configuration(ConfigBlockParser.Parse(line + "\nhostname edge-1", "cisco_ios")));

	[Theory]
	[InlineData("banner motd ^CWelcome\nno ip http server\nbye ^C", "banner motd ^C")]
	[InlineData("banner exec @\nno ip http server\n@", "banner exec @")]
	[InlineData("aaa authentication fail-message ^C\nno ip http server\n^C", "aaa authentication fail-message ^C")]
	[InlineData(" vacant-message ^C\nno ip http server\n^C", "vacant-message ^C")]
	[InlineData("menu guest title ^C\nno ip http server\n^C", "menu guest title ^C")]
	[InlineData("menu guest prompt ^C\nno ip http server\n^C", "menu guest prompt ^C")]
	[InlineData("refuse-message ^C\nno ip http server\n^C", "refuse-message ^C")]
	public void Parse_OtherDelimitedTexts_AreLeftOutToo(string banner, string command)
	{
		ArgumentNullException.ThrowIfNull(banner);
		int after = banner.Split('\n').Length + 1;

		Assert.Equal(
			["1 " + command, after.ToString(CultureInfo.InvariantCulture) + " hostname edge-1"],
			Configuration(ConfigBlockParser.Parse(banner + "\nhostname edge-1", "cisco_ios")));
	}

	[Theory]
	[InlineData("cisco_ios", "banner motd ^C\nZq9Mark")]
	[InlineData("cisco_ios", "macro name Zq9Mark\nZq9Mark")]
	[InlineData("cisco_xe", "macro name lab\nZq9Mark\nmacro name other\nhostname edge-1\n@")]
	[InlineData("cisco_ios", "banner motd ^C text\nZq9Mark\nhostname edge-1")]
	[InlineData("cisco_ios", "banner motd #\nZq9Mark")]
	[InlineData("cisco_ios", "Zq9Mark\n^C\nhostname edge-1")]
	// Only a banner header opens a text: two other lines with a delimiter must not hide the lines between them.
	[InlineData("cisco_ios", "description Zq9Mark ^C\nhostname edge-1\ndescription ^C")]
	[InlineData("cisco_ios", "menu guest text 1 Zq9Mark ^C\nhostname edge-1\n^C")]
	[InlineData("huawei_vrp", "description Zq9Mark ^C\nsysname edge-1\ndescription ^C")]
	[InlineData("cisco_nxos", "snmp-server location Zq9Mark \u0003\nhostname edge-1\n\u0003")]
	[InlineData("cisco_ios", "banner motd ^C\nZq9Mark ^C more\nhostname edge-1")]
	[InlineData("cisco_ios", "banner motd ^C Zq9Mark ^C more")]
	[InlineData("cisco_ios", "banner login ^C\nZq9Mark password: <redacted>\nip http server\nbanner motd ^C\nhi\n^C")]
	[InlineData("cisco_nxos", "banner motd #\nZq9Mark <redacted>\ninterface Ethernet1\n description uplink#2")]
	[InlineData("cisco_ios", "banner motd <redacted>\nZq9Mark")]
	[InlineData("cisco_ios", "banner motd default\nZq9Mark d")]
	[InlineData("cisco_ios", "banner motd\nZq9Mark")]
	[InlineData("arista_eos", "banner motd\nZq9Mark\nhostname edge-1")]
	[InlineData("arista_eos", "banner login\nZq9Mark\nbanner motd\nhi\nEOF")]
	[InlineData("huawei_vrp", "header login information \"Zq9Mark\nsysname edge-1")]
	[InlineData("fortinet", "config system replacemsg admin\n set buffer \"Zq9Mark\nend")]
	[InlineData("paloalto_panos", "set deviceconfig system login-banner \"Zq9Mark\nset deviceconfig system hostname edge-1")]
	[InlineData("vyos", "set system login banner pre-login 'Zq9Mark\nset system host-name edge-1")]
	// The closing quote is gone and the next one opens another banner: what lies between is not the text of the first.
	[InlineData("vyos", "banner {\n    pre-login \"Zq9Mark <redacted>\n}\nservice {\n}\nbanner {\n    post-login \"\nbye\"\n}")]
	[InlineData("juniper_junos", "system {\n    login {\n        message \"Zq9Mark\n    }\n}")]
	public void Parse_BannerWithoutACertainEnd_IsRefusedWithoutQuotingIt(string deviceType, string text)
	{
		InvalidDataException failure = Assert.Throws<InvalidDataException>(() => ConfigBlockParser.Parse(text, deviceType));

		Assert.Contains("banner", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("Zq9Mark", failure.Message, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("banner motd\nip http server\n!\nEOF\nhostname edge-1", "banner motd")]
	[InlineData("banner login\n  indented ^C text\n}\n  EOF\nhostname edge-1", "banner login")]
	public void Parse_EosBanner_EndsAtItsEndWord(string text, string command) =>
		Assert.Equal(["1 " + command, "5 hostname edge-1"], Configuration(ConfigBlockParser.Parse(text, "arista_eos")));

	[Theory]
	[InlineData("huawei", "header login information \"\nsysname other\n\"\nsysname edge-1", "header login information \"")]
	[InlineData("huawei_vrpv8", "header shell information %sysname other%\nsysname edge-1", "header shell information %")]
	public void Parse_VrpHeader_LeavesItsTextOutOfTheConfiguration(string deviceType, string text, string command)
	{
		List<string> rows = Configuration(ConfigBlockParser.Parse(text, deviceType));

		Assert.Equal(2, rows.Count);
		Assert.Equal("1 " + command, rows[0]);
		Assert.EndsWith(" sysname edge-1", rows[1], StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("vyos", "set system login banner pre-login 'keep out\nset service ssh\nbye'\nset system host-name edge-1", "set system login banner pre-login '")]
	[InlineData("vyos", "banner {\n    pre-login \"keep out\nservice {\nbye\"\n}\nset system host-name edge-1", "pre-login \"")]
	[InlineData("paloalto_panos", "set deviceconfig system login-banner \"keep out\nset service ssh\nbye\"\nset system host-name edge-1", "set deviceconfig system login-banner \"")]
	[InlineData("juniper", "message \"keep out\nset service ssh\nbye\";\nset system host-name edge-1", "message \"")]
	[InlineData("fortinet", "set buffer \"<html>\nset service ssh\n</html>\"\nset system host-name edge-1", "set buffer \"")]
	public void Parse_QuotedBannerOverSeveralLines_LeavesItsTextOutOfTheConfiguration(string deviceType, string text, string command)
	{
		List<string> rows = Configuration(ConfigBlockParser.Parse(text, deviceType));

		Assert.DoesNotContain(rows, static row => row.Contains("service", StringComparison.Ordinal) && !row.Contains("banner", StringComparison.Ordinal));
		Assert.Contains(rows, row => row.EndsWith(command, StringComparison.Ordinal));
		Assert.Contains(rows, static row => row.EndsWith("set system host-name edge-1", StringComparison.Ordinal));
	}

	[Theory]
	[InlineData("vyos", "set system login banner pre-login 'service password-encryption'", "set system login banner pre-login '")]
	[InlineData("juniper_junos", "message \"service password-encryption {\";", "message \"")]
	[InlineData("huawei", "header login information \"service password-encryption\"", "header login information \"")]
	public void Parse_QuotedBannerOnOneLine_KeepsOnlyItsCommand(string deviceType, string line, string command) =>
		Assert.Equal(["1 " + command, "2 sysname edge-1"], Configuration(ConfigBlockParser.Parse(line + "\nsysname edge-1", deviceType)));

	// A banner without a text shows nothing, and keeps its end beside its command so that a rule can tell it from one with a text.
	[Theory]
	[InlineData("cisco_ios", "banner login ^C^C", "banner login ^C^C")]
	[InlineData("cisco_ios", "banner login ^C   ^C", "banner login ^C^C")]
	[InlineData("cisco_xe", "banner login ^C\n^C", "banner login ^C^C")]
	[InlineData("cisco_nxos", "banner motd ##", "banner motd ##")]
	[InlineData("cisco_ios", "banner motd @\n\n   \n@", "banner motd @@")]
	[InlineData("arista_eos", "banner login\nEOF", "banner login EOF")]
	[InlineData("arista_eos", "banner motd\n\n   \nEOF", "banner motd EOF")]
	[InlineData("vyos", "pre-login \"\"", "pre-login \"\"")]
	[InlineData("vyos", "set system login banner pre-login ''", "set system login banner pre-login ''")]
	[InlineData("vyos", "pre-login \"\n   \n\"", "pre-login \"\"")]
	[InlineData("juniper_junos", "message \"\";", "message \"\"")]
	[InlineData("huawei", "header login information \"\"", "header login information \"\"")]
	public void Parse_EmptyBanner_KeepsItsWholeHeader(string deviceType, string banner, string command)
	{
		ArgumentNullException.ThrowIfNull(banner);
		int after = banner.Split('\n').Length + 1;

		Assert.Equal(
			["1 " + command, after.ToString(CultureInfo.InvariantCulture) + " sysname edge-1"],
			Configuration(ConfigBlockParser.Parse(banner + "\nsysname edge-1", deviceType)));
	}

	// These platforms print a banner as one command a line, or the type is not one whose banners are known.
	[Theory]
	[InlineData("cisco_asa")]
	[InlineData(null)]
	[InlineData("acme_os")]
	public void Parse_PlatformWithoutDelimitedBanners_KeepsEveryLine(string? deviceType) =>
		Assert.Equal(["1 banner motd Welcome", "2 hostname edge-1", "3 ^C"], Configuration(ConfigBlockParser.Parse("banner motd Welcome\nhostname edge-1\n^C", deviceType)));

	// The lines of a configuration that are not text of a banner or of a quoted value.
	private static List<string> Configuration(IReadOnlyList<ConfigBlockNode> nodes)
	{
		List<string> rows = [];
		Add(nodes, 0);
		return rows;

		void Add(IReadOnlyList<ConfigBlockNode> level, int depth)
		{
			foreach (ConfigBlockNode node in level.Where(static node => !node.IsIgnored))
			{
				rows.Add(node.LineNumber.ToString(CultureInfo.InvariantCulture) + " " + new string('.', depth * 2) + node.Text);
				Add(node.Children, depth + 1);
			}
		}
	}
}
