// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Apps.Cli.TextExtract.Harness;

namespace GoldBull.Apps.Cli.TextExtract.Lint;

/// <summary>
/// Tests of the errors the <c>lint</c> command meets (section 5 of docs/guide/textextract/cli.md): a template that does not read, or a file that
/// cannot be read, is printed on standard error, counts as an error and makes the exit code 1; the other templates are still linted.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LintErrorTests
{
	/// <summary>A template that does not read is an error of the run: exit code 1, the finding on standard error, nothing on standard output but the counts.</summary>
	[Fact]
	public void Run_TemplateWithReadingError_ExitsOneAndPrintsTheErrorOnStandardError()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource("bad.textextract", LintSamples.INVALID_PATTERN);
		string path = Path.Combine(workspace.Source, "bad.textextract");

		// Act
		ProbeResult result = workspace.RunWith(["lint", workspace.Source]);

		// Assert
		result.AssertExitCode(1);
		Assert.Single(result.ErrorLines);
		Assert.StartsWith(path + ":2:9: Error TX0309: The field pattern cannot be compiled", result.ErrorLines[0], StringComparison.Ordinal);
		Assert.Equal(
			[
				LintSamples.CodeCount("TX0309", "Error", 1),
				LintSamples.Summary(0, 1, 0, 0),
			],
			result.ReportLines);
	}

	/// <summary>Every error of a template is a line of its own on standard error, in the order of the engine, and each is counted.</summary>
	[Fact]
	public void Run_TemplateWithSeveralErrors_PrintsEachOnStandardError()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource("bad.textextract", LintSamples.NOT_A_TEMPLATE);
		string path = Path.Combine(workspace.Source, "bad.textextract");

		// Act
		ProbeResult result = workspace.RunWith(["lint", workspace.Source]);

		// Assert
		result.AssertExitCode(1);
		string[] codes = [.. result.ErrorLines.Select(line => line[(path.Length + ":1:1: Error ".Length)..][..6])];
		Assert.Equal(["TX0002", "TX0011", "TX0109", "TX0204"], codes);
		Assert.Equal(LintSamples.Summary(0, 4, 0, 0), result.ReportLines[^1]);
	}

	/// <summary>The warnings that reading gave for a template with an error are findings: they are printed on standard output and counted.</summary>
	[Fact]
	public void Run_TemplateWithErrorAndWarning_PrintsTheWarningOnStandardOutput()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource("bad.textextract", LintSamples.NO_STATE);
		string path = Path.Combine(workspace.Source, "bad.textextract");

		// Act
		ProbeResult result = workspace.RunWith(["lint", workspace.Source]);

		// Assert
		result.AssertExitCode(1);
		Assert.Equal(
			[
				LintSamples.Finding(path, 2, 7, "Warning", "TX0112", "Field 'A' is never referenced by a rule; its value is always empty."),
				LintSamples.CodeCount("TX0112", "Warning", 1),
				LintSamples.CodeCount("TX0204", "Error", 1),
				LintSamples.Summary(0, 1, 1, 0),
			],
			result.ReportLines);
		Assert.Equal([LintSamples.Finding(path, 1, 1, "Error", "TX0204", "The template declares no states.")], result.ErrorLines);
	}

	/// <summary>A template with an error does not stop the run: the templates before and after it are linted and their findings printed in order.</summary>
	[Fact]
	public void Run_ReadingErrorInOneTemplate_StillLintsTheOthers()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource("a.textextract", LintSamples.DUPLICATE_RULE);
		workspace.AddSource("b.textextract", LintSamples.INVALID_PATTERN);
		workspace.AddSource("c.textextract", LintSamples.UNUSED_FIELD);

		// Act
		ProbeResult result = workspace.RunWith(["lint", workspace.Source]);

		// Assert
		result.AssertExitCode(1);
		string[] printed = [.. result.ReportLines.Where(static line => line.Contains(": Warning ", StringComparison.Ordinal))];
		Assert.Equal(2, printed.Length);
		Assert.Contains("a.textextract:5:0: Warning TX0603: ", printed[0], StringComparison.Ordinal);
		Assert.Contains("c.textextract:3:7: Warning TX0112: ", printed[1], StringComparison.Ordinal);
		Assert.Equal(LintSamples.Summary(2, 1, 2, 0), result.ReportLines[^1]);
		Assert.Single(result.ErrorLines);
		Assert.Contains("b.textextract:", result.ErrorLines[0], StringComparison.Ordinal);
	}

	/// <summary>A finding that is an error is never printed on standard output.</summary>
	[Fact]
	public void Run_ReadingError_PrintsNoErrorLineOnStandardOutput()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource("bad.textextract", LintSamples.INVALID_PATTERN);

		// Act
		ProbeResult result = workspace.RunWith(["lint", workspace.Source]);

		// Assert
		Assert.DoesNotContain(result.ReportLines, static line => line.Contains(": Error ", StringComparison.Ordinal));
	}

	/// <summary>A path that names a file with an error reports it the same way.</summary>
	[Fact]
	public void Run_FileWithReadingError_ExitsOne()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource("bad.txt", LintSamples.INVALID_PATTERN);

		// Act
		ProbeResult result = workspace.RunWith(["lint", Path.Combine(workspace.Source, "bad.txt")]);

		// Assert
		result.AssertExitCode(1);
		Assert.Single(result.ErrorLines);
	}

	/// <summary>A file that is not valid UTF-8 cannot be read as text: one line on standard error that names it, counted as an error, exit code 1.</summary>
	[Fact]
	public void Run_FileThatIsNotValidUtf8_ExitsOneAndNamesTheFile()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource("a.textextract", LintSamples.DUPLICATE_RULE);
		workspace.AddSourceBytes("b.textextract", [.. Texts.Utf8().GetBytes("textextract 1\n# "), 0xFF, .. Texts.Utf8().GetBytes("\n")]);
		string path = Path.Combine(workspace.Source, "b.textextract");

		// Act
		ProbeResult result = workspace.RunWith(["lint", workspace.Source]);

		// Assert
		result.AssertExitCode(1);
		Assert.Equal(["error: '" + path + "' is not valid UTF-8"], result.ErrorLines);
		Assert.Contains(" Warning TX0603: ", result.StandardOutput, StringComparison.Ordinal);
		Assert.Equal(LintSamples.Summary(1, 1, 1, 0), result.ReportLines[^1]);
	}

	/// <summary>A byte-order mark at the start of a template is accepted, as the engine accepts it.</summary>
	[Fact]
	public void Run_TemplateWithByteOrderMark_IsLinted()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSourceBytes("a.textextract", [0xEF, 0xBB, 0xBF, .. Texts.Utf8().GetBytes(LintSamples.CLEAN)]);

		// Act
		ProbeResult result = workspace.RunWith(["lint", workspace.Source]);

		// Assert
		result.AssertExitCode(0);
		Assert.Equal([LintSamples.Summary(1, 0, 0, 0)], result.ReportLines);
	}

	/// <summary>The report of an error can be told from a usage error: a usage error has exit code 2 and one line, a run with errors has the counts on standard output.</summary>
	[Fact]
	public void Run_ReadingError_IsNotAUsageError()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource("bad.textextract", LintSamples.INVALID_PATTERN);

		// Act
		ProbeResult result = workspace.RunWith(["lint", workspace.Source]);

		// Assert
		Assert.NotEqual(2, result.ExitCode);
		Assert.NotEmpty(result.ReportLines);
	}
}
