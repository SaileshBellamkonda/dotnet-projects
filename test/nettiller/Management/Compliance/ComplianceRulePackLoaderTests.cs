// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;
using System.Text;

namespace GoldBull.NetTiller.Management.Compliance;

[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class ComplianceRulePackLoaderTests : IDisposable
{
	private const string PRESENT = """{ "kind": "present", "literal": "service password-encryption" }""";

	private readonly string _directory = Directory.CreateTempSubdirectory("nettiller-compliance-").FullName;

	public void Dispose() => Directory.Delete(_directory, recursive: true);

	[Fact]
	public void Load_ValidPack_ReadsEveryMember()
	{
		// Arrange
		const string JSON = """
			{
				"id": "branch",
				"version": "1.2",
				"rules": [
					{
						"id": "interfaces",
						"title": "No proxy ARP on an uplink",
						"severity": "medium",
						"appliesTo": { "deviceTypes": [ "cisco_ios" ], "roles": [ "edge" ], "sites": [ "lab" ], "tags": [ "wan" ], "excludedDevices": [ "cmdb-9" ] },
						"check": {
							"kind": "section",
							"regex": "^interface ",
							"requireSection": true,
							"checks": [ { "kind": "present", "literal": "no ip proxy-arp" } ]
						},
						"remediation": "Turn proxy ARP off.",
						"references": [ "Site standard 4" ]
					},
					{
						"id": "order",
						"title": "Deny comes last",
						"severity": "critical",
						"appliesTo": {},
						"check": { "kind": "ordered", "lines": [ { "literal": "permit tcp" }, { "regex": "^deny ip any any" } ] }
					}
				]
			}
			""";

		// Act
		ComplianceRulePack pack = TestRulePacks.Load(JSON);

		// Assert
		Assert.Equal(("branch", "1.2"), (pack.Id, pack.Version));
		Assert.Equal(2, pack.Rules.Count);

		ComplianceRule section = pack.Rules[0];
		Assert.Equal(("interfaces", "No proxy ARP on an uplink", ComplianceSeverity.Medium), (section.Id, section.Title, section.Severity));
		Assert.Equal(["cisco_ios"], section.AppliesTo.DeviceTypes);
		Assert.Equal(["edge"], section.AppliesTo.Roles);
		Assert.Equal(["lab"], section.AppliesTo.Sites);
		Assert.Equal(["wan"], section.AppliesTo.Tags);
		Assert.Equal(["cmdb-9"], section.AppliesTo.ExcludedDevices);
		Assert.Equal((ComplianceCheckKind.Section, "^interface ", true), (section.Check.Kind, section.Check.Regex, section.Check.RequireSection));
		Assert.Equal("no ip proxy-arp", Assert.Single(section.Check.Checks).Literal);
		Assert.Equal("Turn proxy ARP off.", section.Remediation);
		Assert.Equal(["Site standard 4"], section.References);

		ComplianceRule ordered = pack.Rules[1];
		Assert.Equal((ComplianceCheckKind.Ordered, ComplianceSeverity.Critical), (ordered.Check.Kind, ordered.Severity));
		Assert.Equal(["permit tcp", null], ordered.Check.Lines.Select(static line => line.Literal));
		Assert.Equal([null, "^deny ip any any"], ordered.Check.Lines.Select(static line => line.Regex));
		Assert.Null(ordered.Remediation);
		Assert.Empty(ordered.References);
	}

	[Fact]
	public void Load_ValidPack_RecordsTheSha256OfItsBytes()
	{
		// Arrange
		string json = TestRulePacks.Pack(TestRulePacks.Rule("encryption", PRESENT));

		// Act
		ComplianceRulePack pack = TestRulePacks.Load(json);

		// Assert
		Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(json))), pack.Sha256);
	}

	[Theory]
	[InlineData("""{ "id": "branch", "version": "1.0", "rules": [], "author": "someone" }""")]
	[InlineData("""{ "id": "branch", "version": "1.0", "rules": [ { "id": "a", "title": "A", "severity": "low", "appliesTo": {}, "check": { "kind": "present", "literal": "x" }, "command": "reload" } ] }""")]
	public void Load_UnknownMember_RefusesThePack(string json) => Assert.Throws<InvalidDataException>(() => TestRulePacks.Load(json));

	[Fact]
	public void Load_DuplicateRuleId_RefusesThePack()
	{
		// Arrange
		string json = TestRulePacks.Pack(TestRulePacks.Rule("encryption", PRESENT), TestRulePacks.Rule("encryption", PRESENT));

		// Act
		InvalidDataException exception = Assert.Throws<InvalidDataException>(() => TestRulePacks.Load(json));

		// Assert
		Assert.Contains("encryption", exception.Message, StringComparison.Ordinal);
	}

	// The linear engine runs no back reference, so the pack is refused when it is loaded and not when a device is checked.
	[Fact]
	public void Load_PatternTheLinearEngineCannotRun_RefusesThePack()
	{
		// Arrange
		string json = TestRulePacks.Pack(TestRulePacks.Rule("twice", """{ "kind": "absent", "regex": "^(\\w+) \\1$" }"""));

		// Act
		InvalidDataException exception = Assert.Throws<InvalidDataException>(() => TestRulePacks.Load(json));

		// Assert
		Assert.Contains("twice", exception.Message, StringComparison.Ordinal);
	}

	// The engine only ever sees redacted text, so a rule that names such a value could not be decided and would pass by absence.
	[Theory]
	[InlineData("snmp-server community public", "public")]
	[InlineData("username admin password 0 Secret1", "Secret1")]
	public void Load_LiteralThatNamesAMaskedValue_RefusesThePackWithoutQuotingIt(string literal, string value)
	{
		// Arrange
		string json = TestRulePacks.Pack(TestRulePacks.Rule("secret", $$"""{ "kind": "absent", "literal": "{{literal}}" }"""));

		// Act
		InvalidDataException exception = Assert.Throws<InvalidDataException>(() => TestRulePacks.Load(json));

		// Assert
		Assert.Contains("secret", exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(value, exception.Message, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("snmp-server community <redacted> RW")]
	[InlineData("username <any> password 0")]
	public void Load_LiteralThatWritesTheMask_TakesThePack(string literal)
	{
		// Arrange
		string json = TestRulePacks.Pack(TestRulePacks.Rule("masked", $$"""{ "kind": "absent", "literal": "{{literal}}" }"""));

		// Act
		ComplianceRulePack pack = TestRulePacks.Load(json);

		// Assert
		Assert.Equal(literal, Assert.Single(pack.Rules).Check.Literal);
	}

	[Fact]
	public void LoadFile_FileBelowTheRoot_ReadsThePack()
	{
		// Arrange
		File.WriteAllText(Path.Combine(_directory, "branch.json"), TestRulePacks.Pack(TestRulePacks.Rule("encryption", PRESENT)));

		// Act
		ComplianceRulePack pack = ComplianceRulePackLoader.LoadFile(_directory, "branch.json");

		// Assert
		Assert.Equal("encryption", Assert.Single(pack.Rules).Id);
	}

	[Fact]
	public void LoadFile_FileOutsideTheRoot_IsRefused()
	{
		// Arrange
		string root = Directory.CreateDirectory(Path.Combine(_directory, "rules")).FullName;
		File.WriteAllText(Path.Combine(_directory, "outside.json"), TestRulePacks.Pack(TestRulePacks.Rule("encryption", PRESENT)));

		// Act and Assert
		_ = Assert.ThrowsAny<IOException>(() => ComplianceRulePackLoader.LoadFile(root, Path.Combine("..", "outside.json")));
	}
}
