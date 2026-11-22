// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Apps.Cli.TextExtract.Harness;

namespace GoldBull.Apps.Cli.TextExtract.Bundle;

/// <summary>
/// Tests of "all or nothing" (section 4 of docs/dev/textextract/converter-spec.md): when any file has an error diagnostic the exit code is 1 and nothing is written or deleted,
/// so an existing bundle in the output directory stays as it was, byte for byte. The report names the errors and counts them.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AllOrNothingTests
{
	private const string BROKEN_SUMMARY = "converted 1 templates and 2 index entries; 1 errors, 0 warnings, 0 infos.";

	/// <summary>Gets the labels of the failures that the importer itself reports, in a template, in a template name or in the index header.</summary>
	public static TheoryData<string> ImporterFailures => new() { "template-without-start", "template-verification-error", "template-name", "index-header" };

	/// <summary>
	/// An error found by the importer, by the verification parse of a template or in a name makes the run end with exit code 1, the exact
	/// report of the errors and the counts, and the output directory exactly as it was.
	/// </summary>
	/// <param name="label">Which failure to arrange.</param>
	[Theory]
	[MemberData(nameof(ImporterFailures))]
	public void Run_AnErrorInOneFile_ExitsOneReportsTheErrorsAndChangesNothing(string label)
	{
		// Arrange
		using BundleWorkspace workspace = new();
		string[] expectedReport = Arrange(label, workspace);
		workspace.AddPreviousBundle();
		workspace.AddOutput("sub/inner.textextract", "inner\n");
		TreeSnapshot sourceBefore = workspace.SnapshotSource();
		TreeSnapshot outputBefore = workspace.SnapshotOutput();

		// Act
		ProbeResult result = workspace.Run();

		// Assert
		result.AssertExitCode(1);
		Assert.Equal(expectedReport, result.ReportLines);
		outputBefore.AssertSameAs(workspace.SnapshotOutput(), "The output directory");
		sourceBefore.AssertSameAs(workspace.SnapshotSource(), "The source directory");
	}

	/// <summary>With an output directory that did not exist, a run that fails writes no file (the directory, if made, stays empty).</summary>
	/// <param name="label">Which failure to arrange.</param>
	[Theory]
	[MemberData(nameof(ImporterFailures))]
	public void Run_AnErrorInOneFileWithoutAnOutputDirectory_WritesNoFile(string label)
	{
		// Arrange
		using BundleWorkspace workspace = new();
		string[] expectedReport = Arrange(label, workspace);

		// Act
		ProbeResult result = workspace.Run();

		// Assert
		result.AssertExitCode(1);
		Assert.Equal(expectedReport, result.ReportLines);
		Assert.Empty(workspace.SnapshotOutput().Paths);
	}

	/// <summary>
	/// An index pattern that is well formed for the importer but does not compile is found by the verification parse of the converted
	/// catalog, which refers to the converted text: the diagnostic is labelled with the output file name and nothing is written.
	/// </summary>
	[Fact]
	public void Run_IndexPatternThatDoesNotCompile_ReportsTheCatalogDiagnosticAndChangesNothing()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource("LICENSE", SampleTexts.LICENSE_TEXT);
		workspace.AddSource("NTC_TEMPLATES_VERSION", "v1.2.3\n");
		workspace.AddSource("ok.textfsm", SampleTexts.GoodLegacy());
		workspace.AddSource("index", Texts.Lines(SampleTexts.INDEX_HEADER, "ok.textfsm, .*, (, show ok"));
		workspace.AddPreviousBundle();
		TreeSnapshot outputBefore = workspace.SnapshotOutput();

		// Act
		ProbeResult result = workspace.Run();

		// Assert
		result.AssertExitCode(1);
		IReadOnlyList<string> lines = result.ReportLines;
		Assert.Equal(2, lines.Count);
		Assert.StartsWith("index.textextract-catalog: TX2013 Error at 8:7: The platform pattern cannot be compiled (", lines[0], StringComparison.Ordinal);
		Assert.EndsWith(").", lines[0], StringComparison.Ordinal);
		Assert.Equal("converted 1 templates and 0 index entries; 1 errors, 0 warnings, 0 infos.", lines[1]);
		outputBefore.AssertSameAs(workspace.SnapshotOutput(), "The output directory");
	}

	/// <summary>
	/// A template file whose name is not a valid template name is reported without a position, with its name cut of the extension in the
	/// message, and it is not converted; nothing is written. (Whether it is also listed as not referenced is not asserted.)
	/// </summary>
	[Fact]
	public void Run_TemplateFileWithAnInvalidNameAlone_ReportsItWithoutAPositionAndChangesNothing()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddMinimalCollection();
		workspace.AddSource("bad name.textfsm", SampleTexts.GoodLegacy("B", "b"));
		workspace.AddPreviousBundle();
		TreeSnapshot outputBefore = workspace.SnapshotOutput();

		// Act
		ProbeResult result = workspace.Run();

		// Assert
		result.AssertExitCode(1);
		IReadOnlyList<string> lines = result.ReportLines;
		Assert.Equal("bad name.textfsm: TX3104 Error: 'bad name' is not a valid template name.", lines[0]);
		Assert.Equal("converted 1 templates and 1 index entries; 1 errors, 0 warnings, 0 infos.", lines[^1]);
		outputBefore.AssertSameAs(workspace.SnapshotOutput(), "The output directory");
	}

	/// <summary>
	/// Several kinds of invalid names are all reported in the form of the specification: no position, and the name without the
	/// extension. A name longer than 128 characters is cut to 64 characters followed by three dots in the message (section 6.1) while
	/// the file name in front stays whole.
	/// </summary>
	/// <param name="label">Which name to use.</param>
	[Theory]
	[InlineData("space")]
	[InlineData("leading-dot")]
	[InlineData("leading-hyphen")]
	[InlineData("non-ascii")]
	[InlineData("too-long")]
	public void Run_InvalidTemplateFileName_IsReportedAsTX3104WithoutAPosition(string label)
	{
		// Arrange
		string name = label switch
		{
			"space" => "two words",
			"leading-dot" => ".hidden",
			"leading-hyphen" => "-lead",
			"non-ascii" => "naïve",
			"too-long" => new string('n', 129),
			_ => throw new ArgumentOutOfRangeException(nameof(label), label, "Unknown case."),
		};
		string shown = name.Length > 64 ? name[..64] + "..." : name;
		using BundleWorkspace workspace = new();
		workspace.AddMinimalCollection();
		workspace.AddSource(name + ".textfsm", SampleTexts.GoodLegacy("B", "b"));
		workspace.AddPreviousBundle();
		TreeSnapshot outputBefore = workspace.SnapshotOutput();

		// Act
		ProbeResult result = workspace.Run();

		// Assert
		result.AssertExitCode(1);
		Assert.Contains(name + ".textfsm: TX3104 Error: '" + shown + "' is not a valid template name.", result.ReportLines);
		Assert.Contains("converted 1 templates and 1 index entries; 1 errors, 0 warnings, 0 infos.", result.ReportLines);
		outputBefore.AssertSameAs(workspace.SnapshotOutput(), "The output directory");
	}

	/// <summary>The longest valid name (128 characters) and names with <c>_</c>, <c>-</c> and <c>.</c> are converted normally.</summary>
	[Fact]
	public void Run_TemplateNamesAtTheLimitOfTheSyntax_AreConverted()
	{
		// Arrange
		string longest = new('n', 128);
		string[] names = ["_x", "0abc", "a.b-c_d", longest];
		using BundleWorkspace workspace = new();
		workspace.AddSource("LICENSE", SampleTexts.LICENSE_TEXT);
		workspace.AddSource("NTC_TEMPLATES_VERSION", "v1.2.3\n");
		foreach (string name in names)
		{
			workspace.AddSource(name + ".textfsm", SampleTexts.GoodLegacy());
		}

		workspace.AddSource("index", SampleTexts.LegacyIndex(names));

		// Act
		ProbeResult result = workspace.Run();

		// Assert
		result.AssertExitCode(0);
		Assert.Equal(["converted 4 templates and 4 index entries; 0 errors, 0 warnings, 0 infos."], result.ReportLines.ToArray());
		foreach (string name in names)
		{
			Assert.True(File.Exists(Path.Combine(workspace.Output, name + ".textextract")), $"'{name}.textextract' was not written.");
		}
	}

	private static string[] Arrange(string label, BundleWorkspace workspace)
	{
		workspace.AddSource("LICENSE", SampleTexts.LICENSE_TEXT);
		workspace.AddSource("NTC_TEMPLATES_VERSION", "v1.2.3\n");
		workspace.AddSource("ok.textfsm", SampleTexts.GoodLegacy());
		switch (label)
		{
			case "template-without-start":
				workspace.AddSource("zbroken.textfsm", Texts.Lines(@"Value A (\S+)", "", "Begin", "  ^a ${A}"));
				workspace.AddSource("index", SampleTexts.LegacyIndex("ok", "zbroken"));
				return
				[
					"zbroken.textfsm: TX3014 Error at 1:1: The template has no 'Start' state.",
					BROKEN_SUMMARY,
				];

			case "template-verification-error":
				workspace.AddSource("zbroken.textfsm", Texts.Lines(@"Value A (\S+)", "", "Start", "  ^a ${A} -> Nowhere"));
				workspace.AddSource("index", SampleTexts.LegacyIndex("ok", "zbroken"));
				return
				[
					"zbroken.textextract: TX0220 Error at 11:29: State 'Nowhere' is not declared.",
					BROKEN_SUMMARY,
				];

			case "template-name":
				workspace.AddSource("bad name.textfsm", SampleTexts.GoodLegacy("B", "b"));
				workspace.AddSource("index", Texts.Lines(SampleTexts.INDEX_HEADER, "ok.textfsm, .*, p, show ok", "bad name.textfsm, .*, p, show bad"));
				return
				[
					"bad name.textfsm: TX3104 Error: 'bad name' is not a valid template name.",
					"index: TX3104 Error at 3:1: 'bad name' is not a valid template name.",
					"converted 1 templates and 0 index entries; 2 errors, 0 warnings, 0 infos.",
				];

			case "index-header":
				workspace.AddSource("extra.textfsm", SampleTexts.GoodLegacy("E", "e"));
				workspace.AddSource("index", Texts.Lines("Template, Hostname, Platform", "ok.textfsm, .*, p, show ok"));
				return
				[
					"index: TX3101 Error at 1:1: The first non-comment line must be the column header 'Template, Hostname, Platform, Command'.",
					"converted 2 templates and 0 index entries; 1 errors, 0 warnings, 0 infos.",
				];

			default:
				throw new ArgumentOutOfRangeException(nameof(label), label, "Unknown case.");
		}
	}
}
