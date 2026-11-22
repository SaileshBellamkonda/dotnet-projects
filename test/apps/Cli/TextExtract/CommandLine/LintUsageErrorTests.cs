// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Apps.Cli.TextExtract.Harness;
using GoldBull.Apps.Cli.TextExtract.Lint;

namespace GoldBull.Apps.Cli.TextExtract.CommandLine;

/// <summary>
/// Tests of every usage error of the <c>lint</c> command (section 5 of docs/guide/textextract/cli.md): exit code 2, one line on standard error,
/// nothing on standard output and nothing changed in the directories given.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LintUsageErrorTests
{
	/// <summary>Gets the labels of the command lines that are refused before any path is looked at.</summary>
	public static TheoryData<string> CommandLineErrors =>
	new()
	{
		"no-path",
		"no-path-with-ceiling",
		"unknown-option",
		"unknown-option-with-value",
		"ceiling-without-value",
		"ceiling-value-looks-like-an-option",
		"ceiling-repeated-for-the-same-code",
		"ceiling-repeated-for-the-same-code-and-value",
		"ceiling-without-equals-sign",
		"ceiling-without-code",
		"ceiling-without-count",
		"ceiling-with-negative-count",
		"ceiling-with-signed-count",
		"ceiling-with-blank-in-count",
		"ceiling-with-fractional-count",
		"ceiling-with-count-beyond-int",
		"ceiling-with-hexadecimal-count",
		"ceiling-with-lower-case-code",
		"ceiling-with-short-code",
		"ceiling-with-long-code",
		"ceiling-with-unknown-code",
		"ceiling-with-code-of-the-importer",
		"ceiling-with-two-equals-signs",
	};

	/// <summary>Gets the labels of the words that are not the name of a command.</summary>
	public static TheoryData<string> UnknownCommands =>
	new()
	{
		"wrong-case-convert",
		"wrong-case-lint",
		"prefix-of-lint",
		"lint-with-suffix",
		"empty-word",
	};

	/// <summary>Every command-line error of <c>lint</c> is a usage error that prints no report.</summary>
	/// <param name="label">Which command line to use.</param>
	[Theory]
	[MemberData(nameof(CommandLineErrors))]
	public void Run_CommandLineError_ExitsTwoWithOneErrorLineAndNoReport(string label)
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource("a.textextract", LintSamples.DUPLICATE_RULE);
		TreeSnapshot sourceBefore = workspace.SnapshotSource();

		// Act
		ProbeResult result = workspace.RunWith(ArgumentsFor(label, workspace.Source));

		// Assert
		BundleAssert.UsageError(result);
		Assert.Empty(result.StandardOutputBytes);
		sourceBefore.AssertSameAs(workspace.SnapshotSource(), "The source directory");
	}

	/// <summary>A path that does not exist is a usage error, also when it comes after a path that does; no report is printed for the first one.</summary>
	[Fact]
	public void Run_PathThatDoesNotExist_ExitsTwoAndNamesIt()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource("a.textextract", LintSamples.DUPLICATE_RULE);
		string missing = Path.Combine(workspace.Root, "no-such-path");

		// Act
		ProbeResult result = workspace.RunWith(["lint", workspace.Source, missing]);

		// Assert
		BundleAssert.UsageError(result);
		Assert.Empty(result.StandardOutputBytes);
		Assert.Contains("'" + missing + "'", result.StandardError, StringComparison.Ordinal);
	}

	/// <summary>The first path that cannot be used is the one reported.</summary>
	[Fact]
	public void Run_TwoPathsThatDoNotExist_NamesTheFirst()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		string first = Path.Combine(workspace.Root, "first");
		string second = Path.Combine(workspace.Root, "second");

		// Act
		ProbeResult result = workspace.RunWith(["lint", first, second]);

		// Assert
		BundleAssert.UsageError(result);
		Assert.Contains("'" + first + "'", result.StandardError, StringComparison.Ordinal);
		Assert.DoesNotContain("second", result.StandardError, StringComparison.Ordinal);
	}

	/// <summary>A directory that holds no template is a usage error: a mistyped location must not pass as a clean run.</summary>
	[Fact]
	public void Run_DirectoryWithoutTemplate_ExitsTwo()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource("index.textextract-catalog", "catalog 1\n");
		workspace.AddSource("notes.txt", "text\n");
		workspace.AddSourceDirectory("empty");

		// Act
		ProbeResult result = workspace.RunWith(["lint", workspace.Source]);

		// Assert
		BundleAssert.UsageError(result);
		Assert.Empty(result.StandardOutputBytes);
		Assert.Contains("'" + workspace.Source + "'", result.StandardError, StringComparison.Ordinal);
	}

	/// <summary>An empty directory among several paths is refused as well, before the other paths are linted.</summary>
	[Fact]
	public void Run_EmptyDirectoryAmongSeveralPaths_ExitsTwoWithNoReport()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource("good/a.textextract", LintSamples.DUPLICATE_RULE);
		workspace.AddSourceDirectory("empty");

		// Act
		ProbeResult result = workspace.RunWith(["lint", Path.Combine(workspace.Source, "good"), Path.Combine(workspace.Source, "empty")]);

		// Assert
		BundleAssert.UsageError(result);
		Assert.Empty(result.StandardOutputBytes);
	}

	/// <summary>The word that names the command is case-sensitive and must be one of the commands.</summary>
	/// <param name="label">Which word to use.</param>
	[Theory]
	[MemberData(nameof(UnknownCommands))]
	public void Run_UnknownCommandWord_ExitsTwoAndNamesBothCommands(string label)
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource("a.textextract", LintSamples.CLEAN);

		// Act
		ProbeResult result = workspace.RunWith([CommandWord(label), workspace.Source]);

		// Assert
		BundleAssert.UsageError(result);
		Assert.Contains("convert", result.StandardError, StringComparison.Ordinal);
		Assert.Contains("lint", result.StandardError, StringComparison.Ordinal);
	}

	/// <summary>Without any argument the usage line names the commands that read a collection and lint files.</summary>
	[Fact]
	public void Run_NoArguments_NamesBothCommands()
	{
		// Arrange
		using BundleWorkspace workspace = new();

		// Act
		ProbeResult result = workspace.RunWith([]);

		// Assert
		BundleAssert.UsageError(result);
		Assert.Contains("convert", result.StandardError, StringComparison.Ordinal);
		Assert.Contains("lint", result.StandardError, StringComparison.Ordinal);
	}

	/// <summary>The usage line of a missing or unknown command word is one line that gives the synopsis of every command and says which command keeps the licence notice of a published collection.</summary>
	[Fact]
	public void Run_MissingOrUnknownCommandWord_GivesTheSynopsisOfEveryCommand()
	{
		// Arrange
		const string Synopsis = "convert <source-directory> <output-directory> [--tag <tag>] [--source-prefix <prefix>] [--platforms <file>] | lint (<path>... | --catalog <dir> [<path>...]) [--max-warnings <code>=<count>]... | import <template.textfsm> <output.textextract> | run (<template> | --catalog <dir> --platform <platform> --command <command>) <input|-> [--format json|csv] [--stats] [--trace (holds input text)] [--strict-types] | schema (<template> | --catalog <dir> --platform <platform> --command <command>) | test <bundle-dir> <fixtures-dir> | suggest <sample>... [--no-types] [--output <file>] | lsp [--stdio] (a published template collection is converted with 'convert', which keeps its licence notice)";
		using BundleWorkspace workspace = new();

		// Act
		ProbeResult missing = workspace.RunWith([]);
		ProbeResult unknown = workspace.RunWith(["frobnicate", workspace.Source]);

		// Assert
		BundleAssert.UsageError(missing);
		BundleAssert.UsageError(unknown);
		Assert.Equal(["error: missing command; usage: " + Synopsis], missing.ErrorLines);
		Assert.Equal(["error: unknown command 'frobnicate'; usage: " + Synopsis], unknown.ErrorLines);
	}

	/// <summary>An option of <c>convert</c> is not an option of <c>lint</c>, and an option of <c>lint</c> is not one of <c>convert</c>.</summary>
	[Fact]
	public void Run_OptionOfTheOtherCommand_IsUnknown()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddMinimalCollection();

		// Act
		ProbeResult lint = workspace.RunWith(["lint", workspace.Source, "--tag", "v1"]);
		ProbeResult convert = workspace.RunWith(["convert", workspace.Source, workspace.Output, "--max-warnings", "TX0603=1"]);

		// Assert
		BundleAssert.UsageError(lint);
		BundleAssert.UsageError(convert);
		Assert.False(Directory.Exists(workspace.Output) || File.Exists(workspace.Output), "The output directory was created.");
	}

	private static string CommandWord(string label)
	{
		return label switch
		{
			"wrong-case-convert" => "Convert",
			"wrong-case-lint" => "LINT",
			"prefix-of-lint" => "lin",
			"lint-with-suffix" => "linter",
			"empty-word" => string.Empty,
			_ => throw new ArgumentOutOfRangeException(nameof(label), label, "Unknown case."),
		};
	}

	private static string[] ArgumentsFor(string label, string source)
	{
		return label switch
		{
			"no-path" => ["lint"],
			"no-path-with-ceiling" => ["lint", "--max-warnings", "TX0603=1"],
			"unknown-option" => ["lint", source, "--bogus"],
			"unknown-option-with-value" => ["lint", source, "--bogus", "value"],
			"ceiling-without-value" => ["lint", source, "--max-warnings"],
			"ceiling-value-looks-like-an-option" => ["lint", source, "--max-warnings", "--other"],
			"ceiling-repeated-for-the-same-code" => ["lint", source, "--max-warnings", "TX0603=1", "--max-warnings", "TX0603=2"],
			"ceiling-repeated-for-the-same-code-and-value" => ["lint", source, "--max-warnings", "TX0603=1", "--max-warnings", "TX0603=1"],
			"ceiling-without-equals-sign" => ["lint", source, "--max-warnings", "TX0603"],
			"ceiling-without-code" => ["lint", source, "--max-warnings", "=5"],
			"ceiling-without-count" => ["lint", source, "--max-warnings", "TX0603="],
			"ceiling-with-negative-count" => ["lint", source, "--max-warnings", "TX0603=-1"],
			"ceiling-with-signed-count" => ["lint", source, "--max-warnings", "TX0603=+1"],
			"ceiling-with-blank-in-count" => ["lint", source, "--max-warnings", "TX0603= 1"],
			"ceiling-with-fractional-count" => ["lint", source, "--max-warnings", "TX0603=1.5"],
			"ceiling-with-count-beyond-int" => ["lint", source, "--max-warnings", "TX0603=99999999999"],
			"ceiling-with-hexadecimal-count" => ["lint", source, "--max-warnings", "TX0603=0x10"],
			"ceiling-with-lower-case-code" => ["lint", source, "--max-warnings", "tx0603=1"],
			"ceiling-with-short-code" => ["lint", source, "--max-warnings", "TX603=1"],
			"ceiling-with-long-code" => ["lint", source, "--max-warnings", "TX00603=1"],
			"ceiling-with-unknown-code" => ["lint", source, "--max-warnings", "TX9999=1"],
			"ceiling-with-code-of-the-importer" => ["lint", source, "--max-warnings", "TX3051=1"],
			"ceiling-with-two-equals-signs" => ["lint", source, "--max-warnings", "TX0603=1=2"],
			_ => throw new ArgumentOutOfRangeException(nameof(label), label, "Unknown case."),
		};
	}
}
