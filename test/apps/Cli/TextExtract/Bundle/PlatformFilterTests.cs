// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Apps.Cli.TextExtract.Harness;

namespace GoldBull.Apps.Cli.TextExtract.Bundle;

/// <summary>
/// Tests of the output of <c>convert --platforms</c> (section 4 of docs/dev/textextract/converter-spec.md): every input is still converted, but only the
/// catalog entries of the listed platforms are written, together with the templates they name; the catalog notice says that entries were
/// removed, the report counts what was kept and dropped, and a run without the option writes what it always wrote.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PlatformFilterTests
{
	private const string CATALOG_FILE = "index.textextract-catalog";

	/// <summary>
	/// With four platforms listed the output directory holds the licence, the version file, the templates that the kept entries name (a
	/// template that a kept and a removed entry share is written, a template of removed entries only is not, and neither is the template no
	/// entry names) and the catalog with the kept entries only, in their order.
	/// </summary>
	[Fact]
	public void Run_PlatformsOption_WritesTheKeptEntriesAndTheTemplatesTheyName()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		PlatformSamples.Populate(workspace);
		string platforms = PlatformSamples.WritePlatforms(workspace, [.. PlatformSamples.FourPlatforms]);

		// Act
		ProbeResult result = workspace.Run("--platforms", platforms);

		// Assert
		result.AssertExitCode(0);
		BundleAssert.Files(
			workspace.SnapshotOutput(),
			PlatformSamples.ExpectedFiles(
				PlatformSamples.TemplatesOfTheFourPlatforms,
				PlatformSamples.FilteredCatalog(PlatformSamples.FILE_NAME, [.. PlatformSamples.KeptBodyOfTheFourPlatforms])));
	}

	/// <summary>
	/// The report keeps the observations about the collection, adds one line with the numbers of templates and entries kept and dropped
	/// before the summary, and leaves the summary as it is: it still counts what was converted.
	/// </summary>
	[Fact]
	public void Run_PlatformsOption_ReportsWhatWasKeptAndDroppedBeforeTheSummary()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		PlatformSamples.Populate(workspace);
		string platforms = PlatformSamples.WritePlatforms(workspace, [.. PlatformSamples.FourPlatforms]);

		// Act
		ProbeResult result = workspace.Run("--platforms", platforms);

		// Assert
		result.AssertExitCode(0);
		Assert.Equal(
			[
				PlatformSamples.ORPHAN_OBSERVATION,
				"kept 8 templates and 7 index entries; dropped 7 templates and 8 index entries.",
				PlatformSamples.SUMMARY,
			],
			result.ReportLines);
	}

	/// <summary>
	/// The notice of the filtered catalog is still four comment lines and a blank line: the line that says what was changed also says that
	/// the entries of the other platforms were removed and names the platform file without the directory it is in, and the other three
	/// lines are the notice as always.
	/// </summary>
	[Fact]
	public void Run_PlatformsOptionWithAFileInADirectory_ExtendsTheChangedLineOfTheNoticeWithTheNameOfTheFileWithoutItsPath()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		PlatformSamples.Populate(workspace);
		string directory = Path.Combine(workspace.Root, "lists", "inner");
		Directory.CreateDirectory(directory);
		string platforms = Path.Combine(directory, "wanted-platforms.list");
		File.WriteAllText(platforms, "linux\n");

		// Act
		ProbeResult result = workspace.Run("--platforms", platforms);

		// Assert
		result.AssertExitCode(0);
		IReadOnlyList<string> lines = Texts.SplitLines(workspace.SnapshotOutput().TextOf(CATALOG_FILE));
		string[] notice = SampleTexts.Notice(SampleTexts.DEFAULT_PREFIX + "index", SampleTexts.DEFAULT_TAG, catalog: true);
		Assert.Equal(
			[
				notice[0],
				"# Changed: converted to the TextExtract catalog syntax; the entries of platforms not listed in wanted-platforms.list were removed; otherwise unmodified.",
				notice[2],
				notice[3],
				string.Empty,
				"catalog 1",
			],
			lines.Take(6).ToArray());
		Assert.DoesNotContain(directory, string.Join('\n', lines), StringComparison.Ordinal);
	}

	/// <summary>
	/// Without the option the notice of the catalog is the four lines of the specification, with the line that says what was changed as it
	/// has always been and no mention of a platform.
	/// </summary>
	[Fact]
	public void Run_WithoutThePlatformsOption_LeavesTheNoticeOfTheCatalogAsItWas()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		PlatformSamples.Populate(workspace);

		// Act
		ProbeResult result = workspace.Run();

		// Assert
		result.AssertExitCode(0);
		IReadOnlyList<string> lines = Texts.SplitLines(workspace.SnapshotOutput().TextOf(CATALOG_FILE));
		string[] notice = SampleTexts.Notice(SampleTexts.DEFAULT_PREFIX + "index", SampleTexts.DEFAULT_TAG, catalog: true);
		Assert.Equal([.. notice, string.Empty, "catalog 1"], lines.Take(6).ToArray());
		Assert.Equal("# Changed: converted to the TextExtract catalog syntax; otherwise unmodified.", lines[1]);
		Assert.DoesNotContain(lines, static line => line.Contains("removed", StringComparison.Ordinal));
	}

	/// <summary>
	/// The output directory of an earlier run without the option holds every template; a run with the option deletes the templates it
	/// drops like any file of an earlier bundle, leaves files of other names alone and writes the filtered catalog over the full one.
	/// </summary>
	[Fact]
	public void Run_PlatformsOptionOverAnUnfilteredBundle_DeletesTheTemplatesItDrops()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		PlatformSamples.Populate(workspace);
		workspace.AddOutput("notes.txt", "my notes\n");
		ProbeResult first = workspace.Run();
		string platforms = PlatformSamples.WritePlatforms(workspace, [.. PlatformSamples.FourPlatforms]);

		// Act
		ProbeResult second = workspace.Run("--platforms", platforms);

		// Assert
		first.AssertExitCode(0);
		second.AssertExitCode(0);
		Dictionary<string, string> expected = new(
			PlatformSamples.ExpectedFiles(
				PlatformSamples.TemplatesOfTheFourPlatforms,
				PlatformSamples.FilteredCatalog(PlatformSamples.FILE_NAME, [.. PlatformSamples.KeptBodyOfTheFourPlatforms])))
		{
			["notes.txt"] = "my notes\n",
		};
		BundleAssert.Files(workspace.SnapshotOutput(), expected);
	}

	/// <summary>
	/// When every entry of the index is of a listed platform, nothing is removed: the templates written are those of an unfiltered run, byte
	/// for byte, the template no entry names is the only one missing, and the catalog is the unfiltered one with the line of its notice that says what was changed extended.
	/// </summary>
	[Fact]
	public void Run_PlatformsOptionThatKeepsEveryEntry_WritesTheUnfilteredFilesAndTheCatalogWithTheExtendedNotice()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		WorkedExample.Populate(workspace);
		ProbeResult unfiltered = workspace.Run();
		TreeSnapshot unfilteredOutput = workspace.SnapshotOutput();
		string platforms = PlatformSamples.WritePlatforms(workspace, "cisco_ios");

		// Act
		ProbeResult filtered = workspace.Run("--platforms", platforms);

		// Assert
		unfiltered.AssertExitCode(0);
		filtered.AssertExitCode(0);
		TreeSnapshot filteredOutput = workspace.SnapshotOutput();
		Assert.Equal(
			unfilteredOutput.Paths.Where(static path => path != "cisco_show_b.textextract").ToArray(),
			filteredOutput.Paths.ToArray());
		foreach (string path in filteredOutput.Paths.Where(static path => path != CATALOG_FILE))
		{
			Assert.True(unfilteredOutput.BytesOf(path).AsSpan().SequenceEqual(filteredOutput.BytesOf(path)), $"The file '{path}' differs between the runs.");
		}

		List<string> expectedCatalog = [.. Texts.SplitLines(unfilteredOutput.TextOf(CATALOG_FILE))];
		expectedCatalog[1] = PlatformSamples.FilteredChangedLine(PlatformSamples.FILE_NAME);
		Assert.Equal(Texts.Lines([.. expectedCatalog]), filteredOutput.TextOf(CATALOG_FILE));
	}

	/// <summary>
	/// Without the option the converter writes exactly the files of the worked example of the specification and its report, with no
	/// mention of a platform in the catalog or in the report.
	/// </summary>
	[Fact]
	public void Run_WithoutThePlatformsOption_WritesTheWorkedExampleByteForByte()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		WorkedExample.Populate(workspace);

		// Act
		ProbeResult result = workspace.Run();

		// Assert
		result.AssertExitCode(0);
		Assert.Equal(WorkedExample.ExpectedReport, result.ReportLines);
		BundleAssert.Files(workspace.SnapshotOutput(), WorkedExample.ExpectedOutput);
	}

	/// <summary>
	/// Filtering changes neither the conversion nor its diagnostics: the report of a filtered run on the worked example is the report of the
	/// unfiltered run with the one line of numbers before the summary, and the templates written are the converted ones, byte for byte.
	/// </summary>
	[Fact]
	public void Run_PlatformsOptionOnTheWorkedExample_KeepsTheDiagnosticsAndTheBytesOfTheTemplatesThatAreWritten()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		WorkedExample.Populate(workspace);
		string platforms = PlatformSamples.WritePlatforms(workspace, "cisco_ios");

		// Act
		ProbeResult result = workspace.Run("--platforms", platforms);

		// Assert
		result.AssertExitCode(0);
		string[] expectedReport =
		[
			.. WorkedExample.ExpectedReport.Take(WorkedExample.ExpectedReport.Count - 1),
			"kept 2 templates and 3 index entries; dropped 1 templates and 0 index entries.",
			WorkedExample.ExpectedReport[^1],
		];
		Assert.Equal(expectedReport, result.ReportLines);
		TreeSnapshot output = workspace.SnapshotOutput();
		Assert.Equal(
			["LICENSE", BundleNames.VERSION_FILE, "cisco_show_a-detail.textextract", "cisco_show_a.textextract", CATALOG_FILE],
			output.Paths.ToArray());
		Assert.Equal(WorkedExample.ExpectedOutput["cisco_show_a.textextract"], output.TextOf("cisco_show_a.textextract"));
		Assert.Equal(WorkedExample.ExpectedOutput["cisco_show_a-detail.textextract"], output.TextOf("cisco_show_a-detail.textextract"));
	}

	/// <summary>
	/// The example of the platform filter in section 4 of docs/dev/textextract/converter-spec.md: the report line by line, the files that are written and the
	/// catalog with its extended notice.
	/// </summary>
	[Fact]
	public void Run_PlatformsOptionOnTheExampleOfTheSpecification_ReportsAndWritesWhatTheSpecificationShows()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		WorkedExample.Populate(workspace);
		workspace.AddSource("cisco_show_d.textfsm", Texts.Lines(@"Value D (\S+)", "", "Start", "  ^d ${D} -> Record"));
		workspace.AddSource(
			"index",
			Texts.Lines(
				"Template, Hostname, Platform, Command",
				"cisco_show_a.textfsm, .*, cisco_ios, sh[[ow]] a",
				"cisco_show_a-detail.textfsm, .*, cisco_ios, show a detail",
				"cisco_show_c.textfsm, .*, cisco_ios, show c",
				"cisco_show_d.textfsm, .*, linux, show d"));
		string platforms = PlatformSamples.WritePlatforms(workspace, "# platforms to keep", "cisco_ios", "frr no-templates   # no template on purpose");

		// Act
		ProbeResult result = workspace.Run("--platforms", platforms);

		// Assert
		result.AssertExitCode(0);
		Assert.Equal(
			[
				"cisco_show_a-detail.textfsm: TX3051 Info at 4:1: '{,3}' was rewritten to '{0,3}'.",
				"cisco_show_a.textfsm: TX3051 Info at 5:1: '{,2}' was rewritten to '{0,2}'.",
				"cisco_show_b.textfsm: not referenced by the index",
				"index: template 'cisco_show_c' has no file",
				".gitattributes: ignored",
				"kept 2 templates and 3 index entries; dropped 2 templates and 1 index entries.",
				"converted 4 templates and 4 index entries; 0 errors, 0 warnings, 2 infos.",
			],
			result.ReportLines);
		Dictionary<string, string> expected = new()
		{
			["LICENSE"] = WorkedExample.ExpectedOutput["LICENSE"],
			[BundleNames.VERSION_FILE] = WorkedExample.ExpectedOutput[BundleNames.VERSION_FILE],
			["cisco_show_a-detail.textextract"] = WorkedExample.ExpectedOutput["cisco_show_a-detail.textextract"],
			["cisco_show_a.textextract"] = WorkedExample.ExpectedOutput["cisco_show_a.textextract"],
			[CATALOG_FILE] = PlatformSamples.FilteredCatalog(
				PlatformSamples.FILE_NAME,
				"catalog 1",
				string.Empty,
				"entry `cisco_ios` `sh(o(w)?)? a` uses cisco_show_a",
				"entry `cisco_ios` `show a detail` uses cisco_show_a-detail",
				"entry `cisco_ios` `show c` uses cisco_show_c"),
		};
		BundleAssert.Files(workspace.SnapshotOutput(), expected);
	}

	/// <summary>
	/// Entries are removed together with the blank lines they leave behind: the blank lines around removed groups become one, and a blank
	/// line is never left at the end of the catalog. Comment lines of the index stay wherever they are.
	/// </summary>
	[Fact]
	public void Run_PlatformsOptionThatRemovesTheFirstAndTheLastGroups_LeavesNoDoubleBlankLineAndNoTrailingBlankLine()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		PlatformSamples.Populate(workspace);
		string platforms = PlatformSamples.WritePlatforms(workspace, "juniper_junos", "cisco");

		// Act
		ProbeResult result = workspace.Run("--platforms", platforms);

		// Assert
		result.AssertExitCode(0);
		string catalog = workspace.SnapshotOutput().TextOf(CATALOG_FILE);
		Assert.Equal(
			PlatformSamples.FilteredCatalog(
				PlatformSamples.FILE_NAME,
				"catalog 1",
				string.Empty,
				"# Entries are grouped by platform.",
				string.Empty,
				"entry `juniper_junos` `show junos` uses junos_a",
				string.Empty,
				"entry `cisco` `show pre` uses pre_a"),
			catalog);
	}
}
