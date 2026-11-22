// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Apps.Cli.TextExtract.Harness;

namespace GoldBull.Apps.Cli.TextExtract.Bundle;

/// <summary>
/// Tests of the conversion errors that <c>--platforms</c> adds (section 4 of docs/dev/textextract/converter-spec.md): a listed name that no entry matches, a name
/// marked <c>no-templates</c> that an entry matches, and a match that takes too long. Each ends with exit code 1, a line in the report that
/// names the platform file and the line, and nothing written; and the all-or-nothing rule of the conversion holds with the option.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PlatformFilterErrorTests
{
	/// <summary>A name that no entry matches is an error that names the line and the name, and points to the marker for a platform without templates.</summary>
	[Fact]
	public void Run_ListedNameWithoutAnEntry_ReportsItWithItsLineAndWritesNothing()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		PlatformSamples.Populate(workspace);
		workspace.AddPreviousBundle();
		TreeSnapshot before = workspace.SnapshotOutput();
		string file = PlatformSamples.WritePlatforms(workspace, "# the platforms", "linux", "", "frr  # no entry");

		// Act
		ProbeResult result = workspace.Run("--platforms", file);

		// Assert
		result.AssertExitCode(1);
		Assert.Equal(
			[
				"platforms.txt: line 4: no index entry matches the platform 'frr'; add the marker no-templates if it has none on purpose.",
				PlatformSamples.ORPHAN_OBSERVATION,
				"converted 15 templates and 15 index entries; 1 errors, 0 warnings, 0 infos.",
			],
			result.ReportLines);
		before.AssertSameAs(workspace.SnapshotOutput(), "The output directory");
	}

	/// <summary>A name that carries the marker and that an entry matches is a contradiction: the error names the line, the name and the pattern of the entry.</summary>
	[Fact]
	public void Run_MarkedNameThatAnEntryMatches_ReportsTheContradictionAndWritesNothing()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		PlatformSamples.Populate(workspace);
		workspace.AddPreviousBundle();
		TreeSnapshot before = workspace.SnapshotOutput();
		string file = PlatformSamples.WritePlatforms(workspace, "linux", "cisco_ftd no-templates");

		// Act
		ProbeResult result = workspace.Run("--platforms", file);

		// Assert
		result.AssertExitCode(1);
		Assert.Equal(
			[
				"platforms.txt: line 2: the platform 'cisco_ftd' is marked no-templates, but the index has an entry for it (platform pattern 'cisco_(asa|ftd)').",
				PlatformSamples.ORPHAN_OBSERVATION,
				"converted 15 templates and 15 index entries; 1 errors, 0 warnings, 0 infos.",
			],
			result.ReportLines);
		before.AssertSameAs(workspace.SnapshotOutput(), "The output directory");
	}

	/// <summary>Every problem of the platform file is reported, in the order of its lines, and each counts as an error of the summary.</summary>
	[Fact]
	public void Run_SeveralProblems_ReportsEachInTheOrderOfTheLines()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		PlatformSamples.Populate(workspace);
		string file = PlatformSamples.WritePlatforms(workspace, "frr", "linux no-templates", "hp_procurve", "nokia_srl", "cisco no-templates");

		// Act
		ProbeResult result = workspace.Run("--platforms", file);

		// Assert
		result.AssertExitCode(1);
		string[] problems = [.. result.ReportLines.Where(static line => line.StartsWith(PlatformSamples.FILE_NAME, StringComparison.Ordinal))];
		Assert.Equal(4, problems.Length);
		Assert.StartsWith("platforms.txt: line 1: no index entry matches the platform 'frr'", problems[0], StringComparison.Ordinal);
		Assert.StartsWith("platforms.txt: line 2: the platform 'linux' is marked no-templates, but the index has an entry for it (platform pattern 'linux')", problems[1], StringComparison.Ordinal);
		Assert.StartsWith("platforms.txt: line 4: no index entry matches the platform 'nokia_srl'", problems[2], StringComparison.Ordinal);
		Assert.StartsWith("platforms.txt: line 5: the platform 'cisco' is marked no-templates, but the index has an entry for it (platform pattern 'cisco')", problems[3], StringComparison.Ordinal);
		Assert.Equal("converted 15 templates and 15 index entries; 4 errors, 0 warnings, 0 infos.", result.ReportLines[^1]);
	}

	/// <summary>A name with the marker that no entry matches is what the marker is for: no error, and the entries of the other names are kept.</summary>
	[Fact]
	public void Run_MarkedNameThatNoEntryMatches_IsAcceptedAndKeepsNothingForIt()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		PlatformSamples.Populate(workspace);
		string file = PlatformSamples.WritePlatforms(workspace, "frr no-templates", "nokia_srl\tno-templates # on purpose", "linux");

		// Act
		ProbeResult result = workspace.Run("--platforms", file);

		// Assert
		result.AssertExitCode(0);
		Assert.Equal(
			[
				PlatformSamples.ORPHAN_OBSERVATION,
				"kept 4 templates and 3 index entries; dropped 11 templates and 12 index entries.",
				PlatformSamples.SUMMARY,
			],
			result.ReportLines);
		string[] expectedPaths = ["LICENSE", BundleNames.VERSION_FILE, "index.textextract-catalog", "linux_a.textextract", "set_a.textextract", "set_b.textextract", "shared.textextract"];
		Assert.Equal(expectedPaths.Order(StringComparer.Ordinal).ToArray(), workspace.SnapshotOutput().Paths.ToArray());
	}

	/// <summary>
	/// All or nothing: a template with an error stops the run even when the only entry that names it belongs to a platform that is not listed,
	/// so nothing is written; the error of the template is in the report like in a run without the option.
	/// </summary>
	[Fact]
	public void Run_TemplateWithAnErrorOfAnUnlistedPlatform_ExitsOneAndWritesNothing()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		PlatformSamples.Populate(workspace);
		workspace.AddSource("hp_a.textfsm", Texts.Lines(@"Value A (\S+)", "", "Orphan", "  ^a ${A} -> Record"));
		workspace.AddPreviousBundle();
		TreeSnapshot before = workspace.SnapshotOutput();
		string file = PlatformSamples.WritePlatforms(workspace, [.. PlatformSamples.FourPlatforms]);

		// Act
		ProbeResult result = workspace.Run("--platforms", file);

		// Assert
		result.AssertExitCode(1);
		Assert.DoesNotContain(result.ReportLines, static line => line.StartsWith("kept ", StringComparison.Ordinal));
		Assert.StartsWith("hp_a.textfsm: TX", result.ReportLines[0], StringComparison.Ordinal);
		Assert.Matches(@"^converted 14 templates and 15 index entries; [1-9]\d* errors, ", result.ReportLines[^1]);
		before.AssertSameAs(workspace.SnapshotOutput(), "The output directory");
	}

	/// <summary>
	/// All or nothing with a platform problem too: both the template error and the platform error are in the report, and nothing is written.
	/// </summary>
	[Fact]
	public void Run_TemplateErrorAndANameWithoutAnEntry_ReportsBothAndWritesNothing()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		PlatformSamples.Populate(workspace);
		workspace.AddSource("linux_a.textfsm", Texts.Lines(@"Value A (\S+)", "", "Orphan", "  ^a ${A} -> Record"));
		TreeSnapshot sourceBefore = workspace.SnapshotSource();
		string file = PlatformSamples.WritePlatforms(workspace, "linux", "frr");

		// Act
		ProbeResult result = workspace.Run("--platforms", file);

		// Assert
		result.AssertExitCode(1);
		Assert.Contains(result.ReportLines, static line => line.StartsWith("linux_a.textfsm: TX", StringComparison.Ordinal));
		Assert.Contains(result.ReportLines, static line => line.StartsWith("platforms.txt: line 2: no index entry matches the platform 'frr'", StringComparison.Ordinal));
		Assert.False(Directory.Exists(workspace.Output) && Directory.GetFileSystemEntries(workspace.Output).Length > 0, "The output directory is not empty.");
		sourceBefore.AssertSameAs(workspace.SnapshotSource(), "The source directory");
	}

	/// <summary>
	/// An index that cannot be converted has no entries to match: the report holds the error of the index only, and no listed name is
	/// reported as one that no entry matches.
	/// </summary>
	[Fact]
	public void Run_IndexWithAnError_ReportsNoPlatformProblem()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		PlatformSamples.Populate(workspace);
		workspace.AddSource("index", Texts.Lines("Name, Host, Platform, Cmd", "ios_a.textfsm, .*, cisco_ios, show a"));
		string file = PlatformSamples.WritePlatforms(workspace, "linux", "frr");

		// Act
		ProbeResult result = workspace.Run("--platforms", file);

		// Assert
		result.AssertExitCode(1);
		Assert.DoesNotContain(result.ReportLines, static line => line.StartsWith(PlatformSamples.FILE_NAME, StringComparison.Ordinal));
		Assert.Contains(result.ReportLines, static line => line.StartsWith("index: TX", StringComparison.Ordinal));
		Assert.Empty(workspace.SnapshotOutput().Paths);
	}

	/// <summary>
	/// A pattern that takes the regular-expression engine longer than its time limit to match a listed name is an error of the run, not a
	/// crash: the report names the line, the name and the pattern, and nothing is written.
	/// </summary>
	[Fact]
	public void Run_PatternThatTimesOutOnAListedName_ReportsItAndWritesNothing()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource("LICENSE", SampleTexts.LICENSE_TEXT);
		workspace.AddSource(BundleNames.VERSION_FILE, SampleTexts.DEFAULT_TAG + "\n");
		workspace.AddSource("a.textfsm", SampleTexts.GoodLegacy());
		workspace.AddSource("index", Texts.Lines(SampleTexts.INDEX_HEADER, "a.textfsm, .*, (a|aa)+b, show a"));
		string name = new('a', 80);
		string file = PlatformSamples.WritePlatforms(workspace, name);

		// Act
		ProbeResult result = workspace.Run("--platforms", file);

		// Assert
		result.AssertExitCode(1);
		Assert.Equal(
			[
				"platforms.txt: line 1: matching the platform '" + name + "' against the platform pattern '(a|aa)+b' took too long.",
				"converted 1 templates and 1 index entries; 1 errors, 0 warnings, 0 infos.",
			],
			result.ReportLines);
		Assert.Empty(workspace.SnapshotOutput().Paths);
	}
}
