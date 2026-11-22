// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Apps.Cli.TextExtract.Harness;

namespace GoldBull.Apps.Cli.TextExtract.CommandLine;

/// <summary>
/// Tests of the <c>import</c> command: one legacy template of the user is converted into one template file without the notice
/// of a published collection. The tests start the program as a process, except the cancellation tests, because a started
/// process cannot be given a cancelled token, and the tests of a write that fails, which need to raise the failure themselves.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ImportCommandTests
{
	private const string INPUT_NAME = "in.textfsm";

	private const string OUTPUT_NAME = "out.textextract";

	private const string USAGE = "import <template.textfsm> <output.textextract>";

	/// <summary>Gets the labels of the command lines that are refused before any file is looked at.</summary>
	public static TheoryData<string> CommandLineErrors =>
	new()
	{
		"no-arguments",
		"no-output",
		"surplus-argument",
		"unknown-option",
	};

	/// <summary>The converted text has no notice, keeps the comments of the legacy file and is exactly the converted template.</summary>
	[Fact]
	public void Run_ConvertibleTemplate_WritesTheTemplateWithoutAThirdPartyNoticeAndExitsZero()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource(INPUT_NAME, Texts.Lines(
			"# Ours: kept with the template.",
			@"Value A (\S+)",
			"",
			"Start",
			"  # the one rule",
			"  ^a ${A} -> Record"));

		// Act
		ProbeResult result = RunImport(workspace);

		// Assert
		result.AssertExitCode(0);
		string written = File.ReadAllText(Output(workspace));
		Assert.Equal(
			Texts.Lines(
				"textextract 1",
				"",
				"# Ours: kept with the template.",
				@"field A `\S+`",
				"",
				"state Start",
				"  # the one rule",
				"  match `a {{A}}` then emit"),
			written);
		Assert.Equal(Texts.Utf8().GetBytes(written), File.ReadAllBytes(Output(workspace)));
		Assert.DoesNotContain("ntc-templates", written, StringComparison.OrdinalIgnoreCase);
		Assert.DoesNotContain("Apache", written, StringComparison.OrdinalIgnoreCase);
		Assert.Equal("converted 1 templates and 0 index entries; 0 errors, 0 warnings, 0 infos.\n", result.StandardOutput);
		Assert.Empty(result.StandardErrorBytes);
	}

	/// <summary>
	/// The diagnostics are printed as <c>convert</c> prints them: those of the importer under the name of the legacy file, those of the
	/// verification of the converted text under the name of the output file, then the summary. A template with warnings is written.
	/// </summary>
	[Fact]
	public void Run_TemplateWithWarnings_PrintsEachUnderTheFileItRefersToAndWrites()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource(INPUT_NAME, Texts.Lines(
			@"Value A (\S+)",
			@"Value B (\S+)",
			"",
			"Start",
			"  ^a ${A}-> Clear"));

		// Act
		ProbeResult result = RunImport(workspace);

		// Assert
		result.AssertExitCode(0);
		Assert.True(File.Exists(Output(workspace)), "The template was not written.");
		Assert.Equal(3, result.ReportLines.Count);
		Assert.Equal(INPUT_NAME + ": TX3050 Warning at 5:1: '->' without whitespace before it stays part of the pattern; the rule has no action.", result.ReportLines[0]);
		Assert.StartsWith(OUTPUT_NAME + ": TX0112 Warning at 4:", result.ReportLines[1], StringComparison.Ordinal);
		Assert.Equal("converted 1 templates and 0 index entries; 0 errors, 2 warnings, 0 infos.", result.ReportLines[2]);
		Assert.Empty(result.StandardErrorBytes);
	}

	/// <summary>A conversion with an error prints the report, exits with 1 and writes nothing.</summary>
	[Fact]
	public void Run_TemplateWithAConversionError_ExitsOneAndWritesNothing()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource(INPUT_NAME, Texts.Lines(
			@"Value A (\S+)",
			"",
			"Begin",
			"  ^a ${A} -> Record"));

		// Act
		ProbeResult result = RunImport(workspace);

		// Assert
		result.AssertExitCode(1);
		Assert.False(File.Exists(Output(workspace)), "A template with an error was written.");
		Assert.Equal(
			[
				INPUT_NAME + ": TX3014 Error at 1:1: The template has no 'Start' state.",
				"converted 0 templates and 0 index entries; 1 errors, 0 warnings, 0 infos.",
			],
			result.ReportLines);
		Assert.Empty(result.StandardErrorBytes);
	}

	/// <summary>The size check of the legacy text refers to the legacy file, not to the output.</summary>
	[Fact]
	public void Run_TemplateBeyondTheSizeLimit_ReportsTheLegacyFileAndWritesNothing()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource(INPUT_NAME, "#" + new string('x', 262_144) + "\n");

		// Act
		ProbeResult result = RunImport(workspace);

		// Assert
		result.AssertExitCode(1);
		Assert.False(File.Exists(Output(workspace)), "A template beyond the limit was written.");
		Assert.StartsWith(INPUT_NAME + ": TX0001 Error", result.ReportLines[0], StringComparison.Ordinal);
	}

	/// <summary>A missing input file is a usage error that creates nothing.</summary>
	[Fact]
	public void Run_InputFileMissing_ExitsTwoAndCreatesNothing()
	{
		// Arrange
		using BundleWorkspace workspace = new();

		// Act
		ProbeResult result = RunImport(workspace);

		// Assert
		BundleAssert.UsageError(result);
		Assert.Equal(["error: the input file '" + Input(workspace) + "' does not exist"], result.ErrorLines);
		Assert.Empty(result.StandardOutputBytes);
		Assert.False(File.Exists(Output(workspace)), "The output file was created.");
	}

	/// <summary>A directory is no input file.</summary>
	[Fact]
	public void Run_InputIsADirectory_ExitsTwoAndCreatesNothing()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSourceDirectory(INPUT_NAME);

		// Act
		ProbeResult result = RunImport(workspace);

		// Assert
		BundleAssert.UsageError(result);
		Assert.Equal(["error: the input file '" + Input(workspace) + "' is a directory"], result.ErrorLines);
		Assert.False(File.Exists(Output(workspace)), "The output file was created.");
	}

	/// <summary>An input that another process holds without sharing cannot be read, which is a usage error with the reason.</summary>
	[Fact]
	public void Run_InputCannotBeRead_ExitsTwoAndCreatesNothing()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource(INPUT_NAME, SampleTexts.GoodLegacy());
		using FileStream held = new(Input(workspace), FileMode.Open, FileAccess.Read, FileShare.None);

		// Act
		ProbeResult result = RunImport(workspace);

		// Assert
		BundleAssert.UsageError(result);
		Assert.StartsWith("error: cannot read '" + Input(workspace) + "': ", result.ErrorLines[0], StringComparison.Ordinal);
		Assert.Empty(result.StandardOutputBytes);
		Assert.False(File.Exists(Output(workspace)), "The output file was created.");
	}

	/// <summary>An input that is not valid UTF-8 is a usage error, not a diagnostic of the conversion.</summary>
	[Fact]
	public void Run_InputIsNotValidUtf8_ExitsTwoAndCreatesNothing()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSourceBytes(INPUT_NAME, [.. Texts.Utf8().GetBytes("# note "), 0xFF, .. Texts.Utf8().GetBytes("\n" + SampleTexts.GoodLegacy())]);

		// Act
		ProbeResult result = RunImport(workspace);

		// Assert
		BundleAssert.UsageError(result);
		Assert.Equal(["error: '" + Input(workspace) + "' is not valid UTF-8"], result.ErrorLines);
		Assert.Empty(result.StandardOutputBytes);
		Assert.False(File.Exists(Output(workspace)), "The output file was created.");
	}

	/// <summary>An existing output file is never overwritten.</summary>
	[Fact]
	public void Run_OutputFileExists_ExitsTwoAndLeavesItAlone()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource(INPUT_NAME, SampleTexts.GoodLegacy());
		File.WriteAllText(Output(workspace), "mine");

		// Act
		ProbeResult result = RunImport(workspace);

		// Assert
		BundleAssert.UsageError(result);
		Assert.Equal(["error: the output file '" + Output(workspace) + "' already exists"], result.ErrorLines);
		Assert.Empty(result.StandardOutputBytes);
		Assert.Equal("mine", File.ReadAllText(Output(workspace)));
	}

	/// <summary>The input and the output may not be the same file: the output exists.</summary>
	[Fact]
	public void Run_OutputIsTheInput_ExitsTwoAndLeavesItAlone()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource(INPUT_NAME, SampleTexts.GoodLegacy());

		// Act
		ProbeResult result = workspace.RunWith(["import", Input(workspace), Input(workspace)]);

		// Assert
		BundleAssert.UsageError(result);
		Assert.Equal(["error: the output file '" + Input(workspace) + "' already exists"], result.ErrorLines);
		Assert.Equal(SampleTexts.GoodLegacy(), File.ReadAllText(Input(workspace)));
	}

	/// <summary>A directory at the output path is something that exists.</summary>
	[Fact]
	public void Run_OutputIsADirectory_ExitsTwo()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource(INPUT_NAME, SampleTexts.GoodLegacy());
		Directory.CreateDirectory(Output(workspace));

		// Act
		ProbeResult result = RunImport(workspace);

		// Assert
		BundleAssert.UsageError(result);
		Assert.Equal(["error: the output file '" + Output(workspace) + "' already exists"], result.ErrorLines);
		Assert.Empty(Directory.GetFileSystemEntries(Output(workspace)));
	}

	/// <summary>The usage checks come before the conversion: an existing output wins over an error of the template, and no report is printed.</summary>
	[Fact]
	public void Run_OutputExistsAndTemplateHasAnError_ReportsTheUsageErrorOnly()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource(INPUT_NAME, Texts.Lines(@"Value A (\S+)", "", "Begin", "  ^a ${A} -> Record"));
		File.WriteAllText(Output(workspace), "mine");

		// Act
		ProbeResult result = RunImport(workspace);

		// Assert
		BundleAssert.UsageError(result);
		Assert.Equal(["error: the output file '" + Output(workspace) + "' already exists"], result.ErrorLines);
		Assert.Empty(result.StandardOutputBytes);
		Assert.Equal("mine", File.ReadAllText(Output(workspace)));
	}

	/// <summary>An output file that cannot be written is a usage error that prints no report.</summary>
	[Fact]
	public void Run_DirectoryOfTheOutputMissing_ExitsTwoAndPrintsNoReport()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource(INPUT_NAME, SampleTexts.GoodLegacy());
		string output = Path.Combine(workspace.Root, "no-such-directory", OUTPUT_NAME);

		// Act
		ProbeResult result = workspace.RunWith(["import", Input(workspace), output]);

		// Assert
		BundleAssert.UsageError(result);
		Assert.StartsWith("error: cannot write '" + output + "': ", result.ErrorLines[0], StringComparison.Ordinal);
		Assert.Empty(result.StandardOutputBytes);
		Assert.False(Directory.Exists(Path.Combine(workspace.Root, "no-such-directory")), "A directory was created.");
	}

	/// <summary>Every command-line error is one usage line on standard error.</summary>
	/// <param name="label">Which command line to use.</param>
	[Theory]
	[MemberData(nameof(CommandLineErrors))]
	public void Run_CommandLineError_ExitsTwoWithOneErrorLineAndWritesNothing(string label)
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource(INPUT_NAME, SampleTexts.GoodLegacy());

		// Act
		ProbeResult result = workspace.RunWith(ArgumentsFor(label, workspace));

		// Assert
		BundleAssert.UsageError(result);
		Assert.Equal([ErrorLineFor(label)], result.ErrorLines);
		Assert.Empty(result.StandardOutputBytes);
		Assert.False(File.Exists(Output(workspace)), "The output file was created.");
	}

	/// <summary>A cancelled run prints one line on standard error, nothing on standard output, writes nothing and ends with exit code 130.</summary>
	[Fact]
	public void Run_CancelledToken_ExitsWithTheCancelledCodeAndWritesNothing()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource(INPUT_NAME, SampleTexts.GoodLegacy());
		using MemoryStream standardOutput = new();
		using MemoryStream standardError = new();
		using CancellationTokenSource cancellation = new();
		cancellation.Cancel();

		// Act
		int exitCode = ConverterApplication.Run(["import", Input(workspace), Output(workspace)], standardOutput, standardError, cancellation.Token);

		// Assert
		Assert.Equal(130, exitCode);
		Assert.Empty(standardOutput.ToArray());
		Assert.Equal("error: cancelled\n", Texts.StrictUtf8(standardError.ToArray()));
		Assert.False(File.Exists(Output(workspace)), "A cancelled run wrote the template.");
	}

	/// <summary>A cancelled run ends as cancelled also when the template has an error: no report is printed and the exit code is not that of a conversion error.</summary>
	[Fact]
	public void Run_CancelledTokenAndTemplateWithAnError_ExitsWithTheCancelledCodeAndPrintsNoReport()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource(INPUT_NAME, Texts.Lines(@"Value A (\S+)", "", "Begin", "  ^a ${A} -> Record"));
		using MemoryStream standardOutput = new();
		using MemoryStream standardError = new();
		using CancellationTokenSource cancellation = new();
		cancellation.Cancel();

		// Act
		int exitCode = ConverterApplication.Run(["import", Input(workspace), Output(workspace)], standardOutput, standardError, cancellation.Token);

		// Assert
		Assert.Equal(130, exitCode);
		Assert.Empty(standardOutput.ToArray());
		Assert.Equal("error: cancelled\n", Texts.StrictUtf8(standardError.ToArray()));
		Assert.False(File.Exists(Output(workspace)), "A cancelled run wrote the template.");
	}

	/// <summary>A write that fails part of the way leaves no file behind. The failure is raised by the writing itself, because a full disk cannot be arranged in a test.</summary>
	[Fact]
	public void TryWriteNewFile_WriteFailsPartOfTheWay_LeavesNoFile()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		string path = Output(workspace);

		// Act
		bool written = ImportCommand.TryWriteNewFile(
			path,
			static stream =>
			{
				stream.Write("textextract 1\n"u8);
				stream.Flush();
				throw new IOException("disk full");
			},
			out string? error);

		// Assert
		Assert.False(written);
		Assert.Equal("cannot write '" + path + "': disk full", error);
		Assert.False(File.Exists(path), "A part of the file was left behind.");
	}

	/// <summary>A file that exists already is neither written nor deleted.</summary>
	[Fact]
	public void TryWriteNewFile_FileExists_LeavesItAlone()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		string path = Output(workspace);
		File.WriteAllText(path, "mine");
		bool asked = false;

		// Act
		bool written = ImportCommand.TryWriteNewFile(path, _ => asked = true, out string? error);

		// Assert
		Assert.False(written);
		Assert.False(asked);
		Assert.StartsWith("cannot write '" + path + "': ", error, StringComparison.Ordinal);
		Assert.Equal("mine", File.ReadAllText(path));
	}

	/// <summary>The same application call without a cancellation writes the template, so the cancellation tests do not pass for another reason.</summary>
	[Fact]
	public void Run_TokenNotCancelled_ImportsInProcess()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource(INPUT_NAME, SampleTexts.GoodLegacy());
		using MemoryStream standardOutput = new();
		using MemoryStream standardError = new();

		// Act
		int exitCode = ConverterApplication.Run(["import", Input(workspace), Output(workspace)], standardOutput, standardError, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(0, exitCode);
		Assert.Empty(standardError.ToArray());
		Assert.True(File.Exists(Output(workspace)), "The template was not written.");
	}

	private static string[] ArgumentsFor(string label, BundleWorkspace workspace)
	{
		string input = Input(workspace);
		string output = Output(workspace);
		return label switch
		{
			"no-arguments" => ["import"],
			"no-output" => ["import", input],
			"surplus-argument" => ["import", input, output, "extra"],
			"unknown-option" => ["import", input, output, "--tag"],
			_ => throw new ArgumentOutOfRangeException(nameof(label), label, "Unknown case."),
		};
	}

	private static string ErrorLineFor(string label)
	{
		return label switch
		{
			"no-arguments" or "no-output" => "error: missing argument; usage: " + USAGE,
			"surplus-argument" => "error: surplus argument 'extra'; usage: " + USAGE,
			"unknown-option" => "error: unknown option '--tag'",
			_ => throw new ArgumentOutOfRangeException(nameof(label), label, "Unknown case."),
		};
	}

	private static string Input(BundleWorkspace workspace)
	{
		return Path.Combine(workspace.Source, INPUT_NAME);
	}

	private static string Output(BundleWorkspace workspace)
	{
		return Path.Combine(workspace.Root, OUTPUT_NAME);
	}

	private static ProbeResult RunImport(BundleWorkspace workspace)
	{
		return workspace.RunWith(["import", Input(workspace), Output(workspace)]);
	}
}
