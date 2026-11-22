// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;
using System.Text.Json;
using GoldBull.Apps.Cli.TextExtract.Harness;

namespace GoldBull.Apps.Cli.TextExtract.CommandLine;

/// <summary>
/// Tests of the <c>suggest</c> command: a template is suggested from samples of a command's output and printed or written.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SuggestCommandTests
{
	private const string SAMPLE = "Port  Status  Vlan\n----  ------  ----\nEt1   up      10\nEt2   down    20\n";

	private const string SECOND_SAMPLE = "Port  Status  Vlan\n----  ------  ----\nEt3   up      30\n";

	/// <summary>Gets the labels of the command lines of <c>suggest</c> that are usage errors.</summary>
	public static TheoryData<string, string> UsageErrors =>
	new()
	{
		{ "nothing", "missing sample; usage: suggest <sample>... [--no-types] [--output <file>]" },
		{ "only-options", "missing sample; usage: suggest" },
		{ "unknown-option", "unknown option '--stats'" },
		{ "output-without-value", "option '--output' needs a value" },
		{ "output-before-option", "option '--output' needs a value" },
		{ "output-twice", "option '--output' is given more than once" },
		{ "no-types-twice", "option '--no-types' is given more than once" },
		{ "missing-sample", "none.txt' does not exist" },
		{ "sample-is-a-directory", "src' is a directory" },
		{ "sample-not-utf8", "bad.txt' is not valid UTF-8" },
		{ "too-many-samples", "at most 16 samples are accepted" },
		{ "sample-too-long", "has 262145 characters; at most 262144 are accepted" },
		{ "output-in-a-missing-directory", "cannot write '" },
		{ "output-is-a-directory", "the output file '" },
	};

	/// <summary>The printed template extracts every row of the sample it was suggested from; typed columns are declared.</summary>
	[Fact]
	public void Run_Sample_PrintsATemplateThatExtractsIt()
	{
		// Arrange
		using BundleWorkspace workspace = Samples();

		// Act
		ProbeResult result = workspace.RunWith(["suggest", Sample(workspace)]);

		// Assert
		result.AssertExitCode(0);
		Assert.Empty(result.StandardErrorBytes);
		Assert.StartsWith("textextract 2\n", result.StandardOutput, StringComparison.Ordinal);
		Assert.Contains(" as ", result.StandardOutput, StringComparison.Ordinal);
		workspace.AddSource("printed.textextract", result.StandardOutput);
		ProbeResult run = workspace.RunWith(["run", Path.Combine(workspace.Source, "printed.textextract"), Sample(workspace)]);
		run.AssertExitCode(0);
		Assert.Equal(2, JsonDocument.Parse(run.StandardOutput).RootElement.GetProperty("records").GetArrayLength());
	}

	/// <summary>With <c>--no-types</c> every column is text.</summary>
	[Fact]
	public void Run_NoTypes_PrintsTextColumns()
	{
		// Arrange
		using BundleWorkspace workspace = Samples();

		// Act
		ProbeResult result = workspace.RunWith(["suggest", Sample(workspace), "--no-types"]);

		// Assert
		result.AssertExitCode(0);
		Assert.StartsWith("textextract 1\n", result.StandardOutput, StringComparison.Ordinal);
		Assert.DoesNotContain(" as ", result.StandardOutput, StringComparison.Ordinal);
	}

	/// <summary>With <c>--output</c> the same template is written to the file and nothing is printed.</summary>
	[Fact]
	public void Run_Output_WritesTheFile()
	{
		// Arrange
		using BundleWorkspace workspace = Samples();
		string file = Path.Combine(workspace.Source, "made.textextract");
		ProbeResult printed = workspace.RunWith(["suggest", Sample(workspace)]);

		// Act
		ProbeResult result = workspace.RunWith(["suggest", "--output", file, Sample(workspace)]);

		// Assert
		result.AssertExitCode(0);
		Assert.Empty(result.StandardOutputBytes);
		Assert.Equal(printed.StandardOutputBytes, File.ReadAllBytes(file));
	}

	/// <summary>A file that already exists is never written over.</summary>
	[Fact]
	public void Run_OutputThatExists_ExitsTwoAndKeepsIt()
	{
		// Arrange
		using BundleWorkspace workspace = Samples();
		workspace.AddSource("kept.textextract", "mine");
		string file = Path.Combine(workspace.Source, "kept.textextract");

		// Act
		ProbeResult result = workspace.RunWith(["suggest", Sample(workspace), "--output", file]);

		// Assert
		BundleAssert.UsageError(result);
		Assert.Contains("the output file '" + file + "' already exists", result.StandardError, StringComparison.Ordinal);
		Assert.Equal("mine", File.ReadAllText(file));
	}

	/// <summary>A sample that the suggested template does not extract ends with exit code 1; the template is still printed.</summary>
	[Fact]
	public void Run_SampleThatIsNotExtracted_ExitsOne()
	{
		// Arrange
		using BundleWorkspace workspace = Samples();
		workspace.AddSource("empty.txt", string.Empty);

		// Act
		ProbeResult result = workspace.RunWith(["suggest", Sample(workspace), Path.Combine(workspace.Source, "empty.txt")]);

		// Assert
		result.AssertExitCode(1);
		Assert.StartsWith("textextract ", result.StandardOutput, StringComparison.Ordinal);
		Assert.Contains("note: the template does not extract every sample", result.ErrorLines);
	}

	/// <summary>Several samples give one template that extracts each of them.</summary>
	[Fact]
	public void Run_SeveralSamples_GiveOneTemplate()
	{
		// Arrange
		using BundleWorkspace workspace = Samples();
		workspace.AddSource("second.txt", SECOND_SAMPLE);

		// Act
		ProbeResult result = workspace.RunWith(["suggest", Sample(workspace), Path.Combine(workspace.Source, "second.txt")]);

		// Assert
		result.AssertExitCode(0);
		Assert.Single(result.StandardOutput.Split('\n'), static line => line.StartsWith("textextract ", StringComparison.Ordinal));
	}

	/// <summary>The diagnostics of the check go to standard error, so that standard output stays a template.</summary>
	[Fact]
	public void Run_TemplateWithAFinding_WritesItToStandardError()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource("fixed.txt", "Name        State\nfirst one   up\nsecond two  down\n");

		// Act
		ProbeResult result = workspace.RunWith(["suggest", Path.Combine(workspace.Source, "fixed.txt")]);

		// Assert
		result.AssertExitCode(0);
		Assert.StartsWith("textextract ", result.StandardOutput, StringComparison.Ordinal);
		Assert.NotEmpty(result.ErrorLines);
		Assert.All(result.ErrorLines, static line => Assert.StartsWith("TX", line, StringComparison.Ordinal));
	}

	/// <summary>A byte-order mark of a sample is not part of it.</summary>
	[Fact]
	public void Run_SampleWithAByteOrderMark_IsReadWithoutIt()
	{
		// Arrange
		using BundleWorkspace workspace = Samples();
		workspace.AddSourceBytes("marked.txt", [0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes(SAMPLE)]);
		ProbeResult plain = workspace.RunWith(["suggest", Sample(workspace)]);

		// Act
		ProbeResult result = workspace.RunWith(["suggest", Path.Combine(workspace.Source, "marked.txt")]);

		// Assert
		result.AssertExitCode(0);
		Assert.Equal(plain.StandardOutputBytes, result.StandardOutputBytes);
	}

	/// <summary>Every command-line and file error of <c>suggest</c> is one line on standard error and exit code 2.</summary>
	/// <param name="label">Which command line to use.</param>
	/// <param name="reason">A part of the line that says why.</param>
	[Theory]
	[MemberData(nameof(UsageErrors))]
	public void Run_UsageError_ExitsTwoWithOneLine(string label, string reason)
	{
		// Arrange
		using BundleWorkspace workspace = Samples();
		workspace.AddSourceBytes("bad.txt", [0xFF, 0x0A]);
		workspace.AddSource("long.txt", new string('x', 262_145));
		string sample = Sample(workspace);
		string[] arguments = label switch
		{
			"nothing" => ["suggest"],
			"only-options" => ["suggest", "--no-types"],
			"unknown-option" => ["suggest", sample, "--stats"],
			"output-without-value" => ["suggest", sample, "--output"],
			"output-before-option" => ["suggest", sample, "--output", "--no-types"],
			"output-twice" => ["suggest", sample, "--output", Path.Combine(workspace.Source, "a"), "--output", Path.Combine(workspace.Source, "b")],
			"no-types-twice" => ["suggest", sample, "--no-types", "--no-types"],
			"missing-sample" => ["suggest", sample, Path.Combine(workspace.Source, "none.txt")],
			"sample-is-a-directory" => ["suggest", workspace.Source],
			"sample-not-utf8" => ["suggest", Path.Combine(workspace.Source, "bad.txt")],
			"too-many-samples" => ["suggest", .. Enumerable.Repeat(sample, 17)],
			"sample-too-long" => ["suggest", Path.Combine(workspace.Source, "long.txt")],
			"output-in-a-missing-directory" => ["suggest", sample, "--output", Path.Combine(workspace.Source, "none", "a.textextract")],
			"output-is-a-directory" => ["suggest", sample, "--output", workspace.Source],
			_ => throw new ArgumentOutOfRangeException(nameof(label), label, "Unknown case."),
		};

		// Act
		ProbeResult result = workspace.RunWith(arguments);

		// Assert
		BundleAssert.UsageError(result);
		Assert.Empty(result.StandardOutputBytes);
		Assert.Contains(reason, result.StandardError, StringComparison.Ordinal);
	}

	/// <summary>A cancelled run ends with 130 and writes no file.</summary>
	[Fact]
	public void Run_Cancelled_Exits130()
	{
		// Arrange
		using BundleWorkspace workspace = Samples();
		string file = Path.Combine(workspace.Source, "made.textextract");
		using CancellationTokenSource cancellation = new();
		cancellation.Cancel();
		using MemoryStream output = new();
		using MemoryStream error = new();

		// Act
		int exitCode = ConverterApplication.Run(["suggest", Sample(workspace), "--output", file], output, error, cancellation.Token);

		// Assert
		Assert.Equal(130, exitCode);
		Assert.Empty(output.ToArray());
		Assert.False(File.Exists(file));
		Assert.Equal("error: cancelled\n", Encoding.UTF8.GetString(error.ToArray()));
	}

	private static BundleWorkspace Samples()
	{
		BundleWorkspace workspace = new();
		workspace.AddSource("sample.txt", SAMPLE);
		return workspace;
	}

	private static string Sample(BundleWorkspace workspace) => Path.Combine(workspace.Source, "sample.txt");
}
