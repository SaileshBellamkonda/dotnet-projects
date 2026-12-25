// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

using GoldBull.NetTiller.Management.Archive;

namespace GoldBull.NetTiller.Management.Compliance;

/// <summary>
/// A literal that names a value redaction masks is refused: the engine never sees that value, so an absent rule about it would pass on every device. Every value
/// here is invented.
/// </summary>
public sealed partial class ComplianceRulePackLoaderTests
{
	[Theory]
	[InlineData("snmp-server community public RO", "public")]
	[InlineData("snmp-server community <any> RW", "")]
	[InlineData("tacacs-server key S3cretZq9", "S3cretZq9")]
	[InlineData("tacacs-server key 7 0822455D0A16", "0822455D0A16")]
	[InlineData("enable secret 5 $1$abcd$efghijklmnop", "efghijklmnop")]
	[InlineData("username <any> password 0 Secret1", "Secret1")]
	[InlineData("username <any> password <any>", "")]
	public void Load_LiteralWithAValueThatIsMasked_SaysToWriteTheMask(string literal, string value)
	{
		ArgumentNullException.ThrowIfNull(value);
		InvalidDataException exception = Refused(TestRulePacks.Pack(TestRulePacks.Rule("secrets", $$"""{ "kind": "present", "literal": "{{literal}}" }""")));

		Assert.Contains("secrets", exception.Message, StringComparison.Ordinal);
		Assert.Contains("check.literal", exception.Message, StringComparison.Ordinal);
		Assert.Contains("<redacted>", exception.Message, StringComparison.Ordinal);
		if (value.Length > 0)
		{
			Assert.DoesNotContain(value, exception.Message, StringComparison.Ordinal);
		}
	}

	// A literal that ends in the word for how a value is stored is the start of a line, not a line with that word as its value.
	[Theory]
	[InlineData("username <any> password 7")]
	[InlineData("username <any> secret 9")]
	[InlineData("enable secret 9 <redacted>")]
	[InlineData("snmp-server community <redacted> RO")]
	[InlineData("tacacs-server key 7")]
	[InlineData("service password-encryption")]
	// A port is a number: redaction reads a word in its place as the community.
	[InlineData("snmp-server host <any> udp-port <any> version 2c <redacted>")]
	[InlineData("no ip http server")]
	[InlineData("<redacted>")]
	public void Load_LiteralThatNamesNoMaskedValue_TakesThePack(string literal) =>
		_ = TestRulePacks.Load(TestRulePacks.Pack(TestRulePacks.Rule("plain", $$"""{ "kind": "absent", "literal": "{{literal}}" }""")));

	// Alone the line is not a secret; redaction masks it only inside its block, so the block is part of what is asked.
	[Theory]
	[InlineData("trap-target <any>", "community TrapZq9")]
	[InlineData("trap-target <any> {", "community TrapZq9")]
	[InlineData("snmp", "community TrapZq9")]
	[InlineData("config system snmp community", "set name TrapZq9")]
	public void Load_LiteralThatIsMaskedBelowItsParent_RefusesThePack(string parent, string literal)
	{
		string check = $$"""{ "kind": "section", "literal": "{{parent}}", "checks": [ { "kind": "absent", "literal": "{{literal}}" } ] }""";

		_ = TestRulePacks.Load(TestRulePacks.Pack(TestRulePacks.Rule("alone", $$"""{ "kind": "absent", "literal": "{{literal}}" }""")));
		InvalidDataException exception = Refused(TestRulePacks.Pack(TestRulePacks.Rule("below", check)));

		Assert.Contains("check.checks[0].literal", exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("TrapZq9", exception.Message, StringComparison.Ordinal);
	}

	// The parents of a line reach past the section that holds it, and past one that is matched by an expression.
	[Fact]
	public void Load_LiteralThatIsMaskedBelowAnOuterParent_RefusesThePack()
	{
		const string CHECK = """
			{ "kind": "section", "literal": "config system snmp community", "checks": [
				{ "kind": "section", "regex": "^edit ", "checks": [
					{ "kind": "ordered", "lines": [ { "literal": "set status enable" }, { "literal": "set name TrapZq9" } ] } ] } ] }
			""";

		InvalidDataException exception = Refused(TestRulePacks.Pack(TestRulePacks.Rule("below", CHECK)));

		Assert.Contains("check.checks[0].checks[0].lines[1].literal", exception.Message, StringComparison.Ordinal);
	}

	// The forms of a brace format that are tried below a parent must not refuse a line of a format without braces, where a secret may run to the end of the line.
	[Theory]
	[InlineData("line vty 0 4", "password 0")]
	[InlineData("line vty 0 4", "password 7")]
	[InlineData("crypto ikev2 keyring <any>", "pre-shared-key <redacted>")]
	[InlineData("radius server <any>", "key 7 <redacted>")]
	[InlineData("interface <any>", "no ip proxy-arp")]
	public void Load_LiteralThatNamesNoMaskedValue_TakesItBelowAParentToo(string parent, string literal)
	{
		string check = $$"""{ "kind": "section", "literal": "{{parent}}", "checks": [ { "kind": "absent", "literal": "{{literal}}" } ] }""";

		_ = TestRulePacks.Load(TestRulePacks.Pack(TestRulePacks.Rule("below", check)));
	}

	[Fact]
	public void Load_SectionParentThatNamesAMaskedValue_RefusesThePack()
	{
		const string CHECK = """{ "kind": "section", "literal": "snmp-server community public", "checks": [ { "kind": "present", "literal": "x" } ] }""";

		Assert.Contains("check.literal", Refused(TestRulePacks.Pack(TestRulePacks.Rule("parent", CHECK))).Message, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("""{ "deviceTypes": [ "acme_os" ] }""", true)]
	[InlineData("""{ "deviceTypes": [ "ACME_OS", "cisco_ios" ] }""", true)]
	[InlineData("{}", true)]
	[InlineData("""{ "deviceTypes": [ "cisco_ios" ] }""", false)]
	public void Load_PatternsThatTheHostNamedForAPlatform_AreAppliedToItsRules(string appliesTo, bool refused)
	{
		ConfigArchiveOptions archive = new();
		archive.UncoveredPlatforms["acme_os"] = [@"^\s*door-code (?<secret>\S+)", " "];
		string json = TestRulePacks.Pack(TestRulePacks.Rule("door", """{ "kind": "absent", "literal": "door-code 4471" }""", appliesTo));
		using MemoryStream stream = new(Encoding.UTF8.GetBytes(json));

		Exception? exception = Record.Exception(() => ComplianceRulePackLoader.Load(stream, archive));

		Assert.Equal(refused, exception is InvalidDataException);
		Assert.Equal(refused, exception is not null);
	}

	[Fact]
	public void LoadFile_PatternsThatTheHostNamed_AreApplied()
	{
		ConfigArchiveOptions archive = new();
		archive.UncoveredPlatforms["acme_os"] = ["^door-code "];
		File.WriteAllText(Path.Combine(_directory, "door.json"), TestRulePacks.Pack(TestRulePacks.Rule("door", """{ "kind": "absent", "literal": "door-code <redacted>" }""")));

		// The host pattern has no group, so the whole line is the mask and the engine never sees its first word either.
		_ = Assert.Throws<InvalidDataException>(() => ComplianceRulePackLoader.LoadFile(_directory, "door.json", archive));
		_ = ComplianceRulePackLoader.LoadFile(_directory, "door.json");
	}

	// The engines, the filters of a scan and a hand written inventory have to spell these the same way.
	[Fact]
	public void AppliesTo_ReadsTheAttributesRoleSiteAndTags()
	{
		Assert.Equal("role", ComplianceAppliesTo.ROLE_ATTRIBUTE);
		Assert.Equal("site", ComplianceAppliesTo.SITE_ATTRIBUTE);
		Assert.Equal("tags", ComplianceAppliesTo.TAGS_ATTRIBUTE);
	}

	[Theory]
	[InlineData("{}", true)]
	[InlineData("""{ "deviceTypes": [ "CISCO_IOS" ] }""", true)]
	[InlineData("""{ "deviceTypes": [ "arista_eos" ] }""", false)]
	[InlineData("""{ "roles": [ "core", "EDGE" ] }""", true)]
	[InlineData("""{ "roles": [ "core" ] }""", false)]
	[InlineData("""{ "sites": [ "lab" ] }""", true)]
	[InlineData("""{ "sites": [ "dc1" ] }""", false)]
	[InlineData("""{ "tags": [ "BACKUP" ] }""", true)]
	[InlineData("""{ "tags": [ "wa" ] }""", false)]
	[InlineData("""{ "roles": [ "edge" ], "sites": [ "dc1" ] }""", false)]
	[InlineData("""{ "excludedDevices": [ "cmdb-100" ] }""", false)]
	[InlineData("""{ "excludedDevices": [ "cmdb-200" ] }""", true)]
	public void AppliesTo_SelectsADevice_ByEveryFilterThatIsSet(string appliesTo, bool selected)
	{
		ComplianceRulePack pack = TestRulePacks.Load(TestRulePacks.Pack(TestRulePacks.Rule("rule", PRESENT, appliesTo)));
		Dictionary<string, string> attributes = new(StringComparer.Ordinal) { ["role"] = "edge", ["site"] = "Lab", ["tags"] = "wan, Backup ,," };

		Assert.Equal(selected, pack.Rules[0].AppliesTo.Selects("cisco_ios", "cmdb-100", attributes));
	}

	// A key in another case is another key, and a device without an attribute is not selected by a filter on it.
	[Theory]
	[InlineData("""{ "roles": [ "edge" ] }""")]
	[InlineData("""{ "sites": [ "lab" ] }""")]
	[InlineData("""{ "tags": [ "wan" ] }""")]
	public void AppliesTo_AttributeUnderAnotherSpelling_DoesNotSelect(string appliesTo)
	{
		ComplianceRulePack pack = TestRulePacks.Load(TestRulePacks.Pack(TestRulePacks.Rule("rule", PRESENT, appliesTo)));
		Dictionary<string, string> attributes = new(StringComparer.Ordinal) { ["Role"] = "edge", ["SITE"] = "lab", ["Tags"] = "wan" };

		Assert.False(pack.Rules[0].AppliesTo.Selects("cisco_ios", "cmdb-100", attributes));
	}
}
