// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Apps.Cli.TextExtract.Harness;

namespace GoldBull.Apps.Cli.TextExtract.Lint;

/// <summary>
/// Tests of <c>--max-warnings CODE=N</c> (section 5 of docs/guide/textextract/cli.md): the run ends with exit code 3 when the warnings with
/// that code, over all templates, are more than N; only warnings count; the findings of reading count as well as those of the linter;
/// an error still gives exit code 1.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LintCeilingTests
{
	/// <summary>With the number of warnings equal to the ceiling the run succeeds.</summary>
	[Fact]
	public void Run_WarningsEqualToCeiling_ExitsZero()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource("a.textextract", LintSamples.DUPLICATE_RULE);

		// Act
		ProbeResult result = workspace.RunWith(["lint", workspace.Source, "--max-warnings", "TX0603=1"]);

		// Assert
		result.AssertExitCode(0);
		Assert.Empty(result.StandardErrorBytes);
		Assert.Equal(LintSamples.Summary(1, 0, 1, 0), result.ReportLines[^1]);
	}

	/// <summary>With more warnings than the ceiling the run ends with exit code 3, the report is still printed whole and one line on standard error names the code and both numbers.</summary>
	[Fact]
	public void Run_WarningsAboveCeiling_ExitsThreeAndNamesTheCode()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource("a.textextract", LintSamples.DUPLICATE_RULE);
		workspace.AddSource("b.textextract", LintSamples.DUPLICATE_RULE);

		// Act
		ProbeResult result = workspace.RunWith(["lint", workspace.Source, "--max-warnings", "TX0603=1"]);

		// Assert
		result.AssertExitCode(3);
		Assert.Equal(["error: ceiling exceeded for TX0603: 2 warnings, at most 1 allowed"], result.ErrorLines);
		Assert.Equal(LintSamples.CodeCount("TX0603", "Warning", 2), result.ReportLines[^2]);
		Assert.Equal(LintSamples.Summary(2, 0, 2, 0), result.ReportLines[^1]);
	}

	/// <summary>A ceiling of zero fails on the first warning with the code.</summary>
	[Fact]
	public void Run_CeilingZero_FailsOnOneWarning()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource("a.textextract", LintSamples.DUPLICATE_RULE);

		// Act
		ProbeResult result = workspace.RunWith(["lint", "--max-warnings", "TX0603=0", workspace.Source]);

		// Assert
		result.AssertExitCode(3);
		Assert.Equal(["error: ceiling exceeded for TX0603: 1 warnings, at most 0 allowed"], result.ErrorLines);
	}

	/// <summary>The warnings are counted over all templates of all paths, not for each template.</summary>
	[Fact]
	public void Run_WarningsOverSeveralPaths_AreCountedTogether()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource("one/a.textextract", LintSamples.DUPLICATE_RULE);
		workspace.AddSource("two/b.textextract", LintSamples.DUPLICATE_RULE);
		workspace.AddSource("two/c.textextract", LintSamples.DUPLICATE_RULE);
		string one = Path.Combine(workspace.Source, "one");
		string two = Path.Combine(workspace.Source, "two");

		// Act
		ProbeResult within = workspace.RunWith(["lint", one, two, "--max-warnings", "TX0603=3"]);
		ProbeResult above = workspace.RunWith(["lint", one, two, "--max-warnings", "TX0603=2"]);

		// Assert
		within.AssertExitCode(0);
		above.AssertExitCode(3);
		Assert.Equal(["error: ceiling exceeded for TX0603: 3 warnings, at most 2 allowed"], above.ErrorLines);
	}

	/// <summary>A ceiling concerns its own code only.</summary>
	[Fact]
	public void Run_CeilingOfAnotherCode_DoesNotCount()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource("a.textextract", LintSamples.DUPLICATE_RULE);

		// Act
		ProbeResult result = workspace.RunWith(["lint", workspace.Source, "--max-warnings", "TX0604=0"]);

		// Assert
		result.AssertExitCode(0);
		Assert.Empty(result.StandardErrorBytes);
	}

	/// <summary>Only warnings count against a ceiling: an info with the code does not.</summary>
	[Fact]
	public void Run_InfoWithTheCodeOfACeiling_DoesNotCount()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource("a.textextract", LintSamples.KEYWORD_NAME);

		// Act
		ProbeResult result = workspace.RunWith(["lint", workspace.Source, "--max-warnings", "TX0606=0"]);

		// Assert
		result.AssertExitCode(0);
		Assert.Equal(LintSamples.CodeCount("TX0606", "Info", 1), result.ReportLines[^2]);
	}

	/// <summary>A ceiling for a code that this run reported only as an info is never applied; one line on standard error says so, and the exit code is not changed.</summary>
	[Fact]
	public void Run_CeilingOfACodeReportedOnlyAsInfo_PrintsANoteAndDoesNotFail()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource("a.textextract", LintSamples.KEYWORD_NAME);

		// Act
		ProbeResult result = workspace.RunWith(["lint", workspace.Source, "--max-warnings", "TX0606=0"]);

		// Assert
		result.AssertExitCode(0);
		Assert.Equal(["note: the ceiling for TX0606 does not apply: this run reported the code as Info, and only warnings count"], result.ErrorLines);
	}

	/// <summary>A ceiling for a code that this run reported as an error is never applied either, and the note follows the exceeded ceilings.</summary>
	[Fact]
	public void Run_CeilingOfACodeReportedAsAnError_PrintsANoteAfterTheExceededCeilings()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource("a.textextract", LintSamples.DUPLICATE_RULE);
		workspace.AddSource("b.textextract", LintSamples.INVALID_PATTERN);

		// Act
		ProbeResult result = workspace.RunWith(["lint", workspace.Source, "--max-warnings", "TX0309=0", "--max-warnings", "TX0603=0"]);

		// Assert
		result.AssertExitCode(1);
		Assert.Equal(3, result.ErrorLines.Count);
		Assert.Contains(" Error TX0309: ", result.ErrorLines[0], StringComparison.Ordinal);
		Assert.Equal("error: ceiling exceeded for TX0603: 1 warnings, at most 0 allowed", result.ErrorLines[1]);
		Assert.Equal("note: the ceiling for TX0309 does not apply: this run reported the code as Error, and only warnings count", result.ErrorLines[2]);
	}

	/// <summary>A ceiling for a code with warnings, or for a code the run did not report at all, gets no note.</summary>
	[Fact]
	public void Run_CeilingOfACodeWithWarningsOrNone_PrintsNoNote()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource("a.textextract", LintSamples.DUPLICATE_RULE);

		// Act
		ProbeResult result = workspace.RunWith(["lint", workspace.Source, "--max-warnings", "TX0603=1", "--max-warnings", "TX0310=0"]);

		// Assert
		result.AssertExitCode(0);
		Assert.Empty(result.StandardErrorBytes);
	}

	/// <summary>The warnings of reading count against a ceiling as much as the findings of the linter.</summary>
	[Fact]
	public void Run_WarningOfReading_CountsAgainstItsCeiling()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource("a.textextract", LintSamples.UNUSED_FIELD);

		// Act
		ProbeResult result = workspace.RunWith(["lint", workspace.Source, "--max-warnings", "TX0112=0"]);

		// Assert
		result.AssertExitCode(3);
		Assert.Equal(["error: ceiling exceeded for TX0112: 1 warnings, at most 0 allowed"], result.ErrorLines);
	}

	/// <summary>The option may be given for several codes: each exceeded ceiling has its line on standard error, in the ordinal order of the codes.</summary>
	[Fact]
	public void Run_SeveralCeilings_ReportEachExceededOneInCodeOrder()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource("a.textextract", LintSamples.DUPLICATE_RULE);
		workspace.AddSource("b.textextract", LintSamples.UNUSED_FIELD);

		// Act
		ProbeResult result = workspace.RunWith(["lint", workspace.Source, "--max-warnings", "TX0603=0", "--max-warnings", "TX0604=0", "--max-warnings", "TX0112=0"]);

		// Assert
		result.AssertExitCode(3);
		Assert.Equal(
			[
				"error: ceiling exceeded for TX0112: 1 warnings, at most 0 allowed",
				"error: ceiling exceeded for TX0603: 1 warnings, at most 0 allowed",
			],
			result.ErrorLines);
	}

	/// <summary>An error of reading wins over an exceeded ceiling for the exit code, and the exceeded ceiling is still printed.</summary>
	[Fact]
	public void Run_ErrorAndExceededCeiling_ExitsOneAndPrintsBoth()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource("a.textextract", LintSamples.DUPLICATE_RULE);
		workspace.AddSource("b.textextract", LintSamples.INVALID_PATTERN);

		// Act
		ProbeResult result = workspace.RunWith(["lint", workspace.Source, "--max-warnings", "TX0603=0"]);

		// Assert
		result.AssertExitCode(1);
		Assert.Equal(2, result.ErrorLines.Count);
		Assert.Contains("b.textextract:2:9: Error TX0309: ", result.ErrorLines[0], StringComparison.Ordinal);
		Assert.Equal("error: ceiling exceeded for TX0603: 1 warnings, at most 0 allowed", result.ErrorLines[1]);
	}

	/// <summary>Without the option warnings never fail the run, however many there are.</summary>
	[Fact]
	public void Run_NoCeiling_WarningsDoNotFailTheRun()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		for (int i = 0; i < 5; i++)
		{
			workspace.AddSource("t" + Texts.Inv(i) + ".textextract", LintSamples.DUPLICATE_RULE);
		}

		// Act
		ProbeResult result = workspace.RunWith(["lint", workspace.Source]);

		// Assert
		result.AssertExitCode(0);
		Assert.Equal(LintSamples.Summary(5, 0, 5, 0), result.ReportLines[^1]);
	}
}
