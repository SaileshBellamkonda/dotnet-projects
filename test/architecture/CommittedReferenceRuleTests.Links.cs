// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

public partial class CommittedReferenceRuleTests
{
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
	/// Rule 6 negative probes: a tracked page, with or without an anchor, directly or as an address on the published site, and
	/// the paths the rule deliberately leaves alone (another host or repository, or a folder of the same name further down).
	/// </summary>
	/// <param name="text">The source text, scanned as <c>src/app/App.cs</c> against the synthetic tracked tree.</param>
	[Theory]
	[InlineData("see docs/guide.md.")]
	[InlineData("// docs/sub/page.md#a-heading")]
	[InlineData("`docs/guide.md`")]
	[InlineData("https://saileshbellamkonda.github.io/dotnet-projects/page.html#x")]
	[InlineData("https://saileshbellamkonda.github.io/dotnet-projects/sub/page.html")]
	[InlineData("https://saileshbellamkonda.github.io/dotnet-projects/")]
	[InlineData("https://example.github.io/dotnet-projects/missing.html")]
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
	[InlineData("https://saileshbellamkonda.github.io/dotnet-projects/missing.html#x", "https://saileshbellamkonda.github.io/dotnet-projects/missing.html")]
	[InlineData("https://saileshbellamkonda.github.io/dotnet-projects/sub/missing.html", "https://saileshbellamkonda.github.io/dotnet-projects/sub/missing.html")]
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
}
