// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using GoldBull.Apps.Cli.TextExtract.Harness;

namespace GoldBull.Apps.Cli.TextExtract.CommandLine;

public sealed partial class RunCommandTests
{
	/// <summary>Gets the labels of the command lines of <c>run</c> that are usage errors.</summary>
	public static TheoryData<string, string> UsageErrors =>
	new()
	{
		{ "nothing", "missing argument; usage: run (<template>" },
		{ "template-only", "missing argument; usage: run (<template>" },
		{ "surplus", "surplus argument" },
		{ "unknown-option", "unknown option '--frobnicate'" },
		{ "format-without-value", "option '--format' needs a value" },
		{ "format-unknown", "the format 'xml' is not 'json' or 'csv'" },
		{ "format-twice", "option '--format' is given more than once" },
		{ "stats-twice", "option '--stats' is given more than once" },
		{ "platform-without-catalog", "need '--catalog'" },
		{ "catalog-without-platform", "option '--catalog' needs '--platform' and '--command'" },
		{ "catalog-without-command", "option '--catalog' needs '--platform' and '--command'" },
		{ "catalog-with-two-positionals", "surplus argument" },
		{ "missing-template-file", "the template file '" },
		{ "missing-input-file", "none.txt' does not exist" },
		{ "input-is-a-directory", "' is a directory" },
		{ "input-not-utf8", "bad.txt' is not valid UTF-8" },
		{ "template-is-a-directory", "src' is a directory" },
		{ "catalog-template-not-utf8", "broken.textextract' is not valid UTF-8" },
	};

	/// <summary>Every command-line and file error of <c>run</c> is one line on standard error and exit code 2.</summary>
	/// <param name="label">Which command line to use.</param>
	/// <param name="reason">A part of the line that says why.</param>
	[Theory]
	[MemberData(nameof(UsageErrors))]
	public void Run_UsageError_ExitsTwoWithOneLine(string label, string reason)
	{
		// Arrange
		using BundleWorkspace workspace = Ports("eth0 1500\n");
		workspace.AddSourceBytes("bad.txt", [0xFF, 0x0A]);
		workspace.AddSource("index.textextract-catalog", "catalog 1\nentry `lab` `show x` uses broken\n");
		workspace.AddSourceBytes("broken.textextract", [0xFF, 0x0A]);
		string template = Template(workspace);
		string input = Input(workspace);
		string[] arguments = label switch
		{
			"nothing" => ["run"],
			"template-only" => ["run", template],
			"surplus" => ["run", template, input, input],
			"unknown-option" => ["run", template, input, "--frobnicate"],
			"format-without-value" => ["run", template, input, "--format"],
			"format-unknown" => ["run", template, input, "--format", "xml"],
			"format-twice" => ["run", template, input, "--format", "csv", "--format", "json"],
			"stats-twice" => ["run", template, input, "--stats", "--stats"],
			"platform-without-catalog" => ["run", template, input, "--platform", "lab"],
			"catalog-without-platform" => ["run", "--catalog", workspace.Source, "--command", "show x", input],
			"catalog-without-command" => ["run", "--catalog", workspace.Source, "--platform", "lab", input],
			"catalog-with-two-positionals" => ["run", "--catalog", workspace.Source, "--platform", "lab", "--command", "show x", template, input],
			"missing-template-file" => ["run", Path.Combine(workspace.Source, "none.textextract"), input],
			"missing-input-file" => ["run", template, Path.Combine(workspace.Source, "none.txt")],
			"input-is-a-directory" => ["run", template, workspace.Source],
			"input-not-utf8" => ["run", template, Path.Combine(workspace.Source, "bad.txt")],
			"template-is-a-directory" => ["run", workspace.Source, input],
			"catalog-template-not-utf8" => ["run", "--catalog", workspace.Source, "--platform", "lab", "--command", "show x", input],
			_ => throw new ArgumentOutOfRangeException(nameof(label), label, "Unknown case."),
		};

		// Act
		ProbeResult result = workspace.RunWith(arguments);

		// Assert
		BundleAssert.UsageError(result);
		Assert.Empty(result.StandardOutputBytes);
		Assert.StartsWith("error: ", result.StandardError, StringComparison.Ordinal);
		Assert.Contains(reason, result.StandardError, StringComparison.Ordinal);
	}

	/// <summary>Standard input that cannot be read is a usage error.</summary>
	[Fact]
	public void Run_UnreadableStandardInput_ExitsTwo()
	{
		// Arrange
		using BundleWorkspace workspace = Ports(string.Empty);
		using FailingStream input = new();
		using MemoryStream output = new();
		using MemoryStream error = new();

		// Act
		int exitCode = RunCommand.Run(["run", Template(workspace), "-"], () => input, output, error, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(2, exitCode);
		Assert.Empty(output.ToArray());
		Assert.Equal("error: cannot read '-': the pipe broke\n", Encoding.UTF8.GetString(error.ToArray()));
	}

	/// <summary>A cancelled run ends with 130 and writes no output.</summary>
	[Fact]
	public void Run_Cancelled_Exits130()
	{
		// Arrange
		using BundleWorkspace workspace = Ports("eth0 1500\n");
		using CancellationTokenSource cancellation = new();
		cancellation.Cancel();
		using MemoryStream output = new();
		using MemoryStream error = new();

		// Act
		int exitCode = ConverterApplication.Run(["run", Template(workspace), Input(workspace)], output, error, cancellation.Token);

		// Assert
		Assert.Equal(130, exitCode);
		Assert.Empty(output.ToArray());
		Assert.Equal("error: cancelled\n", Encoding.UTF8.GetString(error.ToArray()));
	}

	/// <summary>
	/// A cancellation that arrives while standard input is read ends the run before anything is written, even when the input is
	/// shorter than the engine's cancellation interval.
	/// </summary>
	[Fact]
	public void Run_CancelledWhileReadingStandardInput_WritesNothing()
	{
		// Arrange
		using BundleWorkspace workspace = Ports(string.Empty);
		using CancellationTokenSource cancellation = new();
		using CancellingStream input = new(cancellation, "eth0 1500\n"u8.ToArray());
		using MemoryStream output = new();
		using MemoryStream error = new();

		// Act
		Action act = () => RunCommand.Run(["run", Template(workspace), "-"], () => input, output, error, cancellation.Token);

		// Assert
		Assert.Throws<OperationCanceledException>(act);
		Assert.Empty(output.ToArray());
		Assert.Empty(error.ToArray());
	}
}
