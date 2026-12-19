// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

public partial class CorePurityRuleTests
{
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
	[InlineData("public class A { string F = \"gnoi\"; }", "gnoi")]
	[InlineData("public class GrpcThing { }", "grpc")]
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
}
