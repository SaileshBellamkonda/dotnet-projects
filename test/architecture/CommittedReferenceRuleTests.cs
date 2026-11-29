// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// Enforces the committed-content boundary: every tracked file must stand on its own for a reader who has only the
/// repository, so none may link to, cite or depend on git-ignored or out-of-repo content, none may carry identifiers from
/// local plans, and every relative Markdown link must resolve to a tracked file or directory.
/// </summary>
/// <remarks>
/// <para>
/// The whole-tree test scans the output of <c>git ls-files</c>, never the disk, so local ignored files and the nested
/// worktrees under a hidden tool folder can neither trigger nor mask a finding. The probes below run the same
/// <see cref="CommittedReferenceRules.Scan"/> over plain strings: one positive probe per rule proves each pattern still
/// matches, and the negative probes prove that ordinary device, lab and protocol tokens (<c>R1</c>, <c>L2</c>,
/// <c>VLAN 10</c>, <c>M5</c> alone) are not mistaken for plan identifiers, so a rule that silently stopped matching, or one
/// that grew too broad, turns the suite red instead of passing vacuously.
/// </para>
/// <para>
/// The rule is documented in docs/dev/development-process.md under "Committed-content boundaries", which also lists the
/// exemptions the explicit table in <see cref="CommittedReferenceRules.Exemptions"/> implements.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public class CommittedReferenceRuleTests
{
	private const string PROBE_PATH = "docs/probe.md";

	private const string ANCHORED_PAGE =
		"# Title\r\n\n## Dependency & layering conventions\n## 7.3 Linux `sudo` and `RunningConfigCommand`\n## 8. Contracts — no implementation yet\n" +
		"## Repeat\n## Repeat\n```\n## Fenced\n```\n## 📚 Books\n### [Linked](other.md) *heading* ##\n## Some_name and _emphasis_\n<a id=\"explicit\"></a>\n";

	/// <summary>
	/// A small tracked tree whose <c>docs/guide.md</c> can be read, for resolving the anchors in the probes.
	/// </summary>
	private static readonly TrackedPaths _anchoredTree = new(
		["docs/guide.md", "docs/probe.md", "docs/img/logo.png"],
		static path => path == "docs/guide.md" ? ANCHORED_PAGE : null);

	/// <summary>
	/// A small tracked tree for resolving the links in the probes: three Markdown files, an image and a source file.
	/// </summary>
	private static readonly TrackedPaths _syntheticTree = new(
	[
		"README.md",
		"docs/guide.md",
		"docs/sub/page.md",
		"docs/img/logo.png",
		"src/app/App.cs",
	]);

	/// <summary>
	/// Verifies that no tracked text file links to, cites or depends on git-ignored or out-of-repo content, carries a plan
	/// identifier, holds a relative Markdown link whose target is not a tracked file or directory, or names a documentation
	/// page that is not tracked.
	/// </summary>
	[Fact]
	public void TrackedFiles_ShouldNotReferenceIgnoredOrOutOfRepoContent()
	{
		// Arrange
		string repositoryRoot = ProjectReferenceGraph.Instance.RepositoryRoot;

		// Act
		List<string> violations = [.. CommittedReferenceRules.FindViolations(repositoryRoot).Select(static violation => violation.Format())];

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Committed files referencing ignored, out-of-repo or local-plan content", violations));
	}

	/// <summary>
	/// Verifies that every row of the exemption table matches at least one tracked file. An exemption that outlives its files
	/// would silently widen the rule for whatever is later added under that glob.
	/// </summary>
	[Fact]
	public void Exemptions_ShouldEachMatchAtLeastOneTrackedFile()
	{
		// Arrange
		TrackedPaths tracked = CommittedReferenceRules.GetTrackedFiles(ProjectReferenceGraph.Instance.RepositoryRoot).Paths;

		// Act
		List<string> stale = CommittedReferenceRules.FindStaleExemptions(tracked);

		// Assert
		Assert.True(stale.Count == 0, ViolationMessage.Describe("Stale committed-reference exemptions", stale));
	}

	/// <summary>
	/// Verifies that every exemption carries a one-sentence reason and a non-empty rule set, and that no glob appears twice.
	/// </summary>
	[Fact]
	public void Exemptions_ShouldEachCarryARuleSetAndASingleSentenceReason()
	{
		// Arrange
		ImmutableArray<CommittedReferenceExemption> exemptions = CommittedReferenceRules.Exemptions;

		// Act
		List<string> violations =
		[
			.. exemptions
				.Where(static exemption => exemption.Rules.IsDefaultOrEmpty)
				.Select(static exemption => $"{exemption.PathGlob} exempts no rule"),
			.. exemptions
				.Where(static exemption => !exemption.Reason.EndsWith('.') || exemption.Reason.Count(static character => character == '.') != 1)
				.Select(static exemption => $"{exemption.PathGlob} needs a reason of exactly one sentence"),
			.. exemptions
				.GroupBy(static exemption => exemption.PathGlob, StringComparer.Ordinal)
				.Where(static group => group.Count() > 1)
				.Select(static group => $"{group.Key} appears more than once"),
		];

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Malformed committed-reference exemptions", violations));
	}

	/// <summary>
	/// Verifies that the stale-exemption check flags a glob that matches no tracked file and leaves a matching one alone.
	/// </summary>
	[Fact]
	public void FindStaleExemptions_WithAGlobThatMatchesNothing_ShouldFlagOnlyThatGlob()
	{
		// Arrange
		CommittedReferenceExemption live = new("docs/**", [CommittedReferenceRule.IgnoredLocalPath], "It matches the guide.");
		CommittedReferenceExemption stale = new("no/such/**", [CommittedReferenceRule.IgnoredLocalPath], "It matches nothing.");

		// Act
		List<string> result = CommittedReferenceRules.FindStaleExemptions(_syntheticTree, [live, stale]);

		// Assert
		string message = Assert.Single(result);
		Assert.Contains("no/such/**", message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the file list comes from git rather than the disk: the repository's own anchor files are listed, and
	/// nothing from the ignored local folders is, even though the worktrees folder can exist on disk.
	/// </summary>
	[Fact]
	public void GetTrackedFiles_ShouldListTrackedFilesAndNeverIgnoredLocalFolders()
	{
		// Arrange
		string repositoryRoot = ProjectReferenceGraph.Instance.RepositoryRoot;

		// Act
		TrackedFiles tracked = CommittedReferenceRules.GetTrackedFiles(repositoryRoot);

		// Assert
		Assert.Contains(ProjectReferenceGraph.SOLUTION_FILE_NAME, tracked.Paths.Files);
		Assert.Contains("CLAUDE.md", tracked.Paths.Files);
		Assert.Contains("CLAUDE.md", tracked.Scannable);
		Assert.DoesNotContain(tracked.Paths.Files, static path => path.StartsWith(".claude/worktrees/", StringComparison.Ordinal));
		Assert.DoesNotContain(tracked.Paths.Files, static path => path.Contains("/bin/Release/", StringComparison.Ordinal));
		Assert.All(tracked.Scannable, path => Assert.Contains(path, tracked.Paths.Files));
	}

	/// <summary>
	/// Verifies, in a throwaway git repository, which files the whole-tree scan reads: tracked text files and an intent-to-add
	/// file are scanned; an untracked file, a binary file, an oversized file and a symbolic link are not, although each of them
	/// holds text that would violate rule 2 if it were read. Every tracked file, scanned or not, is still a valid link target.
	/// </summary>
	[Fact]
	public void FindViolations_InAGitRepository_ShouldScanOnlyTrackedTextFilesOfAcceptableSize()
	{
		// Arrange
		const string VIOLATION = "see /home/alice/x\n";
		string root = Path.Combine(Path.GetTempPath(), "committed-refs-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(root);

		try
		{
			CommittedReferenceRules.RunGit(root, "init", "--quiet");
			File.WriteAllText(Path.Combine(root, "tracked.txt"), VIOLATION);
			File.WriteAllText(Path.Combine(root, "added-later.txt"), VIOLATION);
			File.WriteAllText(Path.Combine(root, "untracked.txt"), VIOLATION);
			File.WriteAllBytes(Path.Combine(root, "binary.bin"), [.. Encoding.UTF8.GetBytes(VIOLATION), 0, 1, 2]);
			File.WriteAllText(Path.Combine(root, "huge.txt"), new string('a', 3 * 1024 * 1024) + VIOLATION);
			File.WriteAllText(Path.Combine(root, "links.md"), "[binary](binary.bin) [huge](huge.txt) [missing](missing.txt)\n");
			string[] tracked = ["tracked.txt", "binary.bin", "huge.txt", "links.md"];

			if (!OperatingSystem.IsWindows())
			{
				File.CreateSymbolicLink(Path.Combine(root, "link.txt"), "tracked.txt");
				tracked = [.. tracked, "link.txt"];
			}

			CommittedReferenceRules.RunGit(root, ["add", .. tracked]);
			CommittedReferenceRules.RunGit(root, "add", "--intent-to-add", "added-later.txt");

			// Act
			IReadOnlyList<CommittedReferenceViolation> violations = CommittedReferenceRules.FindViolations(root);
			TrackedFiles files = CommittedReferenceRules.GetTrackedFiles(root);

			// Assert
			Assert.Equal(
				["added-later.txt:OutOfRepoPath", "links.md:BrokenMarkdownLink", "tracked.txt:OutOfRepoPath"],
				violations.Select(static violation => $"{violation.FilePath}:{violation.Rule}").Order(StringComparer.Ordinal));
			Assert.Contains("binary.bin", files.Paths.Files);
			Assert.Contains("huge.txt", files.Paths.Files);
			Assert.DoesNotContain("untracked.txt", files.Paths.Files);
			Assert.DoesNotContain("binary.bin", files.Scannable);
			Assert.DoesNotContain("huge.txt", files.Scannable);
			Assert.DoesNotContain("link.txt", files.Scannable);
		}
		finally
		{
			DeleteDirectory(root);
		}
	}

	/// <summary>
	/// Verifies that the exemption for the scan's own sources is needed and effective: the real source files hold the patterns
	/// they detect, so they violate the rules when scanned as an ordinary file, and report nothing under their own path.
	/// </summary>
	[Fact]
	public void Scan_WithTheScansOwnSources_ShouldReportNothingOnlyBecauseTheyAreExempt()
	{
		// Arrange
		string directory = Path.Combine(ProjectReferenceGraph.Instance.RepositoryRoot, "test", "architecture");
		string[] sources = ["CommittedReferenceRules.cs", "CommittedReferenceRuleTests.cs"];

		foreach (string source in sources)
		{
			string text = File.ReadAllText(Path.Combine(directory, source));

			// Act
			IReadOnlyList<CommittedReferenceViolation> underItsOwnPath = CommittedReferenceRules.Scan($"test/architecture/{source}", text, _syntheticTree);
			IReadOnlyList<CommittedReferenceViolation> underAnOrdinaryPath = CommittedReferenceRules.Scan($"src/foundation/{source}", text, _syntheticTree);

			// Assert
			Assert.Empty(underItsOwnPath);
			Assert.NotEmpty(underAnOrdinaryPath);
		}
	}

	/// <summary>
	/// Positive probes, one per rule: each string must produce a violation of exactly the rule the probe stands for, so a probe
	/// cannot pass because a different rule happened to match.
	/// </summary>
	/// <param name="text">The probe text.</param>
	/// <param name="expectedRule">The number of the rule the probe is meant to trip (1 to 5).</param>
	[Theory]
	[InlineData("see .claude/plans/x.md", 1)]
	[InlineData("/home/alice/x", 2)]
	[InlineData(@"C:\Users\bob\x", 2)]
	[InlineData("../dotnet-projects-v1/x", 2)]
	[InlineData("src/core/NetTiller/x.cs", 3)]
	[InlineData("decision D23", 4)]
	[InlineData("ledger L37", 4)]
	[InlineData("mandate M5", 4)]
	[InlineData("work package R1.0a", 4)]
	[InlineData("M5j-2b", 4)]
	[InlineData("Phase 2A", 4)]
	[InlineData("decision U23", 4)]
	[InlineData("see T4.9.3", 4)]
	[InlineData("0001-example-plan", 4)]
	[InlineData("plans/v9/README.md", 4)]
	[InlineData("[x](missing.md)", 5)]
	public void Scan_WithAProbeOfARule_ShouldReportOnlyThatRule(string text, int expectedRule)
	{
		// Arrange
		CommittedReferenceRule expected = (CommittedReferenceRule)expectedRule;

		// Act
		IReadOnlyList<CommittedReferenceViolation> violations = CommittedReferenceRules.Scan(PROBE_PATH, text, _syntheticTree);

		// Assert
		Assert.NotEmpty(violations);
		Assert.All(violations, violation => Assert.Equal(expected, violation.Rule));
	}

	/// <summary>
	/// Further positive probes for the patterns the first set does not reach: every alternative of every rule is exercised
	/// at least once.
	/// </summary>
	/// <param name="text">The probe text.</param>
	/// <param name="expectedRule">The number of the rule the probe is meant to trip (1 to 5).</param>
	[Theory]
	[InlineData("see .claude/memory/notes.md", 1)]
	[InlineData("under .claude/worktrees/lane", 1)]
	[InlineData("per STATUS.md", 1)]
	[InlineData("write to TestResults/out.xml", 1)]
	[InlineData("/Users/carol/src", 2)]
	[InlineData("/tmp/claude-1000/scratch", 2)]
	[InlineData("test/integration/Foo.cs", 3)]
	[InlineData("see test/dom/Model/x.cs", 3)]
	[InlineData("src/ifx/Bus/x.cs", 3)]
	[InlineData("Decision 12", 4)]
	[InlineData("a Work package", 4)]
	[InlineData("milestone M7a landed", 4)]
	[InlineData("0006-example", 4)]
	[InlineData("see T6.B2.4", 4)]
	[InlineData("0007-example", 4)]
	[InlineData("0009-example", 4)]
	[InlineData("0010-example-plan", 4)]
	[InlineData("0011-example", 4)]
	[InlineData("0012-example-plan", 4)]
	[InlineData("0013-example", 4)]
	[InlineData("0014-example", 4)]
	[InlineData("0015-example", 4)]
	[InlineData("0016-abc", 4)]
	[InlineData("0017-abc", 4)]
	[InlineData("see T7.3.2", 4)]
	[InlineData("see T10.4.4", 4)]
	[InlineData("see T12.1.1", 4)]
	[InlineData("see T15.2.3", 4)]
	[InlineData("T16.1.1", 4)]
	[InlineData("T17.1.1", 4)]
	[InlineData("plans/v4/groups/notes.md", 4)]
	[InlineData("see G01.1", 4)]
	[InlineData("see G45.12", 4)]
	[InlineData("G01-setup", 4)]
	[InlineData("under G23-example-folder", 4)]
	public void Scan_WithEveryAlternativeOfARule_ShouldReportOnlyThatRule(string text, int expectedRule)
	{
		// Arrange
		CommittedReferenceRule expected = (CommittedReferenceRule)expectedRule;

		// Act
		IReadOnlyList<CommittedReferenceViolation> violations = CommittedReferenceRules.Scan(PROBE_PATH, text, _syntheticTree);

		// Assert
		Assert.NotEmpty(violations);
		Assert.All(violations, violation => Assert.Equal(expected, violation.Rule));
	}

	/// <summary>
	/// Negative probes: ordinary device, lab, protocol and path tokens, a numeric format specifier (a bare letter with two digits
	/// used as a .NET format string), and identifiers just outside the covered range (the next plan-folder or task-id number, and
	/// malformed group keys or folders: too few or too many digits, a prefixed letter, an underscore separator) that resemble a
	/// plan identifier or an out-of-bounds path but are not one.
	/// </summary>
	/// <param name="text">The text that must not be flagged.</param>
	[Theory]
	[InlineData("router R1")]
	[InlineData("VLAN 10")]
	[InlineData("interface L2")]
	[InlineData("model M5")]
	[InlineData("Phase 1 of the TCP handshake")]
	[InlineData("~/.nuget/packages")]
	[InlineData("~/src/ntc-templates")]
	[InlineData("NTC_TEMPLATES_TESTS_DIR")]
	[InlineData("copy the SAP binaries into build/ref/")]
	[InlineData("dotnet run -- --templates ~/src/ntc-templates")]
	[InlineData("D3 bus")]
	[InlineData("M5 and M6 are the line cards")]
	[InlineData("Phase 2 of 3")]
	[InlineData("a decision tree")]
	[InlineData("a ledger of accounts")]
	[InlineData("the mandate of the review")]
	[InlineData("the packaged work")]
	[InlineData("T1 timer expires")]
	[InlineData("version 1.2.3")]
	[InlineData("/homepage")]
	[InlineData("0018-abc")]
	[InlineData("0000-abc")]
	[InlineData("T18.1.1")]
	[InlineData("T0.1.1")]
	[InlineData("number.ToString(\"G17\", CultureInfo.InvariantCulture)")]
	[InlineData("G1.1")]
	[InlineData("G100.1")]
	[InlineData("AG01.1")]
	[InlineData("G1-setup")]
	[InlineData("G100-setup")]
	[InlineData("G01_setup")]
	[InlineData("dotnet-projects-v2")]
	[InlineData("src/foundation/Http/Client.cs")]
	[InlineData("test/architecture/x.cs")]
	[InlineData("docs/guide.md#dependency--layering-conventions")]
	public void Scan_WithAnOrdinaryToken_ShouldReportNothing(string text)
	{
		// Arrange & Act
		IReadOnlyList<CommittedReferenceViolation> violations = CommittedReferenceRules.Scan(PROBE_PATH, text, _syntheticTree);

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Rule 5 negative probes: links that resolve, or that the rule deliberately leaves alone (anchors, external URLs, links
	/// inside code), produce no violation.
	/// </summary>
	/// <param name="text">The Markdown text, scanned as <c>docs/probe.md</c> against the synthetic tracked tree.</param>
	[Theory]
	[InlineData("## Anchor\n[a](#anchor)")]
	[InlineData("[a](https://example.com/x)")]
	[InlineData("[a](http://example.com)")]
	[InlineData("[a](mailto:someone@example.com)")]
	[InlineData("[a](guide.md)")]
	[InlineData("[a](guide.md#section)")]
	[InlineData("[a](./guide.md?plain=1)")]
	[InlineData("[a](../README.md)")]
	[InlineData("[a](..)")]
	[InlineData("[a](sub/)")]
	[InlineData("[a](sub)")]
	[InlineData("[a](/docs/guide.md)")]
	[InlineData("[a](guide.md \"A title\")")]
	[InlineData("[a](<sub/page.md>)")]
	[InlineData("[a](%67uide.md)")]
	[InlineData("![logo](img/logo.png)")]
	[InlineData("[ref]: guide.md")]
	[InlineData("[ref]: <sub/page.md> \"A title\"")]
	[InlineData("[^1]: a footnote with several words")]
	[InlineData("`[a](missing.md)`")]
	[InlineData("```\n[a](missing.md)\n```")]
	[InlineData("~~~md\n[a](missing.md)\n~~~\n[b](guide.md)")]
	[InlineData("````\n```\n[a](missing.md)\n```\n````")]
	public void Scan_WithALinkThatResolvesOrIsNotChecked_ShouldReportNothing(string text)
	{
		// Arrange & Act
		IReadOnlyList<CommittedReferenceViolation> violations = CommittedReferenceRules.Scan(PROBE_PATH, text, _syntheticTree);

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Rule 5 positive probes: relative links whose target is not a tracked file or a directory of tracked files, including a
	/// target that is only a string prefix of a tracked name and one that climbs out of the repository.
	/// </summary>
	/// <param name="text">The Markdown text, scanned as <c>docs/probe.md</c> against the synthetic tracked tree.</param>
	[Theory]
	[InlineData("[a](missing.md)")]
	[InlineData("[a](guid)")]
	[InlineData("[a](gui)")]
	[InlineData("[a](../../outside.md)")]
	[InlineData("[ref]: nowhere.md")]
	[InlineData("[a](docs/guide.md)")]
	[InlineData("[a](guide.md/extra)")]
	[InlineData("text\n\n![img](img/absent.png)")]
	[InlineData("[a](sub\\page.md)")]
	public void Scan_WithALinkThatDoesNotResolve_ShouldReportABrokenLink(string text)
	{
		// Arrange & Act
		IReadOnlyList<CommittedReferenceViolation> violations = CommittedReferenceRules.Scan(PROBE_PATH, text, _syntheticTree);

		// Assert
		Assert.NotEmpty(violations);
		Assert.All(violations, violation => Assert.Equal(CommittedReferenceRule.BrokenMarkdownLink, violation.Rule));
	}

	/// <summary>
	/// Rule 5 anchor probes that hold: headings with punctuation, numbers, code, emoji and links, a repeated heading, an HTML
	/// anchor, an anchor on the linking page itself, and the anchors the rule leaves alone.
	/// </summary>
	/// <param name="text">The Markdown text, scanned as <c>docs/probe.md</c> against the anchored tree.</param>
	[Theory]
	[InlineData("[a](guide.md#title)")]
	[InlineData("[a](guide.md#dependency--layering-conventions)")]
	[InlineData("[a](guide.md#73-linux-sudo-and-runningconfigcommand)")]
	[InlineData("[a](guide.md#8-contracts--no-implementation-yet)")]
	[InlineData("[a](guide.md#repeat) [b](guide.md#repeat-1)")]
	[InlineData("[a](guide.md#-books)")]
	[InlineData("[a](guide.md#linked-heading)")]
	[InlineData("[a](guide.md#some_name-and-emphasis)")]
	[InlineData("[a](guide.md#explicit)")]
	[InlineData("## A & B\n[a](#a--b)")]
	[InlineData("> ## Quoted\n[a](#quoted)")]
	[InlineData("[a](guide.md?plain=1#L3)")]
	[InlineData("[a](img/logo.png#anything)")]
	[InlineData("[a](guide.md#)")]
	public void Scan_WithAnAnchorThatResolves_ShouldReportNothing(string text)
	{
		// Arrange & Act
		IReadOnlyList<CommittedReferenceViolation> violations = CommittedReferenceRules.Scan(PROBE_PATH, text, _anchoredTree);

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Rule 5 anchor probes that do not hold: no such heading, a repeat that does not exist, a heading inside a code fence and
	/// an anchor in the wrong case.
	/// </summary>
	/// <param name="text">The Markdown text, scanned as <c>docs/probe.md</c> against the anchored tree.</param>
	[Theory]
	[InlineData("[a](guide.md#missing)")]
	[InlineData("[a](guide.md#repeat-2)")]
	[InlineData("[a](guide.md#fenced)")]
	[InlineData("[a](guide.md#Title)")]
	[InlineData("[a](#missing)")]
	[InlineData("```\n## Hidden\n```\n[a](#hidden)")]
	public void Scan_WithAnAnchorThatNamesNoHeading_ShouldReportABrokenLink(string text)
	{
		// Arrange & Act
		CommittedReferenceViolation violation = Assert.Single(CommittedReferenceRules.Scan(PROBE_PATH, text, _anchoredTree));

		// Assert
		Assert.Equal(CommittedReferenceRule.BrokenMarkdownLink, violation.Rule);
	}

	/// <summary>
	/// Verifies that rule 5 applies to Markdown files only: the same text in a source file is not a link.
	/// </summary>
	[Fact]
	public void Scan_WithLinkSyntaxInANonMarkdownFile_ShouldNotCheckLinks()
	{
		// Arrange & Act
		IReadOnlyList<CommittedReferenceViolation> violations = CommittedReferenceRules.Scan("src/app/App.cs", "// see [x](missing.md)", _syntheticTree);

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Rule 6 negative probes: a tracked page, with or without an anchor, directly or behind this repository's own URL, and
	/// the paths the rule deliberately leaves alone (another host or repository, or a folder of the same name further down).
	/// </summary>
	/// <param name="text">The source text, scanned as <c>src/app/App.cs</c> against the synthetic tracked tree.</param>
	[Theory]
	[InlineData("see docs/guide.md.")]
	[InlineData("// docs/sub/page.md#a-heading")]
	[InlineData("`docs/guide.md`")]
	[InlineData("https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/guide.md#x")]
	[InlineData("https://github.com/SaileshBellamkonda/dotnet-projects/tree/main/docs/sub/page.md")]
	[InlineData("https://example.com/docs/missing.md")]
	[InlineData("https://github.com/other/repository/blob/main/docs/missing.md")]
	[InlineData("src/app/docs/missing.md")]
	[InlineData("mydocs/missing.md and docs/missing.mdx")]
	[InlineData("every docs/**/*.md file and docs/<page>.md")]
	public void Scan_WithADocumentationPathThatResolvesOrIsNotChecked_ShouldReportNothing(string text)
	{
		// Arrange & Act
		IReadOnlyList<CommittedReferenceViolation> violations = CommittedReferenceRules.Scan("src/app/App.cs", text, _syntheticTree);

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Rule 6 positive probes: a documentation path that names no tracked file, in any text file.
	/// </summary>
	/// <param name="text">The source text, scanned as <c>src/app/App.cs</c> against the synthetic tracked tree.</param>
	/// <param name="expectedMatch">The path the violation must report.</param>
	[Theory]
	[InlineData("see docs/missing.md", "docs/missing.md")]
	[InlineData("docs/missing.md#a-heading", "docs/missing.md")]
	[InlineData("(docs/gui.md)", "docs/gui.md")]
	[InlineData("\"docs/sub/other.md\"", "docs/sub/other.md")]
	[InlineData("https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/missing.md#x", "docs/missing.md")]
	[InlineData("https://github.com/SaileshBellamkonda/dotnet-projects/tree/main/docs/sub/missing.md", "docs/sub/missing.md")]
	public void Scan_WithADocumentationPathThatNamesNoTrackedFile_ShouldReportIt(string text, string expectedMatch)
	{
		// Arrange & Act
		CommittedReferenceViolation violation = Assert.Single(CommittedReferenceRules.Scan("src/app/App.cs", text, _syntheticTree));

		// Assert
		Assert.Equal(CommittedReferenceRule.DanglingDocPath, violation.Rule);
		Assert.Equal(expectedMatch, violation.Match);
	}

	/// <summary>
	/// Verifies that a violation reports the one-based line of the match whatever the line endings, and a link target as written.
	/// </summary>
	[Fact]
	public void Scan_WithSeveralMatches_ShouldReportEachOneBasedLineInOrder()
	{
		// Arrange
		const string TEXT = "first\r\nsecond /home/alice/x\r\nthird [x](missing.md)\r\n.claude/plans/y\r\n";

		// Act
		IReadOnlyList<CommittedReferenceViolation> violations = CommittedReferenceRules.Scan(PROBE_PATH, TEXT, _syntheticTree);

		// Assert
		Assert.Equal([2, 3, 4], violations.Select(static violation => violation.Line));
		Assert.Equal(
			[CommittedReferenceRule.OutOfRepoPath, CommittedReferenceRule.BrokenMarkdownLink, CommittedReferenceRule.IgnoredLocalPath],
			violations.Select(static violation => violation.Rule));
		Assert.Equal("missing.md", violations[1].Match);
	}

	/// <summary>
	/// Verifies that the failure text names the file, line, rule and reason, so a red test is a work list.
	/// </summary>
	[Fact]
	public void Format_ShouldNameTheFileLineRuleMatchAndReason()
	{
		// Arrange
		CommittedReferenceViolation violation = Assert.Single(CommittedReferenceRules.Scan(PROBE_PATH, "x\n/home/alice/x", _syntheticTree));

		// Act
		string text = violation.Format();

		// Assert
		Assert.StartsWith("docs/probe.md:2: OutOfRepoPath '/home/a'", text, StringComparison.Ordinal);
		Assert.Contains("outside the repository", text, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies the exemption table: a file on the table is excused from exactly the rules its row names.
	/// </summary>
	/// <param name="relativePath">The tracked path the text is scanned as.</param>
	/// <param name="text">Text that would violate one or more rules in an ordinary file.</param>
	[Theory]
	[InlineData(".gitignore", ".claude/plans/\nTestResults/\n/home/alice\ndecision D23\n[x](missing.md)")]
	[InlineData(".claude/settings.json", "Read(/.claude/plans/**)")]
	[InlineData("CLAUDE.md", "see .claude/plans/x.md and .claude/memory/")]
	[InlineData("docs/dev/development-process.md", "`.claude/plans/`, `C:\\Users\\<user>\\...`, `src/core/...`, `test/integration/...`")]
	[InlineData("test/architecture/CommittedReferenceRules.cs", "/home/alice .claude/plans/ src/core/ decision D23")]
	[InlineData("test/architecture/CommittedReferenceRuleTests.cs", "/home/alice .claude/plans/ src/core/ decision D23")]
	[InlineData("test/nettiller/Core/TestDoubles/NokiaSrlCaptures.cs", "'/home/admin/.srlinuxrc' src/core/ M5j-2b")]
	[InlineData("test/nettiller/Templates/TextExtract/Fixtures/tests/a.raw", "/home/admin and /Users/admin and decision D23")]
	[InlineData("src/nettiller/Drivers/Cisco/templates/a.textextract", "/home/admin and test/integration/ and M5j-2b")]
	[InlineData("test/architecture/ThirdPartyNoticeRuleTests.cs", "docs/missing.md")]
	public void Scan_WithAnExemptFile_ShouldReportNothing(string relativePath, string text)
	{
		// Arrange & Act
		IReadOnlyList<CommittedReferenceViolation> violations = CommittedReferenceRules.Scan(relativePath, text, _syntheticTree);

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Verifies that an exemption is narrow: the same files are still held to every rule their row does not name, and
	/// look-alike paths are not exempt.
	/// </summary>
	/// <param name="relativePath">The tracked path the text is scanned as.</param>
	/// <param name="text">Text that violates the rule in <paramref name="expectedRule"/>.</param>
	/// <param name="expectedRule">The number of the rule that must still fire (1 to 6).</param>
	[Theory]
	[InlineData("CLAUDE.md", "/home/alice/x", 2)]
	[InlineData("CLAUDE.md", "decision D23", 4)]
	[InlineData("docs/dev/development-process.md", "decision D23", 4)]
	[InlineData("docs/dev/development-process.md", "[x](missing.md)", 5)]
	[InlineData(".claude/settings.json", "/home/alice/x", 2)]
	[InlineData("src/.gitignore", ".claude/plans/", 1)]
	[InlineData("test/nettiller/Core/TestDoubles/NokiaSrlCaptures.cs", "see .claude/plans/x.md", 1)]
	[InlineData("test/nettiller/Templates/TextExtract/Fixtures/tests/a.raw", ".claude/memory/x", 1)]
	[InlineData("src/foundation/Http/Client.cs", "/home/alice/x", 2)]
	[InlineData("test/architecture/OtherTests.cs", "/home/alice/x", 2)]
	[InlineData("test/nettiller/Core/TestDoubles/Captures.txt", "/home/admin", 2)]
	[InlineData("test/architecture/ThirdPartyNoticeRuleTests.cs", "/home/alice/x", 2)]
	[InlineData("test/architecture/OtherTests.cs", "docs/missing.md", 6)]
	public void Scan_WithAnExemptionThatDoesNotCoverTheRule_ShouldStillReportIt(string relativePath, string text, int expectedRule)
	{
		// Arrange
		CommittedReferenceRule expected = (CommittedReferenceRule)expectedRule;

		// Act
		IReadOnlyList<CommittedReferenceViolation> violations = CommittedReferenceRules.Scan(relativePath, text, _syntheticTree);

		// Assert
		Assert.NotEmpty(violations);
		Assert.All(violations, violation => Assert.Equal(expected, violation.Rule));
	}

	/// <summary>
	/// Verifies the glob dialect the exemption table uses: <c>*</c> stays within a folder, <c>**</c> crosses folders, a
	/// <c>**/</c> may match no folder, and the whole path must match.
	/// </summary>
	/// <param name="glob">The glob.</param>
	/// <param name="path">The path.</param>
	/// <param name="expected">Whether the glob matches the path.</param>
	[Theory]
	[InlineData("test/nettiller/**/*Captures.cs", "test/nettiller/Core/TestDoubles/NokiaSrlCaptures.cs", true)]
	[InlineData("test/nettiller/**/*Captures.cs", "test/nettiller/NokiaSrlCaptures.cs", true)]
	[InlineData("test/nettiller/**/*Captures.cs", "test/nettiller/Core/Captures.txt", false)]
	[InlineData("test/nettiller/**/*Captures.cs", "test/other/NokiaSrlCaptures.cs", false)]
	[InlineData("test/nettiller/Templates/TextExtract/Fixtures/**", "test/nettiller/Templates/TextExtract/Fixtures/tests/a.raw", true)]
	[InlineData("test/nettiller/Templates/TextExtract/Fixtures/**", "test/nettiller/Templates/TextExtract/Fixtures", false)]
	[InlineData("test/architecture/CommittedReferenceRule*.cs", "test/architecture/CommittedReferenceRuleTests.cs", true)]
	[InlineData("test/architecture/CommittedReferenceRule*.cs", "test/architecture/sub/CommittedReferenceRuleTests.cs", false)]
	[InlineData(".gitignore", ".gitignore", true)]
	[InlineData(".gitignore", "src/.gitignore", false)]
	[InlineData("a?c", "abc", true)]
	[InlineData("a?c", "a/c", false)]
	public void MatchesGlob_ShouldFollowTheExemptionGlobDialect(string glob, string path, bool expected)
	{
		// Arrange & Act
		bool matches = CommittedReferenceRules.MatchesGlob(glob, path);

		// Assert
		Assert.Equal(expected, matches);
	}

	/// <summary>
	/// Verifies that directory membership is decided on whole path segments, so a target that is only a string prefix of a
	/// tracked name is not a directory.
	/// </summary>
	[Fact]
	public void TrackedPaths_ShouldTreatAnAncestorFolderAsADirectoryButNotAStringPrefix()
	{
		// Arrange & Act
		bool root = _syntheticTree.Contains(string.Empty);
		bool folder = _syntheticTree.Contains("docs/sub");
		bool file = _syntheticTree.Contains("docs/guide.md");
		bool prefix = _syntheticTree.Contains("docs/gui");
		bool beyond = _syntheticTree.Contains("docs/guide.md/extra");

		// Assert
		Assert.True(root);
		Assert.True(folder);
		Assert.True(file);
		Assert.False(prefix);
		Assert.False(beyond);
	}

	private static void DeleteDirectory(string path)
	{
		foreach (string file in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories))
		{
			File.SetAttributes(file, FileAttributes.Normal);
		}

		Directory.Delete(path, recursive: true);
	}
}
