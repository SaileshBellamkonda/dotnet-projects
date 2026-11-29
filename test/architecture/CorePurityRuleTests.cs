// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// Tests of the core purity rule: the scan of the real <c>src/nettiller/Core</c> tree against the shrink-only allow-list and the
/// folder, package and grant budgets, and probes that prove each check fails on a seeded violation and stays quiet on the
/// allowed shapes.
/// </summary>
/// <remarks>
/// <para>
/// The repository tests judge the tracked tree, as every source-scan rule does. The probes feed synthetic files and synthetic
/// budgets to the same pure functions, so a check that stopped matching turns the suite red. Set the variable named by
/// <see cref="CorePurityRules.REPORT_VARIABLE"/> to a file path and run the report test to write the allow-list entries that
/// the current tree would need (see <see cref="CorePurityRules.RenderReport"/>).
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public class CorePurityRuleTests
{
	/// <summary>
	/// The folder that the synthetic files claim to live in.
	/// </summary>
	private const string CORE = "src/nettiller/Core/";

	/// <summary>
	/// The fewest C# files that the scan of the real tree may find; the empty-root check covers emptiness, this floor only
	/// catches a scan that lost most of the folder.
	/// </summary>
	private const int MIN_CORE_FILES = 10;

	/// <summary>
	/// The name of the check that the findings of the protocol-word probe carry.
	/// </summary>
	private const string PROTOCOL_CHECK = CorePurityRules.RULE + " protocol";

	/// <summary>
	/// The start of the remover label of an entry for a vendor file that moves into the driver project of its vendor; only such
	/// an entry may hold a protocol word.
	/// </summary>
	private const string VENDOR_PROJECT_PREFIX = "NetTiller.Drivers.";

	/// <summary>
	/// The parsed C# files below the scan root, parsed once and shared by every repository test.
	/// </summary>
	private static readonly Lazy<IReadOnlyList<CSharpSourceFile>> _coreSources = new(static () => LoadCoreSources(ProjectReferenceGraph.Instance.RepositoryRoot));

	/// <summary>
	/// Verifies that the real core sources hold no vendor or protocol word beyond the allow-list, and that no entry is left
	/// over.
	/// </summary>
	[Fact]
	public void CoreSources_ShouldHoldNoVocabularyBeyondTheAllowList()
	{
		// Arrange
		IReadOnlyList<CSharpSourceFile> sources = _coreSources.Value;

		// Act
		List<SourceViolation> violations =
		[
			.. CorePurityRules.FindEmptyScanRoot([.. sources.Select(static source => source.RelativePath)]),
			.. CorePurityRules.Scan(sources, CorePurityAllowList.Entries),
		];

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Vendor or protocol names in the device core", [.. violations.Select(static violation => violation.ToString())]));
	}

	/// <summary>
	/// Verifies that the allow-list has an entry for exactly the two files that keep vendor words for good, the built-in redaction rows and the redactor, so that a further entry fails even when it matches the words of its file,
	/// and a dropped one fails as well. The counts are not asserted here: <see cref="CoreSources_ShouldHoldNoVocabularyBeyondTheAllowList"/> holds each of them to its file.
	/// </summary>
	[Fact]
	public void AllowListEntries_ShouldCoverExactlyTheTwoPermanentFiles()
	{
		// Arrange
		string[] permanent =
		[
			"src/nettiller/Core/Configuration/BuiltInRedactionRules.cs",
			"src/nettiller/Core/Configuration/ConfigRedactor.cs",
		];

		// Act
		string[] listed = [.. CorePurityAllowList.Entries.Select(static entry => entry.Path).Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(permanent, listed);
	}

	/// <summary>
	/// Verifies that the real core sources name no protocol anywhere except in a vendor file whose entry is labelled with the
	/// driver project that takes it, so that a protocol word cannot sit in a file that no vendor label covers; the excused ones
	/// are pinned by <see cref="CoreSources_ShouldHoldExactlyTheRecordedProtocolHitsInTheVendorFiles"/>.
	/// </summary>
	[Fact]
	public void CoreSources_ShouldNameNoProtocolOutsideTheVendorFilesThatMove()
	{
		// Arrange
		IReadOnlyList<CSharpSourceFile> sources = _coreSources.Value;

		// Act
		List<SourceViolation> violations = FindProtocolWordsOutsideVendorFiles(sources, CorePurityAllowList.Entries);

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Protocol names in the device core", [.. violations.Select(static violation => violation.ToString())]));
	}

	/// <summary>
	/// Verifies that the protocol words that the vendor files of the real core still hold equal the recorded hits (file below
	/// the core folder, word, count), so that a vendor entry cannot hide a protocol word behind its count of vendor words and a
	/// recorded word cannot spread. A row leaves the list with the word.
	/// </summary>
	[Fact]
	public void CoreSources_ShouldHoldExactlyTheRecordedProtocolHitsInTheVendorFiles()
	{
		// Arrange
		(string Path, string Word, int Count)[] recorded = [];

		// Act
		List<(string Path, string Word, int Count)> excused = FindExcusedProtocolHits(_coreSources.Value, CorePurityAllowList.Entries);

		// Assert
		Assert.True(
			recorded.SequenceEqual(excused),
			$"A row leaves the recorded list together with its protocol word when a vendor file is moved out of the core; any other row means a protocol word entered a vendor file. Recorded: [{DescribeProtocolHits(recorded)}]. Found: [{DescribeProtocolHits(excused)}].");
	}

	/// <summary>
	/// Verifies that the scan really sees the core folder and nothing outside it, so that a moved folder cannot make the rule
	/// pass on an empty set.
	/// </summary>
	[Fact]
	public void CoreScope_ShouldHoldTheCoreSourcesOnly()
	{
		// Arrange / Act
		string[] paths = [.. _coreSources.Value.Select(static source => source.RelativePath)];

		// Assert
		Assert.True(paths.Length >= MIN_CORE_FILES, $"The scan found only {paths.Length} source files.");
		Assert.Empty(CorePurityRules.FindEmptyScanRoot(paths));
		Assert.All(paths, static path => Assert.StartsWith(CorePurityRules.SCAN_ROOT + "/", path, StringComparison.Ordinal));
		Assert.DoesNotContain(paths, static path => path.Contains("/obj/", StringComparison.Ordinal) || path.Contains("/bin/", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that the top-level and second-level folders of the core equal the recorded folders.
	/// </summary>
	[Fact]
	public void CoreFolders_ShouldEqualTheRecordedFolders()
	{
		// Arrange
		string root = ProjectReferenceGraph.Instance.RepositoryRoot;

		// Act
		IReadOnlyList<string> folders = CorePurityRules.FindFolders(RepositoryFiles.Enumerate(root, CorePurityRules.SCAN_ROOT));
		IReadOnlyList<SourceViolation> violations = CorePurityRules.CheckFolders(folders, CorePurityAllowList.Folders);

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Core folders that differ from the recorded set", [.. violations.Select(static violation => violation.ToString())]));
	}

	/// <summary>
	/// Verifies that the package references of the core project equal the recorded packages.
	/// </summary>
	[Fact]
	public void CorePackages_ShouldEqualTheRecordedPackages()
	{
		// Arrange
		string root = ProjectReferenceGraph.Instance.RepositoryRoot;

		// Act
		IReadOnlyList<SourceViolation> violations = CorePurityRules.CheckPackages(ReadDeclaredPackages(root), CorePurityAllowList.Packages);

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Core packages that differ from the recorded set", [.. violations.Select(static violation => violation.ToString())]));
	}

	/// <summary>
	/// Verifies that the grants of the core (project items and assembly attributes) equal the recorded grants.
	/// </summary>
	[Fact]
	public void CoreGrants_ShouldEqualTheRecordedGrants()
	{
		// Arrange
		string root = ProjectReferenceGraph.Instance.RepositoryRoot;

		// Act
		IReadOnlyList<SourceViolation> violations = CorePurityRules.CheckGrants(ReadDeclaredGrants(root, _coreSources.Value), CorePurityAllowList.Grants);

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Core InternalsVisibleTo grants that differ from the recorded set", [.. violations.Select(static violation => violation.ToString())]));
	}

	/// <summary>
	/// Verifies the structure of the allow-list, the three budgets and the vocabulary: names, labels, reasons and no
	/// duplicates.
	/// </summary>
	[Fact]
	public void AllowListAndVocabulary_ShouldBeWellFormed()
	{
		// Arrange / Act
		List<SourceViolation> violations =
		[
			.. CorePurityRules.CheckVocabulary(),
			.. CorePurityRules.CheckList(CorePurityAllowList.Entries),
			.. CorePurityRules.CheckBudgetList("core-purity folders", CorePurityAllowList.Folders),
			.. CorePurityRules.CheckBudgetList("core-purity packages", CorePurityAllowList.Packages),
			.. CorePurityRules.CheckBudgetList("core-purity grants", CorePurityAllowList.Grants),
		];

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Malformed core purity allow-list or vocabulary", [.. violations.Select(static violation => violation.ToString())]));
	}

	/// <summary>
	/// Report mode. When the variable named by <see cref="CorePurityRules.REPORT_VARIABLE"/> holds a file path, writes the
	/// allow-list entries that the current tree needs, the hit totals and the budgets to that file; it asserts nothing about
	/// them, so the allow-list can be regenerated while the enforcing tests are red. Without the variable it does nothing.
	/// </summary>
	[Fact]
	public void CoreSources_WhenAReportIsRequested_ShouldWriteTheAllowListEntries()
	{
		// Arrange
		string? path = Environment.GetEnvironmentVariable(CorePurityRules.REPORT_VARIABLE);

		if (string.IsNullOrWhiteSpace(path))
		{
			return;
		}

		string root = ProjectReferenceGraph.Instance.RepositoryRoot;
		IReadOnlyList<CSharpSourceFile> sources = _coreSources.Value;
		IReadOnlyList<string> folders = CorePurityRules.FindFolders(RepositoryFiles.Enumerate(root, CorePurityRules.SCAN_ROOT));

		// Act
		string report = CorePurityRules.RenderReport(sources, CorePurityAllowList.Entries, folders, ReadDeclaredPackages(root), ReadDeclaredGrants(root, sources));
		File.WriteAllText(path, report, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

		// Assert
		Assert.True(File.Exists(path));
	}

	/// <summary>
	/// Verifies that every vocabulary word is well formed and explained, and that the excluded words are not empty.
	/// </summary>
	[Fact]
	public void Vocabulary_ShouldBeClosedAndExplained()
	{
		// Arrange / Act
		IReadOnlyList<SourceViolation> violations = CorePurityRules.CheckVocabulary();

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Malformed purity vocabulary", [.. violations.Select(static violation => violation.ToString())]));
		Assert.NotEmpty(CorePurityRules.ExcludedWords);
	}

	/// <summary>
	/// The pinned vocabulary: every word and its class. A word is added or dropped here and in the rule in the same change.
	/// </summary>
	private static readonly (string Word, PurityWordClass Class)[] _pinnedWords =
	[
		("cisco", PurityWordClass.Vendor),
		("ios", PurityWordClass.Vendor),
		("xr", PurityWordClass.Vendor),
		("nxos", PurityWordClass.Vendor),
		("asa", PurityWordClass.Vendor),
		("arista", PurityWordClass.Vendor),
		("eos", PurityWordClass.Vendor),
		("juniper", PurityWordClass.Vendor),
		("junos", PurityWordClass.Vendor),
		("huawei", PurityWordClass.Vendor),
		("vrp", PurityWordClass.Vendor),
		("vrpv8", PurityWordClass.Vendor),
		("paloalto", PurityWordClass.Vendor),
		("panos", PurityWordClass.Vendor),
		("fortinet", PurityWordClass.Vendor),
		("forti", PurityWordClass.Vendor),
		("fortios", PurityWordClass.Vendor),
		("mikrotik", PurityWordClass.Vendor),
		("routeros", PurityWordClass.Vendor),
		("nokia", PurityWordClass.Vendor),
		("srl", PurityWordClass.Vendor),
		("linux", PurityWordClass.Vendor),
		("frr", PurityWordClass.Vendor),
		("vyos", PurityWordClass.Vendor),
		("vyatta", PurityWordClass.Vendor),
		("ssh", PurityWordClass.Protocol),
		("telnet", PurityWordClass.Protocol),
		("netconf", PurityWordClass.Protocol),
		("restconf", PurityWordClass.Protocol),
		("gnmi", PurityWordClass.Protocol),
		("scp", PurityWordClass.Protocol),
		("sftp", PurityWordClass.Protocol),
	];

	/// <summary>
	/// Supplies the pinned vocabulary to <see cref="Vocabulary_ShouldHoldThePinnedWordsWithTheirClass"/>.
	/// </summary>
	/// <returns>One row per pinned word: the word and its class.</returns>
	public static IEnumerable<object[]> PinnedWords() => _pinnedWords.Select(static pinned => new object[] { pinned.Word, pinned.Class.ToString() });

	/// <summary>
	/// Verifies that each pinned word is in the vocabulary with its class and a reason.
	/// </summary>
	[Theory]
	[MemberData(nameof(PinnedWords))]
	public void Vocabulary_ShouldHoldThePinnedWordsWithTheirClass(string word, string wordClass)
	{
		// Arrange / Act
		PurityWord? entry = CorePurityRules.Vocabulary.FirstOrDefault(candidate => candidate.Word == word);

		// Assert
		Assert.NotNull(entry);
		Assert.Equal(Enum.Parse<PurityWordClass>(wordClass), entry.Class);
		Assert.False(string.IsNullOrWhiteSpace(entry.Reason));
	}

	/// <summary>
	/// Verifies that the vocabulary holds exactly the pinned words, so a word cannot be added or dropped unnoticed.
	/// </summary>
	[Fact]
	public void Vocabulary_ShouldEqualThePinnedSet()
	{
		// Arrange
		string[] pinned = [.. _pinnedWords.Select(static word => word.Word).Order(StringComparer.Ordinal)];

		// Act
		string[] actual = [.. CorePurityRules.Vocabulary.Select(static word => word.Word).Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(pinned, actual);
	}

	/// <summary>
	/// Verifies that the generic configuration word that the core keeps is excluded and is not vocabulary.
	/// </summary>
	[Fact]
	public void ExcludedWords_ShouldNameSnmpAsGenericConfigurationVocabulary()
	{
		// Arrange / Act
		ExcludedWord? snmp = CorePurityRules.ExcludedWords.FirstOrDefault(static candidate => candidate.Word == "snmp");

		// Assert
		Assert.NotNull(snmp);
		Assert.DoesNotContain(CorePurityRules.Vocabulary, static word => word.Word == "snmp");
	}

	/// <summary>
	/// Verifies the matching of free text and literals: whole segments and their concatenations, never a part of a segment,
	/// and no word across two runs.
	/// </summary>
	[Theory]
	[InlineData("SshThing", "ssh")]
	[InlineData("NetConfThing", "netconf")]
	[InlineData("MikroTikDriver", "mikrotik")]
	[InlineData("cisco_ios", "cisco,ios")]
	[InlineData("CiscoIosDriver", "cisco,ios")]
	[InlineData("FortiOsRule", "fortios")]
	[InlineData("InFortiSnmpCommunity", "forti")]
	[InlineData("FortiGateThing", "forti")]
	[InlineData("Fortify", "")]
	[InlineData("RouterOsVersion", "routeros")]
	[InlineData("NxOsThing", "nxos")]
	[InlineData("PaloAltoDriver", "paloalto")]
	[InlineData("HuaweiVrpv8Driver", "huawei,vrpv8")]
	[InlineData("SSHClient", "ssh")]
	[InlineData("INetConfThing", "netconf")]
	[InlineData("ssh-keygen -t rsa", "ssh")]
	[InlineData("ScpTransfer and SFTP", "scp,sftp")]
	[InlineData("Ssh2Thing", "ssh")]
	[InlineData("IsShellSafe", "")]
	[InlineData("Biosphere", "")]
	[InlineData("Basalt", "")]
	[InlineData("Linuxlike", "")]
	[InlineData("Descriptor", "")]
	[InlineData("a plain sentence without a name", "")]
	[InlineData("snmp community", "")]
	[InlineData("0xE0", "")]
	[InlineData("IosXrDriver", "ios,xr")]
	[InlineData("SSHv2", "")]
	[InlineData("SSHd", "")]
	[InlineData("iosxr", "")]
	[InlineData("as a result", "")]
	[InlineData("nx os and net conf", "")]
	[InlineData("NX_OS_NAME", "")]
	public void FindWords_ShouldMatchWholeSegmentsAndTheirConcatenationsOnly(string text, string expected)
	{
		// Arrange / Act
		IReadOnlyList<string> words = CorePurityRules.FindWords(text);

		// Assert
		Assert.Equal(expected, string.Join(',', words));
	}

	/// <summary>
	/// Verifies that an identifier forms one segment list across its underscores, so that a split vendor name is found and
	/// the longest word wins.
	/// </summary>
	[Theory]
	[InlineData("NX_OS_NAME", "nxos")]
	[InlineData("PAN_OS_NAME", "panos")]
	[InlineData("VY_OS_NAME", "vyos")]
	[InlineData("ROUTER_OS_NAME", "routeros")]
	[InlineData("PALO_ALTO_GROUP", "paloalto")]
	[InlineData("NET_CONF_PORT", "netconf")]
	[InlineData("FORTI_OS_NAME", "fortios")]
	[InlineData("FORTI_GATE_NAME", "forti")]
	[InlineData("CISCO_IOS_NAME", "cisco,ios")]
	[InlineData("_sshPort", "ssh")]
	[InlineData("SSH_PORT_", "ssh")]
	[InlineData("HUAWEI_VRPV8_NAME", "huawei,vrpv8")]
	[InlineData("IS_SHELL_SAFE", "")]
	[InlineData("BIO_SPHERE", "")]
	[InlineData("SNMP_COMMUNITY", "")]
	[InlineData("SSHv2_NAME", "")]
	public void FindIdentifierWords_ShouldJoinTheSegmentsOfAllUnderscoreSeparatedRuns(string identifier, string expected)
	{
		// Arrange / Act
		IReadOnlyList<string> words = CorePurityRules.FindIdentifierWords(identifier);

		// Assert
		Assert.Equal(expected, string.Join(',', words));
	}

	/// <summary>
	/// Control: a vocabulary word is found in every kind of declaration identifier, with the declaration origin.
	/// </summary>
	[Theory]
	[InlineData("namespace Probe.Ssh.Thing; public class A { }", "ssh")]
	[InlineData("public class SshThing { }", "ssh")]
	[InlineData("public struct TelnetThing { }", "telnet")]
	[InlineData("public interface INetConfThing { }", "netconf")]
	[InlineData("public enum E { Cisco, Other }", "cisco")]
	[InlineData("public enum JunosKind { A }", "junos")]
	[InlineData("public record MikroTikDriver(int Id);", "mikrotik")]
	[InlineData("public record R(int SshPort);", "ssh")]
	[InlineData("public delegate void SshHandler();", "ssh")]
	[InlineData("public class A { public void TelnetLogin() { } }", "telnet")]
	[InlineData("public class A { public int SshPort { get; } }", "ssh")]
	[InlineData("public class A { private int _sshPort; }", "ssh")]
	[InlineData("public class A { public event System.Action? JunosEvent; }", "junos")]
	[InlineData("public class A { void M(int sshPort) { } }", "ssh")]
	[InlineData("public class A<TSsh> { }", "ssh")]
	[InlineData("public class A { void M<TSsh>() { } }", "ssh")]
	[InlineData("public class A { void M() { int ciscoValue = 1; } }", "cisco")]
	[InlineData("public class A { void M(int[] items) { foreach (int eosItem in items) { } } }", "eos")]
	[InlineData("public class A { void M(object o) { if (o is string vyosText) { } } }", "vyos")]
	[InlineData("public class A { void M() { int.TryParse(\"1\", out int linuxOut); } }", "linux")]
	[InlineData("public class A { System.Func<int, int> F = sshX => 1; }", "ssh")]
	[InlineData("public class A { void M() { try { } catch (System.Exception frrEx) { } } }", "frr")]
	[InlineData("public class A { void M() { void NokiaLocal() { } } }", "nokia")]
	[InlineData("public class A { (int Ssh, int B) F; }", "ssh")]
	[InlineData("using Alias = Ssh.Thing; public class A { }", "")]
	[InlineData("using SshAlias = System.String; public class A { }", "ssh")]
	[InlineData("public class A { void M(int[] items) { _ = from sshItem in items select sshItem; } }", "ssh")]
	[InlineData("public class A { object F = new { Telnet = 1 }; }", "telnet")]
	[InlineData("public class A { const int NX_OS_NAME = 1; }", "nxos")]
	[InlineData("public class A { const int PAN_OS_NAME = 1; }", "panos")]
	[InlineData("public class A { const int VY_OS_NAME = 1; }", "vyos")]
	[InlineData("public class A { const int ROUTER_OS_NAME = 1; }", "routeros")]
	[InlineData("public class A { const int PALO_ALTO_X = 1; }", "paloalto")]
	[InlineData("public class A { const int PALO_ALTO_GROUP = 1; }", "paloalto")]
	[InlineData("public class A { const int NET_CONF_PORT = 1; }", "netconf")]
	[InlineData("public class A { const int FORTI_OS_NAME = 1; }", "fortios")]
	[InlineData("public class A { const int CISCO_IOS_NAME = 1; }", "cisco,ios")]
	[InlineData("public class A { void M(int[] items) { _ = from item in items let sshValue = item select sshValue; } }", "ssh")]
	[InlineData("public class A { void M(int[] items) { _ = from item in items join sshOther in items on item equals sshOther select item; } }", "ssh")]
	[InlineData("public class A { void M(int[] items) { _ = from item in items join other in items on item equals other into sshGroup select sshGroup; } }", "ssh")]
	[InlineData("public class A { void M(int[] items) { _ = from item in items select item into sshNext select sshNext; } }", "ssh")]
	[InlineData("public class A { void M() { SshLabel: ; goto SshLabel; } }", "ssh")]
	[InlineData("extern alias SshAlias; public class A { }", "ssh")]
	[InlineData("public class A { public event System.Action? SshEvent { add { } remove { } } }", "ssh")]
	public void FindHits_ShouldFindTheWordInEveryKindOfDeclaration(string code, string expected)
	{
		// Arrange
		CSharpSourceFile file = Source(code);

		// Act
		IReadOnlyList<PurityHit> hits = CorePurityRules.FindHits(file);

		// Assert
		Assert.Equal(expected, string.Join(',', hits.Select(static hit => hit.Word)));
		Assert.All(hits, static hit => Assert.Equal(PurityOrigin.Declaration, hit.Origin));
	}

	/// <summary>
	/// Control: references, comments, documentation comments and near-miss names are not hits.
	/// </summary>
	[Theory]
	[InlineData("public class A { void M() { _ = Ssh.Port; TelnetHelper.Count(); } }")]
	[InlineData("public class A { void M(int count) { _ = count + 1; } }")]
	[InlineData("public class IsShellSafe { public int Biosphere; public int Basalt; }")]
	[InlineData("// Cisco and SSH in a comment\npublic class A { }")]
	[InlineData("/* Junos */ public class A { }")]
	[InlineData("/// <summary>Telnet, NETCONF and Linux in a documentation comment.</summary>\npublic class A { }")]
	[InlineData("public class A { void M() { _ = nameof(Ssh); } }")]
	public void FindHits_ShouldIgnoreReferencesCommentsAndNearMisses(string code)
	{
		// Arrange
		CSharpSourceFile file = Source(code);

		// Act
		IReadOnlyList<PurityHit> hits = CorePurityRules.FindHits(file);

		// Assert
		Assert.Empty(hits);
	}

	/// <summary>
	/// Verifies that a constructor and a finalizer add no hit of their own, because their name repeats the type name.
	/// </summary>
	[Fact]
	public void FindHits_ForAConstructor_ShouldCountTheTypeNameOnce()
	{
		// Arrange
		CSharpSourceFile file = Source("public class SshThing { public SshThing() { } ~SshThing() { } }");

		// Act
		IReadOnlyList<PurityHit> hits = CorePurityRules.FindHits(file);

		// Assert
		Assert.Equal("ssh", Assert.Single(hits).Word);
	}

	/// <summary>
	/// Control: a vocabulary word is found in every form of string literal, with the literal origin, and prose does not form
	/// a word across spaces.
	/// </summary>
	[Theory]
	[InlineData("public class A { string F = \"cisco_ios\"; }", "cisco,ios")]
	[InlineData("public class A { string F = @\"cisco\\ios\"; }", "cisco,ios")]
	[InlineData("public class A { string F = \"\"\"cisco ios\"\"\"; }", "cisco,ios")]
	[InlineData("public class A { string F = \"\"\"\n\tcisco\n\tios\n\t\"\"\"; }", "cisco,ios")]
	[InlineData("public class A { string F(int x) => $\"cisco {x} ios\"; }", "cisco,ios")]
	[InlineData("public class A { System.ReadOnlySpan<byte> F = \"cisco\"u8; }", "cisco")]
	[InlineData("[System.Obsolete(\"use ssh instead\")] public class A { }", "ssh")]
	[InlineData("public class A { string F = \"NetConf\"; }", "netconf")]
	[InlineData("public class A { string F = \"CiscoIosDriver\"; }", "cisco,ios")]
	[InlineData("public class A { string F = \"IsShellSafe\"; }", "")]
	[InlineData("public class A { string F = \"escaped \\u0073sh\"; }", "ssh")]
	[InlineData("public class A { string F = \"as a result\"; }", "")]
	[InlineData("public class A { string F = \"mask 0xE0 and 0xE1\"; }", "")]
	public void FindHits_ShouldFindTheWordInEveryKindOfStringLiteral(string code, string expected)
	{
		// Arrange
		CSharpSourceFile file = Source(code);

		// Act
		IReadOnlyList<PurityHit> hits = CorePurityRules.FindHits(file);

		// Assert
		Assert.Equal(expected, string.Join(',', hits.Select(static hit => hit.Word)));
		Assert.All(hits, static hit => Assert.Equal(PurityOrigin.Literal, hit.Origin));
	}

	/// <summary>
	/// Verifies that a hit carries the one-based line of its identifier or literal, in source order.
	/// </summary>
	[Fact]
	public void FindHits_ShouldReportTheLineOfTheIdentifierOrLiteral()
	{
		// Arrange
		CSharpSourceFile file = Source("namespace Probe;\n\npublic class SshThing\n{\n\tpublic string F = \"telnet\";\n}\n");

		// Act
		IReadOnlyList<PurityHit> hits = CorePurityRules.FindHits(file);

		// Assert
		Assert.Collection(
			hits,
			static hit => Assert.Equal((3, "ssh", PurityWordClass.Protocol), (hit.Line, hit.Word, hit.Class)),
			static hit => Assert.Equal((5, "telnet", PurityWordClass.Protocol), (hit.Line, hit.Word, hit.Class)));
	}

	/// <summary>
	/// Verifies that a hit carries the class of its word, vendor or protocol.
	/// </summary>
	[Fact]
	public void FindHits_ShouldGiveEveryVendorWordItsClass()
	{
		// Arrange
		CSharpSourceFile file = Source("public class CiscoSsh { }");

		// Act
		IReadOnlyList<PurityHit> hits = CorePurityRules.FindHits(file);

		// Assert
		Assert.Equal(
			[("cisco", PurityWordClass.Vendor), ("ssh", PurityWordClass.Protocol)],
			hits.Select(static hit => (hit.Word, hit.Class)));
	}

	/// <summary>
	/// Control: a file with a hit and no entry is reported with its path, its line and the check, naming the word.
	/// </summary>
	[Theory]
	[InlineData("public class SshThing { }", "ssh")]
	[InlineData("public class NetConfThing { }", "netconf")]
	[InlineData("public class MikroTikDriver { }", "mikrotik")]
	[InlineData("public class A { string F = \"cisco_ios\"; }", "cisco")]
	[InlineData("public class A { string F = \"ssh\"; }", "ssh")]
	[InlineData("public class A { string F = \"telnet\"; }", "telnet")]
	[InlineData("public interface ISshChannel { }", "ssh")]
	[InlineData("public sealed class TelnetLoginSpec { }", "telnet")]
	public void Scan_ForASeededViolationWithoutAnEntry_ShouldFailNamingTheFileTheLineAndTheCheck(string code, string word)
	{
		// Arrange
		CSharpSourceFile file = Source(code, "Seeded.cs");

		// Act
		IReadOnlyList<SourceViolation> violations = CorePurityRules.Scan([file], []);

		// Assert
		SourceViolation first = violations[0];
		Assert.Equal("src/nettiller/Core/Seeded.cs", first.File);
		Assert.Equal(1, first.Line);
		Assert.Equal("core-purity vocabulary", first.Rule);
		Assert.Contains($"'{word}'", first.Detail, StringComparison.Ordinal);
		Assert.Contains("no allow-list entry", first.Detail, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a finding about a literal names the word and never quotes the literal.
	/// </summary>
	[Fact]
	public void Scan_ForASeededLiteral_ShouldNeverQuoteTheLiteral()
	{
		// Arrange
		CSharpSourceFile file = Source("public class A { string F = \"cisco_ios\"; }", "Seeded.cs");

		// Act
		IReadOnlyList<SourceViolation> violations = CorePurityRules.Scan([file], []);

		// Assert
		Assert.Equal(2, violations.Count);
		Assert.All(violations, static violation => Assert.DoesNotContain("cisco_ios", violation.ToString(), StringComparison.Ordinal));
	}

	/// <summary>
	/// Control: a protocol word in a file that no entry covers, as a string literal or in the name of a type, is reported with
	/// the file, the line, the check and the word, against the recorded allow-list.
	/// </summary>
	[Theory]
	[InlineData("public class A { string F = \"ssh\"; }", "ssh")]
	[InlineData("public class A { string F = \"telnet\"; }", "telnet")]
	[InlineData("public class A { string F = \"netconf\"; }", "netconf")]
	[InlineData("public class A { string F = \"restconf\"; }", "restconf")]
	[InlineData("public class A { string F = \"gnmi\"; }", "gnmi")]
	[InlineData("public class A { string F = \"scp\"; }", "scp")]
	[InlineData("public class A { string F = \"sftp\"; }", "sftp")]
	[InlineData("public interface ISshChannel { }", "ssh")]
	[InlineData("public sealed class TelnetLoginSpec { }", "telnet")]
	[InlineData("public enum SshChannelKind { Shell }", "ssh")]
	public void FindProtocolWordsOutsideVendorFiles_ForASeededProtocolWord_ShouldFailNamingTheFileTheLineAndTheWord(string code, string word)
	{
		// Arrange
		CSharpSourceFile file = Source(code, "Seeded.cs");

		// Act
		List<SourceViolation> violations = FindProtocolWordsOutsideVendorFiles([file], CorePurityAllowList.Entries);

		// Assert
		SourceViolation violation = Assert.Single(violations);
		Assert.Equal(("src/nettiller/Core/Seeded.cs", 1, "core-purity protocol"), (violation.File, violation.Line, violation.Rule));
		Assert.Contains($"'{word}'", violation.Detail, StringComparison.Ordinal);
	}

	/// <summary>
	/// Control: several protocol words in one file are all reported, each with the line it sits on and in source order, and a
	/// vendor word between them is not reported.
	/// </summary>
	[Fact]
	public void FindProtocolWordsOutsideVendorFiles_ForProtocolWordsOnSeveralLines_ShouldReportEachWithItsLineInSourceOrder()
	{
		// Arrange
		CSharpSourceFile file = Source("public class A { string F = \"telnet\";\n\tstring G = \"cisco_ios\";\n\tstring H = \"ssh\"; }", "Seeded.cs");

		// Act
		List<SourceViolation> violations = FindProtocolWordsOutsideVendorFiles([file], CorePurityAllowList.Entries);

		// Assert
		Assert.Collection(
			violations,
			static first =>
			{
				Assert.Equal(("src/nettiller/Core/Seeded.cs", 1), (first.File, first.Line));
				Assert.Contains("'telnet'", first.Detail, StringComparison.Ordinal);
			},
			static second =>
			{
				Assert.Equal(("src/nettiller/Core/Seeded.cs", 3), (second.File, second.Line));
				Assert.Contains("'ssh'", second.Detail, StringComparison.Ordinal);
			});
	}

	/// <summary>
	/// Control: a protocol word in a listed file is excused only when the entry is labelled with the driver project of a
	/// vendor, matched by its exact spelling; a label that names a protocol package, a protocol residue or the vendor projects
	/// in general excuses nothing.
	/// </summary>
	[Theory]
	[InlineData("NetTiller.Drivers.Linux", true)]
	[InlineData("NetTiller.Drivers.Cisco", true)]
	[InlineData("nettiller.drivers.linux", false)]
	[InlineData("NetTiller.Protocol.Ssh", false)]
	[InlineData("protocol residue", false)]
	[InlineData("vendor driver projects", false)]
	public void FindProtocolWordsOutsideVendorFiles_ForAListedFile_ShouldExcuseOnlyTheLabelOfAVendorDriverProject(string remover, bool excused)
	{
		// Arrange
		CSharpSourceFile file = Source("public class LinuxThing { string F = \"scp\"; }", "Listed.cs");
		PurityAllowance entry = new("src/nettiller/Core/Listed.cs", 2, remover, "A probe entry.");

		// Act
		List<SourceViolation> violations = FindProtocolWordsOutsideVendorFiles([file], [entry]);

		// Assert
		Assert.Equal(excused, violations.Count == 0);
	}

	/// <summary>
	/// Control: a vendor file that swapped one vendor word for a protocol word keeps its count, so the allow-list scan and the
	/// label check both pass, yet the excused hits still name the word with its file and count.
	/// </summary>
	[Fact]
	public void FindExcusedProtocolHits_ForAVendorFileThatSwappedAVendorWordForAProtocolWord_ShouldNameTheWord()
	{
		// Arrange
		CSharpSourceFile file = Source("public class CiscoThing { string F = \"cisco_ios\"; string G = \"ssh\"; }", "CiscoThing.cs");
		PurityAllowance entry = new("src/nettiller/Core/CiscoThing.cs", 4, "NetTiller.Drivers.Cisco", "A probe entry whose count still holds.");
		(string Path, string Word, int Count)[] expected = [("CiscoThing.cs", "ssh", 1)];

		// Act
		IReadOnlyList<SourceViolation> scan = CorePurityRules.Scan([file], [entry]);
		List<SourceViolation> unexcused = FindProtocolWordsOutsideVendorFiles([file], [entry]);
		List<(string Path, string Word, int Count)> excused = FindExcusedProtocolHits([file], [entry]);

		// Assert
		Assert.Empty(scan);
		Assert.Empty(unexcused);
		Assert.Equal(expected, excused);
	}

	/// <summary>
	/// Control: the excused hits list only the protocol words of files that an entry labelled with a driver project covers, one
	/// row per file and word with its count, ordered by path and then by word whatever order the files and words come in.
	/// </summary>
	[Fact]
	public void FindExcusedProtocolHits_ForSeveralFiles_ShouldListOnlyTheExcusedWordsWithTheirCountsInPathThenWordOrder()
	{
		// Arrange
		CSharpSourceFile zeta = Source("public class Zeta { string F = \"ssh\"; string G = \"ssh\"; string H = \"cisco\"; }", "Zeta.cs");
		CSharpSourceFile alpha = Source("public class Alpha { string F = \"telnet\"; string G = \"scp\"; }", "Alpha.cs");
		CSharpSourceFile vendorOnly = Source("public class VendorOnly { string F = \"cisco\"; }", "VendorOnly.cs");
		CSharpSourceFile residue = Source("public class Residue { string F = \"ssh\"; }", "Residue.cs");
		CSharpSourceFile unlisted = Source("public class Unlisted { string F = \"telnet\"; }", "Unlisted.cs");
		PurityAllowance[] entries =
		[
			new("src/nettiller/Core/Zeta.cs", 3, "NetTiller.Drivers.Cisco", "A probe entry."),
			new("src/nettiller/Core/Alpha.cs", 2, "NetTiller.Drivers.Linux", "A probe entry."),
			new("src/nettiller/Core/VendorOnly.cs", 1, "NetTiller.Drivers.Cisco", "A probe entry."),
			new("src/nettiller/Core/Residue.cs", 1, "protocol residue", "A probe entry."),
		];
		(string Path, string Word, int Count)[] expected = [("Alpha.cs", "scp", 1), ("Alpha.cs", "telnet", 1), ("Zeta.cs", "ssh", 2)];

		// Act
		List<(string Path, string Word, int Count)> excused = FindExcusedProtocolHits([zeta, alpha, vendorOnly, residue, unlisted], entries);

		// Assert
		Assert.Equal(expected, excused);
	}

	/// <summary>
	/// Control: vendor words and near-miss names are not protocol words, so a file that holds only those raises no finding.
	/// </summary>
	[Fact]
	public void FindProtocolWordsOutsideVendorFiles_ForVendorWordsAndNearMisses_ShouldPass()
	{
		// Arrange
		CSharpSourceFile file = Source("public class CiscoThing { public bool IsShellSafe() => true; string F = \"cisco_ios\"; }", "Clean.cs");

		// Act
		List<SourceViolation> violations = FindProtocolWordsOutsideVendorFiles([file], []);

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Control: a clean file with near-miss names raises no finding.
	/// </summary>
	[Fact]
	public void Scan_ForACleanFileWithNearMisses_ShouldPass()
	{
		// Arrange
		CSharpSourceFile file = Source("public class Clean { public bool IsShellSafe() => true; public string Biosphere = \"Basalt\"; }", "Clean.cs");

		// Act
		IReadOnlyList<SourceViolation> violations = CorePurityRules.Scan([file], []);

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Control: a file that holds exactly its entry raises no finding.
	/// </summary>
	[Fact]
	public void Scan_ForAFileWithinItsEntry_ShouldPass()
	{
		// Arrange
		CSharpSourceFile file = Source("public class SshThing { string F = \"telnet\"; }", "Listed.cs");
		PurityAllowance entry = new("src/nettiller/Core/Listed.cs", 2, "protocol residue", "A probe entry.");

		// Act
		IReadOnlyList<SourceViolation> violations = CorePurityRules.Scan([file], [entry]);

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Control: a file above its entry is reported with the counts and every hit line.
	/// </summary>
	[Fact]
	public void Scan_ForAFileAboveItsEntry_ShouldFailWithTheCountsAndEveryHitLine()
	{
		// Arrange
		CSharpSourceFile file = Source("public class SshThing\n{\n\tstring F = \"telnet\";\n}\n", "Listed.cs");
		PurityAllowance entry = new("src/nettiller/Core/Listed.cs", 1, "protocol residue", "A probe entry.");

		// Act
		IReadOnlyList<SourceViolation> violations = CorePurityRules.Scan([file], [entry]);

		// Assert
		Assert.Equal([1, 3], violations.Select(static violation => violation.Line));
		Assert.All(violations, static violation => Assert.Contains("may only shrink", violation.Detail, StringComparison.Ordinal));
		Assert.All(violations, static violation => Assert.Equal("core-purity vocabulary", violation.Rule));
	}

	/// <summary>
	/// Control: an entry above the actual count fails and asks to lower it, so the list only shrinks.
	/// </summary>
	[Fact]
	public void Scan_ForAnEntryAboveTheActualCount_ShouldFailAskingToLowerIt()
	{
		// Arrange
		CSharpSourceFile file = Source("public class SshThing { }", "Listed.cs");
		PurityAllowance entry = new("src/nettiller/Core/Listed.cs", 3, "protocol residue", "A probe entry.");

		// Act
		IReadOnlyList<SourceViolation> violations = CorePurityRules.Scan([file], [entry]);

		// Assert
		SourceViolation violation = Assert.Single(violations);
		Assert.Equal("src/nettiller/Core/Listed.cs", violation.File);
		Assert.Equal("core-purity allow-list", violation.Rule);
		Assert.Contains("lower the entry to 1", violation.Detail, StringComparison.Ordinal);
	}

	/// <summary>
	/// Control: an entry of a file that is clean fails and asks to remove it.
	/// </summary>
	[Fact]
	public void Scan_ForAnEntryOfACleanFile_ShouldFailAskingToRemoveIt()
	{
		// Arrange
		CSharpSourceFile file = Source("public class Clean { }", "Listed.cs");
		PurityAllowance entry = new("src/nettiller/Core/Listed.cs", 1, "protocol residue", "A probe entry.");

		// Act
		IReadOnlyList<SourceViolation> violations = CorePurityRules.Scan([file], [entry]);

		// Assert
		SourceViolation violation = Assert.Single(violations);
		Assert.Equal("core-purity allow-list", violation.Rule);
		Assert.Contains("remove it", violation.Detail, StringComparison.Ordinal);
	}

	/// <summary>
	/// Control: an entry of a file that is not among the scanned sources fails and asks to remove it.
	/// </summary>
	[Fact]
	public void Scan_ForAStaleEntryOfAMissingFile_ShouldFailAskingToRemoveIt()
	{
		// Arrange
		CSharpSourceFile file = Source("public class Clean { }", "Other.cs");
		PurityAllowance entry = new("src/nettiller/Core/Gone.cs", 2, "protocol residue", "A probe entry.");

		// Act
		IReadOnlyList<SourceViolation> violations = CorePurityRules.Scan([file], [entry]);

		// Assert
		SourceViolation violation = Assert.Single(violations);
		Assert.Equal("src/nettiller/Core/Gone.cs", violation.File);
		Assert.Equal("core-purity allow-list", violation.Rule);
		Assert.Contains("remove the entry", violation.Detail, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a file lists at most its first hits and one finding that counts the rest.
	/// </summary>
	[Fact]
	public void Scan_ForAFileWithManyHits_ShouldCapTheFindingsAndCountTheRest()
	{
		// Arrange
		string members = string.Join(' ', Enumerable.Range(0, 12).Select(static index => $"public int Ssh{index.ToString(CultureInfo.InvariantCulture)};"));
		CSharpSourceFile file = Source($"public class Many {{ {members} }}", "Many.cs");

		// Act
		IReadOnlyList<SourceViolation> violations = CorePurityRules.Scan([file], []);

		// Assert
		Assert.Equal(9, violations.Count);
		Assert.Contains("4 more", violations[^1].Detail, StringComparison.Ordinal);
	}

	/// <summary>
	/// Control: an empty root and a sibling folder that only shares the name prefix fail the scope check.
	/// </summary>
	[Fact]
	public void FindEmptyScanRoot_ShouldFailOnAnEmptyRootAndOnAFolderThatOnlyLooksLikeIt()
	{
		// Arrange / Act
		IReadOnlyList<SourceViolation> forCore = CorePurityRules.FindEmptyScanRoot(["src/nettiller/Core/A.cs"]);
		IReadOnlyList<SourceViolation> forNothing = CorePurityRules.FindEmptyScanRoot([]);
		IReadOnlyList<SourceViolation> forSibling = CorePurityRules.FindEmptyScanRoot(["src/nettiller/Profiles/A.cs", "src/nettiller/CoreX/A.cs"]);

		// Assert
		Assert.Empty(forCore);
		Assert.Equal("src/nettiller/Core", Assert.Single(forNothing).File);
		Assert.Equal("core-purity scope", forNothing[0].Rule);
		Assert.Single(forSibling);
	}

	/// <summary>
	/// Verifies that only the top-level and second-level folders are listed, in ordinal order, and nothing outside the scan
	/// root.
	/// </summary>
	[Fact]
	public void FindFolders_ShouldListTheTopAndSecondLevelFoldersOnly()
	{
		// Arrange
		string[] paths =
		[
			"src/nettiller/Core/Root.cs",
			"src/nettiller/Core/NetTiller.Core.csproj",
			"src/nettiller/Core/Drivers/A.cs",
			"src/nettiller/Core/Drivers/Platforms/B.cs",
			"src/nettiller/Core/Drivers/Platforms/Deep/C.cs",
			"src/nettiller/Core/build/Project.props",
			"src/nettiller/Profiles/Elsewhere/D.cs",
		];

		// Act
		IReadOnlyList<string> folders = CorePurityRules.FindFolders(paths);

		// Assert
		Assert.Equal(["Drivers", "Drivers/Platforms", "build"], folders);
	}

	/// <summary>
	/// Control: a folder that is not recorded fails, naming the folder and the check.
	/// </summary>
	[Fact]
	public void CheckFolders_ForANewFolder_ShouldFailNamingTheFolderAndTheCheck()
	{
		// Arrange
		PurityBudgetEntry[] budget = [new("Drivers", null, "The driver kernel."), new("Engine", null, "The engine.")];

		// Act
		IReadOnlyList<SourceViolation> violations = CorePurityRules.CheckFolders(["Drivers", "Engine", "Newcomer"], budget);

		// Assert
		SourceViolation violation = Assert.Single(violations);
		Assert.Equal("src/nettiller/Core/Newcomer", violation.File);
		Assert.Equal("core-purity folders", violation.Rule);
		Assert.Contains("own project", violation.Detail, StringComparison.Ordinal);
	}

	/// <summary>
	/// Control: a recorded folder that no longer exists fails and asks to remove the entry.
	/// </summary>
	[Fact]
	public void CheckFolders_ForAFolderThatLeft_ShouldFailAskingToRemoveTheEntry()
	{
		// Arrange
		PurityBudgetEntry[] budget = [new("Drivers", null, "The driver kernel."), new("Health", null, "The counters.")];

		// Act
		IReadOnlyList<SourceViolation> violations = CorePurityRules.CheckFolders(["Drivers"], budget);

		// Assert
		SourceViolation violation = Assert.Single(violations);
		Assert.Equal("src/nettiller/Core/Health", violation.File);
		Assert.Contains("remove the entry", violation.Detail, StringComparison.Ordinal);
	}

	/// <summary>
	/// Control: the recorded folders, in any order, raise no finding.
	/// </summary>
	[Fact]
	public void CheckFolders_ForTheRecordedSet_ShouldPass()
	{
		// Arrange
		PurityBudgetEntry[] budget = [new("Drivers", null, "The driver kernel."), new("Engine", null, "The engine.")];

		// Act
		IReadOnlyList<SourceViolation> violations = CorePurityRules.CheckFolders(["Engine", "Drivers"], budget);

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Control: a package that is not recorded fails, naming the package and the project file.
	/// </summary>
	[Fact]
	public void CheckPackages_ForAnExtraPackage_ShouldFailNamingThePackageAndTheProject()
	{
		// Arrange
		PurityBudgetEntry[] budget = [new("Microsoft.Extensions.Options", null, "Options."), new("Probe.Health", "a health project", "Checks.")];

		// Act
		IReadOnlyList<SourceViolation> violations = CorePurityRules.CheckPackages(["Microsoft.Extensions.Options", "Probe.Health", "Probe.Extra"], budget);

		// Assert
		SourceViolation violation = Assert.Single(violations);
		Assert.Equal(CorePurityRules.PROJECT_FILE, violation.File);
		Assert.Equal("core-purity packages", violation.Rule);
		Assert.Contains("'Probe.Extra'", violation.Detail, StringComparison.Ordinal);
	}

	/// <summary>
	/// Control: a recorded package that is no longer declared fails and asks to remove the entry; ids compare without case.
	/// </summary>
	[Fact]
	public void CheckPackages_ForAPackageThatLeft_ShouldFailAskingToRemoveTheEntry()
	{
		// Arrange
		PurityBudgetEntry[] budget = [new("Microsoft.Extensions.Options", null, "Options."), new("Probe.Health", "a health project", "Checks.")];

		// Act
		IReadOnlyList<SourceViolation> violations = CorePurityRules.CheckPackages(["microsoft.extensions.options"], budget);

		// Assert
		SourceViolation violation = Assert.Single(violations);
		Assert.Contains("'Probe.Health'", violation.Detail, StringComparison.Ordinal);
		Assert.Contains("remove the entry", violation.Detail, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that grant items are read with their property references removed and their lists expanded.
	/// </summary>
	[Fact]
	public void ReadGrants_ShouldStripTheAssemblyNameMacrosAndFindEveryGrant()
	{
		// Arrange
		XDocument project = XDocument.Parse(
			"""
			<Project Sdk="Microsoft.NET.Sdk">
				<ItemGroup>
					<InternalsVisibleTo Include="$(AssemblyNamePrefix)Probe.Tests$(AssemblyNameSuffix)" />
					<InternalsVisibleTo Include="Probe.Other;Probe.Third" />
					<PackageReference Include="Probe.Package" />
				</ItemGroup>
			</Project>
			""");

		// Act
		IReadOnlyList<string> grants = CorePurityRules.ReadGrants(project);

		// Assert
		Assert.Equal(["Probe.Tests", "Probe.Other", "Probe.Third"], grants);
	}

	/// <summary>
	/// Verifies that assembly-level grant attributes are found, qualified or not, with or without the suffix.
	/// </summary>
	[Fact]
	public void FindAssemblyGrants_ShouldFindGrantsMadeByAnAssemblyAttribute()
	{
		// Arrange
		CSharpSourceFile file = Source(
			"""
			using System.Runtime.CompilerServices;
			[assembly: InternalsVisibleTo("Probe.Tests")]
			[assembly: System.Runtime.CompilerServices.InternalsVisibleToAttribute("Probe.Other")]
			[assembly: CLSCompliant(true)]
			public class A { }
			""");

		// Act
		IReadOnlyList<string> grants = CorePurityRules.FindAssemblyGrants([file]);

		// Assert
		Assert.Equal(["Probe.Tests", "Probe.Other"], grants);
	}

	/// <summary>
	/// Verifies that a grant whose argument is not a literal is returned as its source text, so that no budget entry matches
	/// it.
	/// </summary>
	[Fact]
	public void FindAssemblyGrants_ShouldReturnTheSourceTextOfAnArgumentThatIsNotALiteral()
	{
		// Arrange
		CSharpSourceFile file = Source(
			"""
			[assembly: System.Runtime.CompilerServices.InternalsVisibleTo(Names.Tests)]
			[assembly: System.Runtime.CompilerServices.InternalsVisibleTo]
			public class A { }
			""");

		// Act
		IReadOnlyList<string> grants = CorePurityRules.FindAssemblyGrants([file]);

		// Assert
		Assert.Equal(["Names.Tests", string.Empty], grants);
	}

	/// <summary>
	/// Control: attributes with another target, no target or another name are not grants; several grants in one list are all
	/// found.
	/// </summary>
	[Fact]
	public void FindAssemblyGrants_ShouldIgnoreAttributesThatAreNotAssemblyLevelGrants()
	{
		// Arrange
		CSharpSourceFile file = Source(
			"""
			using System.Runtime.CompilerServices;
			[module: InternalsVisibleTo("Probe.Module")]
			[InternalsVisibleTo("Probe.NoTarget")]
			[assembly: global::InternalsVisibleTo("Probe.GlobalName")]
			[assembly: Other.InternalsVisibleToThing("Probe.Other")]
			[assembly: InternalsVisibleTo("Probe.First"), InternalsVisibleTo("Probe.Second")]
			[InternalsVisibleTo("Probe.OnAType")]
			public class A { }
			""");

		// Act
		IReadOnlyList<string> grants = CorePurityRules.FindAssemblyGrants([file]);

		// Assert
		Assert.Equal(["Probe.First", "Probe.Second"], grants);
	}

	/// <summary>
	/// Control: a grant written as an assembly attribute item is read like a grant item, so it cannot bypass the budget.
	/// </summary>
	[Fact]
	public void ReadGrants_ShouldFindGrantsMadeByAnAssemblyAttributeItem()
	{
		// Arrange
		XDocument project = XDocument.Parse(
			"""
			<Project Sdk="Microsoft.NET.Sdk">
				<ItemGroup>
					<AssemblyAttribute Include="System.Runtime.CompilerServices.InternalsVisibleTo">
						<_Parameter1>$(AssemblyNamePrefix)Probe.Item$(AssemblyNameSuffix)</_Parameter1>
					</AssemblyAttribute>
					<AssemblyAttribute Include="System.Runtime.CompilerServices.InternalsVisibleToAttribute" _Parameter1="Probe.Attribute" />
					<AssemblyAttribute Include="System.CLSCompliantAttribute">
						<_Parameter1>true</_Parameter1>
					</AssemblyAttribute>
					<AssemblyAttribute Include="System.Runtime.CompilerServices.InternalsVisibleToAttribute" />
				</ItemGroup>
			</Project>
			""");

		// Act
		IReadOnlyList<string> grants = CorePurityRules.ReadGrants(project);

		// Assert
		Assert.Equal(["Probe.Item", "Probe.Attribute"], grants);
	}

	/// <summary>
	/// Control: a grant that is not recorded fails, naming the assembly.
	/// </summary>
	[Fact]
	public void CheckGrants_ForAnExtraGrant_ShouldFailNamingTheAssembly()
	{
		// Arrange
		PurityBudgetEntry[] budget = [new("Probe.Tests", null, "The tests of the core.")];

		// Act
		IReadOnlyList<SourceViolation> violations = CorePurityRules.CheckGrants(["Probe.Tests", "Probe.Extra"], budget);

		// Assert
		SourceViolation violation = Assert.Single(violations);
		Assert.Equal("core-purity grants", violation.Rule);
		Assert.Contains("'Probe.Extra'", violation.Detail, StringComparison.Ordinal);
	}

	/// <summary>
	/// Control: the recorded grants hold nothing for the Acme test package, which extends the core through its public surface alone, and a grant that is seeded for it fails the budget, naming the assembly.
	/// </summary>
	[Fact]
	public void CheckGrants_ForAGrantSeededToTheAcmeTestPackage_ShouldFailNamingTheAssembly()
	{
		// Arrange
		string[] recorded = [.. CorePurityAllowList.Grants.Select(static entry => entry.Name)];

		// Act
		IReadOnlyList<SourceViolation> violations = CorePurityRules.CheckGrants([.. recorded, "NetTiller.Acme.Tests"], CorePurityAllowList.Grants);

		// Assert
		Assert.DoesNotContain(recorded, static name => name.Contains("Acme", StringComparison.Ordinal));
		SourceViolation violation = Assert.Single(violations);
		Assert.Equal("core-purity grants", violation.Rule);
		Assert.Contains("'NetTiller.Acme.Tests'", violation.Detail, StringComparison.Ordinal);
	}

	/// <summary>
	/// Control: a recorded grant that is no longer made fails and asks to remove the entry.
	/// </summary>
	[Fact]
	public void CheckGrants_ForAGrantThatWasWithdrawn_ShouldFailAskingToRemoveTheEntry()
	{
		// Arrange
		PurityBudgetEntry[] budget = [new("Probe.Tests", null, "The tests of the core."), new("Probe.Profiles", "a public check", "Shared checks.")];

		// Act
		IReadOnlyList<SourceViolation> violations = CorePurityRules.CheckGrants(["Probe.Tests"], budget);

		// Assert
		SourceViolation violation = Assert.Single(violations);
		Assert.Contains("'Probe.Profiles'", violation.Detail, StringComparison.Ordinal);
		Assert.Contains("remove the entry", violation.Detail, StringComparison.Ordinal);
	}

	/// <summary>
	/// Control: bad casing, an empty word, a missing reason, a word the matcher does not find as itself, a duplicate and an
	/// excluded word that is also vocabulary each fail.
	/// </summary>
	[Fact]
	public void CheckVocabulary_ForEveryMalformedShape_ShouldFailNamingTheWord()
	{
		// Arrange
		PurityWord[] vocabulary =
		[
			new("Ssh", PurityWordClass.Protocol, "Upper case."),
			new(string.Empty, PurityWordClass.Protocol, "Empty."),
			new("telnet", PurityWordClass.Protocol, " "),
			new("ssh2", PurityWordClass.Protocol, "The matcher finds ssh in it, not the whole word."),
			new("cisco", PurityWordClass.Vendor, "Fine."),
			new("cisco", PurityWordClass.Vendor, "A duplicate."),
			new("ios", PurityWordClass.Vendor, "Also excluded."),
		];
		ExcludedWord[] excluded =
		[
			new("ios", "Looks like vocabulary."),
			new("snmp", string.Empty),
			new("bgp", "Fine."),
		];

		// Act
		IReadOnlyList<SourceViolation> violations = CorePurityRules.CheckVocabulary(vocabulary, excluded);

		// Assert
		Assert.All(violations, static violation => Assert.Equal("core-purity allow-list", violation.Rule));
		Assert.Contains(violations, static violation => violation.File == "Ssh" && violation.Detail.Contains("lower-case", StringComparison.Ordinal));
		Assert.Contains(violations, static violation => violation.File.Length == 0 && violation.Detail.Contains("lower-case", StringComparison.Ordinal));
		Assert.Contains(violations, static violation => violation.File == "telnet" && violation.Detail.Contains("needs a reason", StringComparison.Ordinal));
		Assert.Contains(violations, static violation => violation.File == "ssh2" && violation.Detail.Contains("exactly itself", StringComparison.Ordinal));
		Assert.Contains(violations, static violation => violation.File == "cisco" && violation.Detail.Contains("more than once", StringComparison.Ordinal));
		Assert.Contains(violations, static violation => violation.File == "snmp" && violation.Detail.Contains("excluded word needs a reason", StringComparison.Ordinal));
		Assert.Contains(violations, static violation => violation.File == "ios" && violation.Detail.Contains("also vocabulary", StringComparison.Ordinal));
		Assert.Contains(violations, static violation => violation.File == "ios" && violation.Detail.Contains("more than once", StringComparison.Ordinal));
		Assert.DoesNotContain(violations, static violation => violation.File == "bgp");
	}

	/// <summary>
	/// Control: a well-formed vocabulary and excluded set raise no finding.
	/// </summary>
	[Fact]
	public void CheckVocabulary_ForAWellFormedVocabulary_ShouldPass()
	{
		// Arrange
		PurityWord[] vocabulary = [new("ssh", PurityWordClass.Protocol, "A wire protocol."), new("vrpv8", PurityWordClass.Vendor, "A platform key with a digit.")];
		ExcludedWord[] excluded = [new("snmp", "Generic vocabulary.")];

		// Act
		IReadOnlyList<SourceViolation> violations = CorePurityRules.CheckVocabulary(vocabulary, excluded);

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Control: a duplicate path, a blank or placeholder label, a missing reason, no hits, a path outside the core and a non-
	/// code path each fail.
	/// </summary>
	[Fact]
	public void CheckList_ShouldRejectEveryMalformedEntry()
	{
		// Arrange
		PurityAllowance[] entries =
		[
			new("src/nettiller/Core/Good.cs", 2, "protocol residue", "Why."),
			new("src/nettiller/Core/Good.cs", 2, "protocol residue", "A duplicate path."),
			new("src/nettiller/Core/NoRemover.cs", 1, " ", "Why."),
			new("src/nettiller/Core/Placeholder.cs", 1, CorePurityRules.UNASSIGNED, "Why."),
			new("src/nettiller/Core/NoReason.cs", 1, "protocol residue", string.Empty),
			new("src/nettiller/Core/NoHits.cs", 0, "protocol residue", "Why."),
			new("src/nettiller/Profiles/Outside.cs", 1, "protocol residue", "Why."),
			new("src/nettiller/Core/NotCode.txt", 1, "protocol residue", "Why."),
		];

		// Act
		IReadOnlyList<SourceViolation> violations = CorePurityRules.CheckList(entries);

		// Assert
		string[] files = [.. violations.Select(static violation => violation.File)];
		Assert.Contains("src/nettiller/Core/Good.cs", files);
		Assert.Contains("src/nettiller/Core/NoRemover.cs", files);
		Assert.Contains("src/nettiller/Core/Placeholder.cs", files);
		Assert.Contains("src/nettiller/Core/NoReason.cs", files);
		Assert.Contains("src/nettiller/Core/NoHits.cs", files);
		Assert.Contains("src/nettiller/Profiles/Outside.cs", files);
		Assert.Contains("src/nettiller/Core/NotCode.txt", files);
		Assert.All(violations, static violation => Assert.Equal("core-purity allow-list", violation.Rule));
	}

	/// <summary>
	/// Control: a well-formed allow-list raises no finding.
	/// </summary>
	[Fact]
	public void CheckList_ForAWellFormedList_ShouldPass()
	{
		// Arrange
		PurityAllowance[] entries =
		[
			new("src/nettiller/Core/A.cs", 2, "NetTiller.Protocol.Ssh", "Channel types move to the SSH package."),
			new("src/nettiller/Core/B.cs", 1, "protocol residue", "A protocol-named log row."),
		];

		// Act
		IReadOnlyList<SourceViolation> violations = CorePurityRules.CheckList(entries);

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Control: a blank name, a missing reason, a blank or placeholder label and a duplicate name each fail.
	/// </summary>
	[Fact]
	public void CheckBudgetList_ShouldRejectBlankDuplicatePlaceholderEntries()
	{
		// Arrange
		PurityBudgetEntry[] budget =
		[
			new("Good", null, "Why."),
			new("Good", null, "A duplicate."),
			new(" ", null, "No name."),
			new("NoReason", null, string.Empty),
			new("Placeholder", CorePurityRules.UNASSIGNED, "Why."),
			new("BlankRemover", " ", "Why."),
		];

		// Act
		IReadOnlyList<SourceViolation> violations = CorePurityRules.CheckBudgetList("core-purity folders", budget);

		// Assert
		Assert.Equal(5, violations.Count);
		Assert.All(violations, static violation => Assert.Equal("core-purity folders", violation.Rule));
	}

	/// <summary>
	/// Verifies that the report carries labels over, marks new entries as unassigned, drops clean files and lists the totals
	/// and the difference.
	/// </summary>
	[Fact]
	public void RenderReport_ShouldCarryOverLabelsMarkTheNewEntriesAndListTheTotals()
	{
		// Arrange
		CSharpSourceFile known = Source("public class SshThing { string F = \"cisco_ios\"; }", "Known.cs");
		CSharpSourceFile fresh = Source("public class TelnetThing { }", "Fresh.cs");
		CSharpSourceFile clean = Source("public class Clean { }", "Clean.cs");
		PurityAllowance[] current =
		[
			new("src/nettiller/Core/Known.cs", 5, "NetTiller.Protocol.Ssh", "Carried over."),
			new("src/nettiller/Core/Gone.cs", 1, "protocol residue", "Removed by the change."),
		];

		// Act
		string report = CorePurityRules.RenderReport([known, fresh, clean], current, ["Drivers"], ["Probe.Package"], ["Probe.Tests"]);

		// Assert
		Assert.Contains("new(\"src/nettiller/Core/Known.cs\", 3, \"NetTiller.Protocol.Ssh\", \"Carried over.\"),", report, StringComparison.Ordinal);
		Assert.Contains("new(\"src/nettiller/Core/Fresh.cs\", 1, \"UNASSIGNED\", \"UNASSIGNED\"),", report, StringComparison.Ordinal);
		Assert.DoesNotContain("Clean.cs\", ", report, StringComparison.Ordinal);
		Assert.Contains("files 2, hits 4", report, StringComparison.Ordinal);
		Assert.Contains("vendor 2, protocol 2", report, StringComparison.Ordinal);
		Assert.Contains("src/nettiller/Core/Known.cs: 5 -> 3", report, StringComparison.Ordinal);
		Assert.Contains("src/nettiller/Core/Fresh.cs: new, 1", report, StringComparison.Ordinal);
		Assert.Contains("src/nettiller/Core/Gone.cs: 1 -> removed", report, StringComparison.Ordinal);
		Assert.Contains("Probe.Package", report, StringComparison.Ordinal);
		Assert.Contains("Probe.Tests", report, StringComparison.Ordinal);
	}

	private static CSharpSourceFile Source(string code, string name = "Sample.cs") => CSharpSourceFile.Parse(CORE + name, code);

	/// <summary>
	/// Finds every protocol word in the given files, except in a file whose entry is labelled with the driver project of a
	/// vendor (such a file leaves the core with its vendor).
	/// </summary>
	/// <param name="sources">The parsed files.</param>
	/// <param name="allowances">The allow-list that labels the vendor files.</param>
	/// <returns>One finding per protocol word that no vendor label excuses.</returns>
	private static List<SourceViolation> FindProtocolWordsOutsideVendorFiles(IReadOnlyList<CSharpSourceFile> sources, IReadOnlyList<PurityAllowance> allowances)
	{
		ArgumentNullException.ThrowIfNull(sources);
		ArgumentNullException.ThrowIfNull(allowances);

		Dictionary<string, PurityAllowance> entries = IndexByPath(allowances);
		List<SourceViolation> violations = [];

		foreach (CSharpSourceFile source in sources)
		{
			if (IsVendorFile(entries, source.RelativePath))
			{
				continue;
			}

			foreach (PurityHit hit in CorePurityRules.FindHits(source).Where(static hit => hit.Class == PurityWordClass.Protocol))
			{
				violations.Add(new SourceViolation(source.RelativePath, hit.Line, PROTOCOL_CHECK, $"the protocol word '{hit.Word}' is named here; only a vendor file whose allow-list entry is labelled with its driver project may name one"));
			}
		}

		return violations;
	}

	/// <summary>
	/// Counts the protocol words that the files excused by a vendor label still hold, so that a test can pin them: the count of
	/// the entry itself covers vendor and protocol words together and cannot tell a swapped word.
	/// </summary>
	/// <param name="sources">The parsed files.</param>
	/// <param name="allowances">The allow-list that labels the vendor files.</param>
	/// <returns>
	/// One row per file below the core folder and protocol word, with the number of hits, ordered by path and then by word; files
	/// without an excusing label and files without a protocol word contribute no row.
	/// </returns>
	private static List<(string Path, string Word, int Count)> FindExcusedProtocolHits(IReadOnlyList<CSharpSourceFile> sources, IReadOnlyList<PurityAllowance> allowances)
	{
		ArgumentNullException.ThrowIfNull(sources);
		ArgumentNullException.ThrowIfNull(allowances);

		Dictionary<string, PurityAllowance> entries = IndexByPath(allowances);
		List<(string Path, string Word, int Count)> excused = [];

		foreach (CSharpSourceFile source in sources.OrderBy(static source => source.RelativePath, StringComparer.Ordinal))
		{
			if (!IsVendorFile(entries, source.RelativePath))
			{
				continue;
			}

			IEnumerable<IGrouping<string, PurityHit>> words = CorePurityRules.FindHits(source)
				.Where(static hit => hit.Class == PurityWordClass.Protocol)
				.GroupBy(static hit => hit.Word, StringComparer.Ordinal)
				.OrderBy(static group => group.Key, StringComparer.Ordinal);

			foreach (IGrouping<string, PurityHit> word in words)
			{
				excused.Add((source.RelativePath[CORE.Length..], word.Key, word.Count()));
			}
		}

		return excused;
	}

	private static string DescribeProtocolHits(IEnumerable<(string Path, string Word, int Count)> hits) =>
		string.Join(", ", hits.Select(static hit => $"{hit.Path} {hit.Word} x{hit.Count.ToString(CultureInfo.InvariantCulture)}"));

	private static Dictionary<string, PurityAllowance> IndexByPath(IReadOnlyList<PurityAllowance> allowances)
	{
		Dictionary<string, PurityAllowance> entries = new(StringComparer.Ordinal);

		foreach (PurityAllowance allowance in allowances)
		{
			entries.TryAdd(allowance.Path, allowance);
		}

		return entries;
	}

	private static bool IsVendorFile(Dictionary<string, PurityAllowance> entries, string path) =>
		entries.TryGetValue(path, out PurityAllowance? entry) && entry.Remover.StartsWith(VENDOR_PROJECT_PREFIX, StringComparison.Ordinal);

	private static IReadOnlyList<CSharpSourceFile> LoadCoreSources(string root) =>
	[
		.. RepositoryFiles.Enumerate(root, CorePurityRules.SCAN_ROOT)
			.Where(static path => path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
			.Select(path => CSharpSourceFile.Load(root, path)),
	];

	private static ImmutableArray<string> ReadDeclaredPackages(string root) =>
		NetTillerStandaloneRules.LoadManifest(Path.Combine(root, CorePurityRules.PROJECT_FILE.Replace('/', Path.DirectorySeparatorChar))).PackageReferences;

	private static List<string> ReadDeclaredGrants(string root, IReadOnlyList<CSharpSourceFile> sources)
	{
		string projectFile = Path.Combine(root, CorePurityRules.PROJECT_FILE.Replace('/', Path.DirectorySeparatorChar));
		string buildFolder = Path.Combine(Path.GetDirectoryName(projectFile)!, "build");
		List<string> grants = [.. CorePurityRules.ReadGrants(XDocument.Load(projectFile))];

		if (Directory.Exists(buildFolder))
		{
			foreach (string file in Directory.EnumerateFiles(buildFolder, "*.props").Concat(Directory.EnumerateFiles(buildFolder, "*.targets")))
			{
				grants.AddRange(CorePurityRules.ReadGrants(XDocument.Load(file)));
			}
		}

		grants.AddRange(CorePurityRules.FindAssemblyGrants(sources));
		return grants;
	}
}
