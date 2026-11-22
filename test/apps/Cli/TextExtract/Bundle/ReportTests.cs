// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Apps.Cli.TextExtract.Harness;

namespace GoldBull.Apps.Cli.TextExtract.Bundle;

/// <summary>
/// Tests of the report on standard output (section 4 of docs/dev/textextract/converter-spec.md): the diagnostics of every file as <c>file: Diagnostic.ToString()</c> with the
/// legacy name for the importer's own diagnostics and the output name for those of the verification parse, then the observations, then
/// the summary with the counts of each severity. Diagnostics, positions and messages are those of sections 6.2 to 6.5.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ReportTests
{
	/// <summary>
	/// Warnings and information from the importer and from the verification parse are all listed, each with the label of the file it
	/// refers to (the legacy name for TX3xxx, the output name for the others), files in ordinal order and the index last, and the
	/// summary counts each severity once per line.
	/// </summary>
	[Fact]
	public void Run_DiagnosticsOfEverySeverity_ListsThemPerFileWithTheRightLabelAndCountsThem()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource("LICENSE", SampleTexts.LICENSE_TEXT);
		workspace.AddSource("NTC_TEMPLATES_VERSION", "v1.2.3\n");
		workspace.AddSource("t1.textfsm", Texts.Lines(@"Value A (\S+)", @"Value B (\S+)", "", "Start", "  ^a ${A} -> Record"));
		workspace.AddSource("t2.textfsm", Texts.Lines(@"Value A (\S+)", "", "Start", "  ^a ${A}-> Record"));
		workspace.AddSource("t3.textfsm", Texts.Lines(@"Value A (\S+)(?=\s)", "", "Start", "  ^a ${A}"));
		workspace.AddSource("t4.textfsm", Texts.Lines(@"Value A (\S+)", "", "Start", "  ^a{,3}${A}"));
		workspace.AddSource("t5.textfsm", Texts.Lines(@"Value A (\S+)", "", "Start", "  ^a ${A} -> Record", "", "Orphan", "  ^b ${A} -> Record"));
		workspace.AddSource(
			"index",
			Texts.Lines(
				SampleTexts.INDEX_HEADER,
				"t1.textfsm, .*, p, show t1",
				"t2.textfsm, .*, p, show t2",
				"t3.textfsm, .*, p, show t3",
				"t4.textfsm, .*, p, show a{,2}",
				"t5.textfsm, .*, p, show t5"));

		// Act
		ProbeResult result = workspace.Run();

		// Assert
		result.AssertExitCode(0);
		Assert.Equal(
			[
				"t1.textextract: TX0112 Warning at 9:7: Field 'B' is never referenced by a rule; its value is always empty.",
				"t2.textfsm: TX3050 Warning at 4:1: '->' without whitespace before it stays part of the pattern; the rule has no action.",
				"t3.textfsm: TX3052 Info at 1:1: Text after the first group of value 'A' is repeated after each reference.",
				"t3.textextract: TX0310 Info at 11:9: This rule runs on the backtracking engine because its pattern uses a construct the non-backtracking engine does not support.",
				"t4.textfsm: TX3051 Info at 4:1: '{,3}' was rewritten to '{0,3}'.",
				"t5.textextract: TX0206 Warning at 13:7: State 'Orphan' is never the target of goto and is not the first state.",
				"index: TX3051 Info at 5:1: '{,2}' was rewritten to '{0,2}'.",
				"converted 5 templates and 5 index entries; 0 errors, 3 warnings, 4 infos.",
			],
			result.ReportLines);
		Assert.Equal(
			["LICENSE", "NTC_TEMPLATES_VERSION", "index.textextract-catalog", "t1.textextract", "t2.textextract", "t3.textextract", "t4.textextract", "t5.textextract"],
			workspace.SnapshotOutput().Paths.ToArray());
	}

	/// <summary>
	/// Within one file the diagnostics of the importer come first and those of the verification parse follow, whatever their lines: the
	/// information at legacy line 11 is listed before the warning at line 9 of the converted text.
	/// </summary>
	[Fact]
	public void Run_ImporterAndVerificationDiagnosticsOfOneFile_ListsTheImporterOnesFirst()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource("LICENSE", SampleTexts.LICENSE_TEXT);
		workspace.AddSource("NTC_TEMPLATES_VERSION", "v1.2.3\n");
		workspace.AddSource(
			"t.textfsm",
			Texts.Lines(
				@"Value A (\S+)",
				@"Value B (\S+)",
				"",
				"Start",
				"  ^x1 ${A} -> Record",
				"  ^x2 ${A} -> Record",
				"  ^x3 ${A} -> Record",
				"  ^x4 ${A} -> Record",
				"  ^x5 ${A} -> Record",
				"  ^x6 ${A} -> Record",
				"  ^a{,3}${A} -> Record"));
		workspace.AddSource("index", SampleTexts.LegacyIndex("t"));

		// Act
		ProbeResult result = workspace.Run();

		// Assert
		result.AssertExitCode(0);
		Assert.Equal(
			[
				"t.textfsm: TX3051 Info at 11:1: '{,3}' was rewritten to '{0,3}'.",
				"t.textextract: TX0112 Warning at 9:7: Field 'B' is never referenced by a rule; its value is always empty.",
				"converted 1 templates and 1 index entries; 0 errors, 1 warnings, 1 infos.",
			],
			result.ReportLines);
	}

	/// <summary>
	/// A file with several errors lists all of them in the order of their lines, errors and warnings and information from other files
	/// are counted too, the templates without error are counted in the summary, and the exit code is 1.
	/// </summary>
	[Fact]
	public void Run_SeveralErrorsAndOtherDiagnostics_ListsAllAndCountsEachSeverity()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource("LICENSE", SampleTexts.LICENSE_TEXT);
		workspace.AddSource("NTC_TEMPLATES_VERSION", "v1.2.3\n");
		workspace.AddSource("bad.textfsm", Texts.Lines(@"Value A (\S+)", "", "Start", "  ^a $A -> Recrod now", "  b ${A} ->Record"));
		workspace.AddSource("t1.textfsm", Texts.Lines(@"Value A (\S+)", @"Value B (\S+)", "", "Start", "  ^a ${A} -> Record"));
		workspace.AddSource("t4.textfsm", Texts.Lines(@"Value A (\S+)", "", "Start", "  ^a{,3}${A}"));
		workspace.AddSource("index", SampleTexts.LegacyIndex("bad", "t1", "t4"));

		// Act
		ProbeResult result = workspace.Run();

		// Assert
		result.AssertExitCode(1);
		Assert.Equal(
			[
				"bad.textfsm: TX3024 Error at 4:1: Cannot read the action 'Recrod now'.",
				"bad.textfsm: TX3021 Error at 5:1: A rule line must start with '^' after its indentation.",
				"t1.textextract: TX0112 Warning at 9:7: Field 'B' is never referenced by a rule; its value is always empty.",
				"t4.textfsm: TX3051 Info at 4:1: '{,3}' was rewritten to '{0,3}'.",
				"converted 2 templates and 3 index entries; 2 errors, 1 warnings, 1 infos.",
			],
			result.ReportLines);
	}

	/// <summary>
	/// When the index is not converted, the observations that need its names (templates not referenced, names without a file) are not
	/// printed and the summary counts 0 entries; the ignored entries are still listed.
	/// </summary>
	[Fact]
	public void Run_IndexThatFails_PrintsNoObservationThatNeedsItsNamesButStillListsIgnoredEntries()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource("LICENSE", SampleTexts.LICENSE_TEXT);
		workspace.AddSource("NTC_TEMPLATES_VERSION", "v1.2.3\n");
		workspace.AddSource("a.textfsm", SampleTexts.GoodLegacy());
		workspace.AddSource("lonely.textfsm", SampleTexts.GoodLegacy("L", "l"));
		workspace.AddSource("notes.txt", "notes\n");
		workspace.AddSource("index", Texts.Lines(SampleTexts.INDEX_HEADER, "a.textfsm, .*, p, show a", "missing.textfsm, core-.*, p, show missing"));

		// Act
		ProbeResult result = workspace.Run();

		// Assert
		result.AssertExitCode(1);
		Assert.Equal(
			[
				"index: TX3103 Error at 3:1: The hostname column 'core-.*' is not a match-all pattern; hostname filters are not supported.",
				"notes.txt: ignored",
				"converted 2 templates and 0 index entries; 1 errors, 0 warnings, 0 infos.",
			],
			result.ReportLines);
	}

	/// <summary>A collection without any diagnostic or observation reports the summary line alone, ended by one line feed.</summary>
	[Fact]
	public void Run_CollectionWithoutDiagnostics_ReportsOnlyTheSummary()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddMinimalCollection();

		// Act
		ProbeResult result = workspace.Run();

		// Assert
		result.AssertExitCode(0);
		Assert.Equal(MinimalBundle.SUMMARY + "\n", result.StandardOutput);
	}
}
