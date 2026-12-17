// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

public partial class CorePurityRuleTests
{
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
}
