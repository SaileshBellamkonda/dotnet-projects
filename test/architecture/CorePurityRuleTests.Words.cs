// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

public partial class CorePurityRuleTests
{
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
	[InlineData("GrpcThing and GNOI", "grpc,gnoi")]
	[InlineData("DeviceChannelProvider", "")]
	[InlineData("DeviceChannelKind.Forward", "")]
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
}
