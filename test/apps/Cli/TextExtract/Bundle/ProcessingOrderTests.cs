// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Apps.Cli.TextExtract.Harness;

namespace GoldBull.Apps.Cli.TextExtract.Bundle;

/// <summary>
/// Tests of the order in which files are processed (section 4 of docs/dev/textextract/converter-spec.md): the ordinal order of the full names, extension included, code unit
/// by code unit, with the index last. The order is observed through the report, in which every template gives one information line.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ProcessingOrderTests
{
	private const string REWRITTEN_TEMPLATE = "Value A (\\S+)\n\nStart\n  ^a{,2}${A} -> Record\n";

	private const string REWRITE_REPORT = ": TX3051 Info at 4:1: '{,2}' was rewritten to '{0,2}'.";

	/// <summary>
	/// The names of the templates in the ordinal order of their full file names: digits, upper-case letters, then lower-case letters,
	/// where <c>-</c> comes before <c>.</c> (so <c>a-b.textfsm</c> and <c>sdp-using.textfsm</c> come first) and <c>_</c> after it.
	/// The names without the extension would sort the other way for the pairs <c>a-b</c>/<c>a</c>, <c>sdp-using</c>/<c>sdp</c> and
	/// <c>tacacs-server</c>/<c>tacacs</c>.
	/// </summary>
	private static string[] OrdinalNames() => ["1x", "B", "a-b", "a", "a_b", "b", "sdp-using", "sdp", "tacacs-server", "tacacs", "z"];

	/// <summary>
	/// The diagnostics of all templates are listed in the ordinal order of the full names of the source files, and the diagnostic of
	/// the index comes last although <c>index</c> sorts before <c>z.textfsm</c>.
	/// </summary>
	[Fact]
	public void Run_NamesThatDifferInCaseSeparatorAndExtension_ReportsInOrdinalOrderOfTheFullNamesWithTheIndexLast()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource("LICENSE", SampleTexts.LICENSE_TEXT);
		workspace.AddSource("NTC_TEMPLATES_VERSION", "v1.2.3\n");
		string[] ordinalNames = OrdinalNames();
		string[] creationOrder = [.. ordinalNames.Reverse()];
		foreach (string name in creationOrder)
		{
			workspace.AddSource(name + ".textfsm", REWRITTEN_TEMPLATE);
		}

		List<string> indexLines = [SampleTexts.INDEX_HEADER];
		for (int i = 0; i < creationOrder.Length; i++)
		{
			string rewritten = i == 0 ? "{,2}" : string.Empty;
			indexLines.Add(creationOrder[i] + ".textfsm, .*, p, show " + creationOrder[i] + rewritten);
		}

		workspace.AddSource("index", Texts.Lines([.. indexLines]));

		List<string> expected = [.. ordinalNames.Select(static name => name + ".textfsm" + REWRITE_REPORT)];
		expected.Add("index: TX3051 Info at 2:1: '{,2}' was rewritten to '{0,2}'.");
		expected.Add("converted 11 templates and 11 index entries; 0 errors, 0 warnings, 12 infos.");

		// Act
		ProbeResult result = workspace.Run();

		// Assert
		result.AssertExitCode(0);
		Assert.Equal(expected, result.ReportLines);
	}

	/// <summary>The templates that no index entry names are listed in the order of processing, and they are converted and written like any other.</summary>
	[Fact]
	public void Run_TemplatesNotNamedByTheIndex_AreListedInOrdinalOrderAndStillWritten()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource("LICENSE", SampleTexts.LICENSE_TEXT);
		workspace.AddSource("NTC_TEMPLATES_VERSION", "v1.2.3\n");
		foreach (string name in new[] { "m", "k", "a", "B" })
		{
			workspace.AddSource(name + ".textfsm", SampleTexts.GoodLegacy());
		}

		workspace.AddSource("index", SampleTexts.LegacyIndex("k"));

		// Act
		ProbeResult result = workspace.Run();

		// Assert
		result.AssertExitCode(0);
		Assert.Equal(
			[
				"B.textfsm: not referenced by the index",
				"a.textfsm: not referenced by the index",
				"m.textfsm: not referenced by the index",
				"converted 4 templates and 1 index entries; 0 errors, 0 warnings, 0 infos.",
			],
			result.ReportLines);
		Assert.Equal(
			["B.textextract", "LICENSE", "NTC_TEMPLATES_VERSION", "a.textextract", "index.textextract-catalog", "k.textextract", "m.textextract"],
			workspace.SnapshotOutput().Paths.ToArray());
	}

	/// <summary>
	/// A template set (<c>b:c</c>) names each of its templates; a name of the index without a file is reported once, in ordinal order of
	/// the names, however often the index repeats it; the missing files are observations and the exit code stays 0.
	/// </summary>
	[Fact]
	public void Run_IndexNamesWithoutFile_AreListedOnceEachInOrdinalOrder()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource("LICENSE", SampleTexts.LICENSE_TEXT);
		workspace.AddSource("NTC_TEMPLATES_VERSION", "v1.2.3\n");
		workspace.AddSource("a.textfsm", SampleTexts.GoodLegacy());
		workspace.AddSource(
			"index",
			Texts.Lines(
				SampleTexts.INDEX_HEADER,
				"m.textfsm, .*, p, show m",
				"b.textfsm:c.textfsm, .*, p, show bc",
				"b.textfsm, .*, p, show b",
				"B.textfsm, .*, p, show B",
				"a.textfsm, .*, p, show a",
				"m.textfsm, .*, p, show m again"));

		// Act
		ProbeResult result = workspace.Run();

		// Assert
		result.AssertExitCode(0);
		Assert.Equal(
			[
				"index: template 'B' has no file",
				"index: template 'b' has no file",
				"index: template 'c' has no file",
				"index: template 'm' has no file",
				"converted 1 templates and 6 index entries; 0 errors, 0 warnings, 0 infos.",
			],
			result.ReportLines);
	}

	/// <summary>
	/// Any other file or directory is ignored, not searched recursively, and listed in ordinal order of the names after the other items
	/// of the report; nothing of it reaches the output directory.
	/// </summary>
	[Fact]
	public void Run_OtherFilesAndDirectories_AreListedAsIgnoredInOrdinalOrderAndNotConverted()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddMinimalCollection();
		workspace.AddSource("notes.txt", "notes\n");
		workspace.AddSource("README", "readme\n");
		workspace.AddSource("index.old", "Template, Hostname, Platform, Command\n");
		workspace.AddSource("a.textfsm.bak", SampleTexts.GoodLegacy());
		workspace.AddSource("LICENSE.txt", "licence\n");
		workspace.AddSource(".gitattributes", "* -text\n");
		workspace.AddSource("Zdir/inner.textfsm", SampleTexts.GoodLegacy());
		workspace.AddSource("Zdir/deeper/x.textfsm", SampleTexts.GoodLegacy());

		// Act
		ProbeResult result = workspace.Run();

		// Assert
		result.AssertExitCode(0);
		Assert.Equal(
			[
				".gitattributes: ignored",
				"LICENSE.txt: ignored",
				"README: ignored",
				"Zdir: ignored",
				"a.textfsm.bak: ignored",
				"index.old: ignored",
				"notes.txt: ignored",
				MinimalBundle.SUMMARY,
			],
			result.ReportLines);
		BundleAssert.Files(workspace.SnapshotOutput(), MinimalBundle.Expected(SampleTexts.DEFAULT_PREFIX, SampleTexts.DEFAULT_TAG));
	}

	/// <summary>
	/// A template whose name is that of a special file (<c>index</c>, <c>LICENSE</c>) is a template like any other: its output name
	/// ends in <c>.textextract</c>, so it collides with neither the catalog nor the copied licence.
	/// </summary>
	[Fact]
	public void Run_TemplatesNamedLikeSpecialFiles_AreConvertedAsTemplates()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddMinimalCollection();
		workspace.AddSource("index.textfsm", SampleTexts.GoodLegacy("I", "i"));
		workspace.AddSource("LICENSE.textfsm", SampleTexts.GoodLegacy("L", "l"));

		// Act
		ProbeResult result = workspace.Run();

		// Assert
		result.AssertExitCode(0);
		Assert.Contains("converted 3 templates and 1 index entries; 0 errors, 0 warnings, 0 infos.", result.ReportLines);
		Dictionary<string, string> expected = new(MinimalBundle.Expected(SampleTexts.DEFAULT_PREFIX, SampleTexts.DEFAULT_TAG))
		{
			["index.textextract"] = SampleTexts.ConvertedTemplate(SampleTexts.DEFAULT_PREFIX + "index.textfsm", SampleTexts.DEFAULT_TAG, SampleTexts.GoodBody("I", "i")),
			["LICENSE.textextract"] = SampleTexts.ConvertedTemplate(SampleTexts.DEFAULT_PREFIX + "LICENSE.textfsm", SampleTexts.DEFAULT_TAG, SampleTexts.GoodBody("L", "l")),
		};
		BundleAssert.Files(workspace.SnapshotOutput(), expected);
	}
}
