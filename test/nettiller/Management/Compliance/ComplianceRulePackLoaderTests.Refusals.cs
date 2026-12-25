// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.NetTiller.Management.Compliance;

/// <summary>
/// One case for each way a pack is refused. A pack that is half understood would report a device as compliant with rules that were never run, so nothing is skipped
/// and nothing is guessed. A message names the rule and the member and quotes nothing else.
/// </summary>
public sealed partial class ComplianceRulePackLoaderTests
{
	private const string HEAD = """{ "id": "branch", "version": "1.0", "rules": [ """;

	[Theory]
	[InlineData("")]
	[InlineData("   ")]
	[InlineData("[]")]
	[InlineData("null")]
	[InlineData("\"Zq9Mark\"")]
	[InlineData("{ \"id\": \"Zq9Mark\"")]
	[InlineData("""{ "id": "branch", "version": "1.0", "rules": [] , }""")]
	[InlineData("""{ /* Zq9Mark */ "id": "branch", "version": "1.0", "rules": [] }""")]
	[InlineData("""{ "id": "branch", "id": "Zq9Mark", "version": "1.0", "rules": [] }""")]
	[InlineData("""{ "Id": "branch", "version": "1.0", "rules": [] }""")]
	[InlineData("""{ "id": "\ud800", "version": "1.0", "rules": [] }""")]
	[InlineData("""{ "version": "1.0", "rules": [] }""")]
	[InlineData("""{ "id": "branch", "rules": [] }""")]
	[InlineData("""{ "id": "branch", "version": "1.0" }""")]
	[InlineData("""{ "id": "branch", "version": "1.0", "rules": [] }""")]
	[InlineData("""{ "id": "branch", "version": "1.0", "rules": {} }""")]
	[InlineData("""{ "id": "Zq9Mark and spaces", "version": "1.0", "rules": [] }""")]
	[InlineData("""{ "id": "branch", "version": "Zq9Mark\n", "rules": [] }""")]
	[InlineData("""{ "id": "branch", "version": "1.0", "rules": [ null ] }""")]
	[InlineData("""{ "id": "branch", "version": "1.0", "rules": [ "Zq9Mark" ] }""")]
	public void Load_NotAPack_RefusesItWithoutQuotingIt(string json)
	{
		InvalidDataException exception = Refused(json);

		Assert.DoesNotContain("Zq9Mark", exception.Message, StringComparison.Ordinal);
		Assert.Null(exception.InnerException);
	}

	[Theory]
	[InlineData(""" "title": "A", "severity": "low", "check": { "kind": "present", "literal": "x" } """, "rule 1")]
	[InlineData(""" "id": "Zq9Mark and spaces", "title": "A", "severity": "low", "check": { "kind": "present", "literal": "x" } """, "rule 1")]
	[InlineData(""" "id": "a1", "severity": "low", "check": { "kind": "present", "literal": "x" } """, "title")]
	[InlineData(""" "id": "a1", "title": " ", "severity": "low", "check": { "kind": "present", "literal": "x" } """, "title")]
	[InlineData(""" "id": "a1", "title": "A", "check": { "kind": "present", "literal": "x" } """, "severity")]
	[InlineData(""" "id": "a1", "title": "A", "severity": "Zq9Mark", "check": { "kind": "present", "literal": "x" } """, "severity")]
	[InlineData(""" "id": "a1", "title": "A", "severity": "High", "check": { "kind": "present", "literal": "x" } """, "severity")]
	[InlineData(""" "id": "a1", "title": "A", "severity": 2, "check": { "kind": "present", "literal": "x" } """, "severity")]
	[InlineData(""" "id": "a1", "title": "A", "severity": "low" """, "check")]
	[InlineData(""" "id": "a1", "title": "A", "severity": "low", "check": "Zq9Mark" """, "check")]
	[InlineData(""" "id": "a1", "title": "A", "severity": "low", "check": { "literal": "x" } """, "check.kind")]
	[InlineData(""" "id": "a1", "title": "A", "severity": "low", "check": { "kind": "Zq9Mark", "literal": "x" } """, "check.kind")]
	[InlineData(""" "id": "a1", "title": "A", "severity": "low", "check": { "kind": "present" } """, "check")]
	[InlineData(""" "id": "a1", "title": "A", "severity": "low", "check": { "kind": "present", "literal": "x", "regex": "x" } """, "check")]
	[InlineData(""" "id": "a1", "title": "A", "severity": "low", "check": { "kind": "present", "literal": "" } """, "check.literal")]
	[InlineData(""" "id": "a1", "title": "A", "severity": "low", "check": { "kind": "present", "literal": "  Zq9Mark" } """, "check.literal")]
	[InlineData(""" "id": "a1", "title": "A", "severity": "low", "check": { "kind": "present", "literal": "Zq9Mark\nmore" } """, "check.literal")]
	[InlineData(""" "id": "a1", "title": "A", "severity": "low", "check": { "kind": "present", "regex": " " } """, "check.regex")]
	[InlineData(""" "id": "a1", "title": "A", "severity": "low", "check": { "kind": "present", "regex": "Zq9Mark(" } """, "check.regex")]
	[InlineData(""" "id": "a1", "title": "A", "severity": "low", "check": { "kind": "present", "regex": "(?=Zq9Mark)x" } """, "check.regex")]
	[InlineData(""" "id": "a1", "title": "A", "severity": "low", "check": { "kind": "present", "literal": "x", "checks": [] } """, "check.checks")]
	[InlineData(""" "id": "a1", "title": "A", "severity": "low", "check": { "kind": "absent", "literal": "x", "lines": [] } """, "check.lines")]
	[InlineData(""" "id": "a1", "title": "A", "severity": "low", "check": { "kind": "present", "literal": "x", "requireSection": false } """, "check.requireSection")]
	[InlineData(""" "id": "a1", "title": "A", "severity": "low", "check": { "kind": "section", "literal": "x" } """, "check.checks")]
	[InlineData(""" "id": "a1", "title": "A", "severity": "low", "check": { "kind": "section", "literal": "x", "checks": [] } """, "check.checks")]
	[InlineData(""" "id": "a1", "title": "A", "severity": "low", "check": { "kind": "section", "literal": "x", "checks": [ null ] } """, "check.checks[0]")]
	[InlineData(""" "id": "a1", "title": "A", "severity": "low", "check": { "kind": "section", "literal": "x", "checks": [ { "kind": "present" } ] } """, "check.checks[0]")]
	[InlineData(""" "id": "a1", "title": "A", "severity": "low", "check": { "kind": "ordered" } """, "check.lines")]
	[InlineData(""" "id": "a1", "title": "A", "severity": "low", "check": { "kind": "ordered", "lines": [] } """, "check.lines")]
	[InlineData(""" "id": "a1", "title": "A", "severity": "low", "check": { "kind": "ordered", "literal": "x", "lines": [ { "literal": "x" } ] } """, "check")]
	[InlineData(""" "id": "a1", "title": "A", "severity": "low", "check": { "kind": "ordered", "lines": [ null ] } """, "check.lines[0]")]
	[InlineData(""" "id": "a1", "title": "A", "severity": "low", "check": { "kind": "ordered", "lines": [ { "literal": "x" }, {} ] } """, "check.lines[1]")]
	[InlineData(""" "id": "a1", "title": "A", "severity": "low", "appliesTo": { "tags": [ "" ] }, "check": { "kind": "present", "literal": "x" } """, "appliesTo.tags")]
	[InlineData(""" "id": "a1", "title": "A", "severity": "low", "appliesTo": { "deviceTypes": [ null ] }, "check": { "kind": "present", "literal": "x" } """, "appliesTo.deviceTypes")]
	[InlineData(""" "id": "a1", "title": "A", "severity": "low", "check": { "kind": "present", "literal": "x" }, "references": [ " " ] """, "references")]
	[InlineData(""" "id": "a1", "title": "A", "severity": "low", "check": { "kind": "absent", "lines": [] } """, "check.lines")]
	[InlineData(""" "id": "a1", "title": "A", "severity": "low", "check": { "kind": "absent", "regex": "x", "lines": [ { "literal": "x" } ] } """, "check.lines")]
	[InlineData(""" "id": "a1", "title": "A", "severity": "low", "check": { "kind": "absent", "lines": [ { "literal": "x" }, null ] } """, "check.lines[1]")]
	[InlineData(""" "id": "a1", "title": "A", "severity": "low", "check": { "kind": "absent", "lines": [ { "regex": "(?=Zq9Mark)x" } ] } """, "check.lines[0].regex")]
	[InlineData(""" "id": "a1", "title": "A", "severity": "low", "check": { "kind": "present", "lines": [ { "literal": "x" } ] } """, "check.lines")]
	[InlineData(""" "id": "a1", "title": "A", "severity": "low", "check": { "kind": "section", "literal": "x", "lines": [ { "literal": "x" } ], "checks": [ { "kind": "present", "literal": "x" } ] } """, "check.lines")]
	[InlineData(""" "id": "a1", "title": "A", "severity": "low", "check": { "kind": "present", "literal": "x", "when": { "literal": "y" } } """, "check.when")]
	[InlineData(""" "id": "a1", "title": "A", "severity": "low", "check": { "kind": "section", "literal": "x", "when": {}, "checks": [ { "kind": "present", "literal": "x" } ] } """, "check.when")]
	[InlineData(""" "id": "a1", "title": "A", "severity": "low", "check": { "kind": "section", "literal": "x", "when": { "literal": "y", "regex": "Zq9Mark" }, "checks": [ { "kind": "present", "literal": "x" } ] } """, "check.when")]
	[InlineData(""" "id": "a1", "title": "A", "severity": "low", "check": { "kind": "section", "literal": "x", "when": { "literal": "!Zq9Mark" }, "checks": [ { "kind": "present", "literal": "x" } ] } """, "check.when.literal")]
	[InlineData(""" "id": "a1", "title": "A", "severity": "low", "check": { "kind": "section", "literal": "x", "when": { "regex": "(?=Zq9Mark)x" }, "checks": [ { "kind": "present", "literal": "x" } ] } """, "check.when.regex")]
	[InlineData(""" "id": "a1", "title": "A", "severity": "low", "check": { "kind": "absent", "lines": [ { "literal": "snmp-server community Zq9Mark" } ] } """, "check.lines[0].literal")]
	[InlineData(""" "id": "a1", "title": "A", "severity": "low", "check": { "kind": "section", "literal": "x", "when": { "literal": "snmp-server community Zq9Mark" }, "checks": [ { "kind": "present", "literal": "x" } ] } """, "check.when.literal")]
	public void Load_BadRule_NamesTheRuleAndTheMember(string members, string named)
	{
		InvalidDataException exception = Refused(HEAD + "{" + members + "} ] }");

		Assert.Contains(named, exception.Message, StringComparison.OrdinalIgnoreCase);
		Assert.DoesNotContain("Zq9Mark", exception.Message, StringComparison.Ordinal);
		Assert.Null(exception.InnerException);
	}

	// No check reads a comment, so an absent rule with such a literal would pass on every configuration. Every place that takes a literal refuses it.
	[Theory]
	[InlineData("""{ "kind": "absent", "literal": "!Zq9Mark" }""", "check.literal")]
	[InlineData("""{ "kind": "present", "literal": "#Zq9Mark" }""", "check.literal")]
	[InlineData("""{ "kind": "absent", "literal": "/* Zq9Mark */" }""", "check.literal")]
	[InlineData("""{ "kind": "section", "literal": "! Zq9Mark", "checks": [ { "kind": "present", "literal": "x" } ] }""", "check.literal")]
	[InlineData("""{ "kind": "section", "literal": "x", "checks": [ { "kind": "absent", "literal": "## Zq9Mark" } ] }""", "check.checks[0].literal")]
	[InlineData("""{ "kind": "ordered", "lines": [ { "literal": "x" }, { "literal": "/*Zq9Mark" } ] }""", "check.lines[1].literal")]
	public void Load_ALiteralThatStartsAComment_IsRefused(string check, string member)
	{
		InvalidDataException exception = Refused(TestRulePacks.Pack(TestRulePacks.Rule("encryption", check)));

		Assert.Contains("encryption", exception.Message, StringComparison.Ordinal);
		Assert.Contains(member, exception.Message, StringComparison.Ordinal);
		Assert.Contains("comment", exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("Zq9Mark", exception.Message, StringComparison.Ordinal);
	}

	// Inside a line these characters are text like any other, and a slash alone starts no comment.
	[Theory]
	[InlineData("description uplink #2")]
	[InlineData("banner motd !")]
	[InlineData("/bin/sh")]
	public void Load_ALiteralThatOnlyHoldsACommentCharacter_IsTaken(string literal) =>
		_ = TestRulePacks.Load(TestRulePacks.Pack(TestRulePacks.Rule("encryption", $$"""{ "kind": "absent", "literal": "{{literal}}" }""")));

	[Theory]
	[InlineData(""" "Zq9Mark": 1 """, "{}", "")]
	[InlineData("", """{ "Zq9Mark": [] }""", "")]
	[InlineData("", "{}", """, "Zq9Mark": 1 """)]
	public void Load_UnknownMemberOfARule_NamesTheRule(string ruleMember, string appliesTo, string checkMember)
	{
		ArgumentNullException.ThrowIfNull(ruleMember);
		string extra = ruleMember.Length == 0 ? string.Empty : ruleMember + ",";
		string rule = $$"""{ {{extra}} "id": "encryption", "title": "A", "severity": "low", "appliesTo": {{appliesTo}}, "check": { "kind": "present", "literal": "x" {{checkMember}} } }""";

		InvalidDataException exception = Refused(TestRulePacks.Pack(rule));

		Assert.Contains("encryption", exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("Zq9Mark", exception.Message, StringComparison.Ordinal);
		Assert.Null(exception.InnerException);
	}

	[Fact]
	public void Load_RuleIdsThatDifferInCaseOnly_RefusesThePack() =>
		Assert.Contains("Encryption", Refused(TestRulePacks.Pack(TestRulePacks.Rule("encryption", PRESENT), TestRulePacks.Rule("Encryption", PRESENT))).Message, StringComparison.Ordinal);

	[Fact]
	public void Load_SectionsNestedToTheLimit_AreTaken_AndOneDeeperIsRefused()
	{
		static string Nested(int depth) =>
			depth == 0 ? PRESENT : $$"""{ "kind": "section", "literal": "block", "checks": [ {{Nested(depth - 1)}} ] }""";

		_ = TestRulePacks.Load(TestRulePacks.Pack(TestRulePacks.Rule("deep", Nested(ComplianceRulePackLoader.MAX_SECTION_DEPTH))));

		Assert.Contains("deep", Refused(TestRulePacks.Pack(TestRulePacks.Rule("deep", Nested(ComplianceRulePackLoader.MAX_SECTION_DEPTH + 1)))).Message, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("literal")]
	[InlineData("regex")]
	public void Load_PatternOverTheLengthLimit_RefusesThePack(string member)
	{
		string Check(int length) => $$"""{ "kind": "present", "{{member}}": "{{new string('a', length)}}" }""";

		_ = TestRulePacks.Load(TestRulePacks.Pack(TestRulePacks.Rule("long", Check(ComplianceRulePackLoader.MAX_PATTERN_CHARS))));

		Assert.Contains("long", Refused(TestRulePacks.Pack(TestRulePacks.Rule("long", Check(ComplianceRulePackLoader.MAX_PATTERN_CHARS + 1)))).Message, StringComparison.Ordinal);
	}

	[Fact]
	public void Load_MoreRulesThanTheLimit_RefusesThePack()
	{
		string[] rules = [.. Enumerable.Range(0, ComplianceRulePackLoader.MAX_RULES + 1).Select(static index => TestRulePacks.Rule($"r{index}", PRESENT))];

		_ = TestRulePacks.Load(TestRulePacks.Pack(rules[..ComplianceRulePackLoader.MAX_RULES]));

		_ = Refused(TestRulePacks.Pack(rules));
	}

	// The rules are few, but each holds many lines: the work of a scan grows with the patterns, not with the rules.
	[Fact]
	public void Load_MorePatternsThanTheLimit_RefusesThePack()
	{
		string lines = string.Join(",", Enumerable.Repeat("""{ "literal": "x" }""", ComplianceRulePackLoader.MAX_PATTERNS + 1));

		_ = Refused(TestRulePacks.Pack(TestRulePacks.Rule("many", $$"""{ "kind": "ordered", "lines": [ {{lines}} ] }""")));
	}

	[Fact]
	public void Load_PackOverTheSizeLimit_RefusesIt()
	{
		string json = TestRulePacks.Pack(TestRulePacks.Rule("encryption", PRESENT));
		string atTheLimit = json + new string(' ', ComplianceRulePackLoader.MAX_PACK_BYTES - json.Length);

		_ = TestRulePacks.Load(atTheLimit);

		_ = Refused(atTheLimit + " ");
	}

	// A stream need not have a length, and one that never ends must not be read to its end.
	[Fact]
	public void Load_StreamThatNeverEnds_IsRefused()
	{
		using EndlessStream stream = new();

		_ = Assert.Throws<InvalidDataException>(() => ComplianceRulePackLoader.Load(stream));

		Assert.InRange(stream.BytesGiven, 1, ComplianceRulePackLoader.MAX_PACK_BYTES + 1L);
	}

	[Fact]
	public void Load_BytesThatAreNotUtf8_RefusesThem()
	{
		using MemoryStream stream = new([.. "{ \"id\": \""u8, 0xC3, 0x28, .. "\" }"u8]);

		_ = Assert.Throws<InvalidDataException>(() => ComplianceRulePackLoader.Load(stream));
	}

	[Fact]
	public void Load_ByteOrderMark_IsAllowed_AndIsPartOfTheSha256()
	{
		byte[] bytes = [.. Encoding.UTF8.Preamble, .. Encoding.UTF8.GetBytes(TestRulePacks.Pack(TestRulePacks.Rule("encryption", PRESENT)))];
		using MemoryStream stream = new(bytes);

		ComplianceRulePack pack = ComplianceRulePackLoader.Load(stream);

		Assert.Equal(Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(bytes)), pack.Sha256);
	}

	[Fact]
	public void Load_NullStream_Throws() => Assert.Throws<ArgumentNullException>(() => ComplianceRulePackLoader.Load(null!));

	[Fact]
	public void LoadFile_FileOverTheSizeLimit_IsRefused()
	{
		File.WriteAllText(Path.Combine(_directory, "big.json"), new string(' ', ComplianceRulePackLoader.MAX_PACK_BYTES + 1));

		_ = Assert.Throws<InvalidDataException>(() => ComplianceRulePackLoader.LoadFile(_directory, "big.json"));
	}

	[Theory]
	[InlineData("missing-zq9.json")]
	[InlineData("folder-zq9.json")]
	[InlineData("zq9\0.json")]
	public void LoadFile_NoSuchFile_IsRefusedWithFixedText(string fileName)
	{
		_ = Directory.CreateDirectory(Path.Combine(_directory, "folder-zq9.json"));

		AssertUnavailable(_directory, fileName);
	}

	[Fact]
	public void LoadFile_RootedFileName_IsRefused_EvenBelowTheRoot()
	{
		string file = Path.Combine(_directory, "branch.json");
		File.WriteAllText(file, TestRulePacks.Pack(TestRulePacks.Rule("encryption", PRESENT)));

		AssertUnavailable(_directory, file);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void LoadFile_LinkThatLeavesTheRoot_IsRefused(bool linkIsADirectory)
	{
		string root = Directory.CreateDirectory(Path.Combine(_directory, "rules")).FullName;
		string outside = Directory.CreateDirectory(Path.Combine(_directory, "elsewhere")).FullName;
		File.WriteAllText(Path.Combine(outside, "branch.json"), TestRulePacks.Pack(TestRulePacks.Rule("encryption", PRESENT)));
		string link = Path.Combine(root, linkIsADirectory ? "linked" : "branch.json");
		try
		{
			_ = linkIsADirectory ? Directory.CreateSymbolicLink(link, outside) : File.CreateSymbolicLink(link, Path.Combine(outside, "branch.json"));
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			Assert.Skip("This host does not let the test create a symbolic link.");
		}

		AssertUnavailable(root, linkIsADirectory ? Path.Combine("linked", "branch.json") : "branch.json");
	}

	[Theory]
	[InlineData("relative", "branch.json")]
	[InlineData(" ", "branch.json")]
	[InlineData(null, "branch.json")]
	public void LoadFile_BadRoot_Throws(string? root, string fileName) =>
		Assert.ThrowsAny<ArgumentException>(() => ComplianceRulePackLoader.LoadFile(root!, fileName));

	[Fact]
	public void LoadFile_BlankFileName_Throws() => Assert.ThrowsAny<ArgumentException>(() => ComplianceRulePackLoader.LoadFile(_directory, " "));

	private static InvalidDataException Refused(string json) => Assert.Throws<InvalidDataException>(() => TestRulePacks.Load(json));

	private static void AssertUnavailable(string root, string fileName)
	{
		IOException exception = Assert.Throws<IOException>(() => ComplianceRulePackLoader.LoadFile(root, fileName));

		Assert.DoesNotContain("zq9", exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(root, exception.Message, StringComparison.Ordinal);
		Assert.Null(exception.InnerException);
	}

	/// <summary>A stream of spaces with no length and no end.</summary>
	private sealed class EndlessStream : Stream
	{
		public long BytesGiven { get; private set; }

		public override bool CanRead => true;

		public override bool CanSeek => false;

		public override bool CanWrite => false;

		public override long Length => throw new NotSupportedException();

		public override long Position
		{
			get => throw new NotSupportedException();
			set => throw new NotSupportedException();
		}

		public override int Read(byte[] buffer, int offset, int count)
		{
			buffer.AsSpan(offset, count).Fill((byte)' ');
			BytesGiven += count;
			return count;
		}

		public override void Flush()
		{
		}

		public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

		public override void SetLength(long value) => throw new NotSupportedException();

		public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
	}
}
