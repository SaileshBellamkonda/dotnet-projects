// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Apps.Cli.TextExtract.Harness;

namespace GoldBull.Apps.Cli.TextExtract.Lint;

/// <summary>
/// Tests of what the <c>lint</c> command prints for templates that read without error (section 5 of docs/guide/textextract/cli.md): one
/// line per finding on standard output, then the counts by code and the final summary line; the findings of reading and of the
/// linter together, in the order of line, column and code; exit code 0 whatever the number of warnings.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LintOutputTests
{
	/// <summary>A template without findings gives the summary line alone and exit code 0.</summary>
	[Fact]
	public void Run_CleanTemplate_PrintsOnlyTheSummaryAndExitsZero()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource("a.textextract", LintSamples.CLEAN);

		// Act
		ProbeResult result = workspace.RunWith(["lint", workspace.Source]);

		// Assert
		result.AssertExitCode(0);
		Assert.Equal([LintSamples.Summary(1, 0, 0, 0)], result.ReportLines);
		Assert.Empty(result.StandardErrorBytes);
	}

	/// <summary>A finding of the linter is one line with the path, the position, the severity, the code and the message; a warning does not fail the run.</summary>
	[Fact]
	public void Run_DuplicateRule_PrintsTheFindingCountsAndSummaryAndExitsZero()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource("a.textextract", LintSamples.DUPLICATE_RULE);
		string path = Path.Combine(workspace.Source, "a.textextract");

		// Act
		ProbeResult result = workspace.RunWith(["lint", workspace.Source]);

		// Assert
		result.AssertExitCode(0);
		Assert.Equal(
			[
				LintSamples.Finding(path, 5, 0, "Warning", "TX0603", LintSamples.DUPLICATE_RULE_MESSAGE),
				LintSamples.CodeCount("TX0603", "Warning", 1),
				LintSamples.Summary(1, 0, 1, 0),
			],
			result.ReportLines);
		Assert.Empty(result.StandardErrorBytes);
	}

	/// <summary>
	/// The linter leaves out what reading already warns about, so the command prints the warnings and infos of reading together with the
	/// findings of the linter: a field no rule references (TX0112) is printed.
	/// </summary>
	[Fact]
	public void Run_FieldNoRuleReferences_PrintsTheWarningOfReading()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource("a.textextract", LintSamples.UNUSED_FIELD);
		string path = Path.Combine(workspace.Source, "a.textextract");

		// Act
		ProbeResult result = workspace.RunWith(["lint", workspace.Source]);

		// Assert
		result.AssertExitCode(0);
		Assert.Equal(
			[
				LintSamples.Finding(path, 3, 7, "Warning", "TX0112", LintSamples.UNUSED_FIELD_MESSAGE),
				LintSamples.CodeCount("TX0112", "Warning", 1),
				LintSamples.Summary(1, 0, 1, 0),
			],
			result.ReportLines);
	}

	/// <summary>A pattern that may backtrack catastrophically is a warning of the linter at the line of its rule.</summary>
	[Fact]
	public void Run_BacktrackingPattern_PrintsTheWarningAtTheRule()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource("a.textextract", LintSamples.BACKTRACKING);
		string path = Path.Combine(workspace.Source, "a.textextract");

		// Act
		ProbeResult result = workspace.RunWith(["lint", workspace.Source]);

		// Assert
		result.AssertExitCode(0);
		Assert.Equal(3, result.ReportLines.Count);
		Assert.StartsWith(path + ":4:0: Warning TX0604: The pattern of this rule may backtrack catastrophically", result.ReportLines[0], StringComparison.Ordinal);
		Assert.Equal(LintSamples.CodeCount("TX0604", "Warning", 1), result.ReportLines[1]);
		Assert.Equal(LintSamples.Summary(1, 0, 1, 0), result.ReportLines[2]);
	}

	/// <summary>An info does not fail the run, and a finding about a name is printed with the line and column of the name.</summary>
	[Fact]
	public void Run_InfoAboutAName_PrintsThePositionOfTheNameAndExitsZero()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource("a.textextract", LintSamples.KEYWORD_NAME);
		string path = Path.Combine(workspace.Source, "a.textextract");

		// Act
		ProbeResult result = workspace.RunWith(["lint", workspace.Source]);

		// Assert
		result.AssertExitCode(0);
		Assert.Equal(3, result.ReportLines.Count);
		Assert.StartsWith(path + ":2:7: Info TX0606: Field 'input' is spelled like a keyword of format version 2", result.ReportLines[0], StringComparison.Ordinal);
		Assert.Equal(LintSamples.CodeCount("TX0606", "Info", 1), result.ReportLines[1]);
		Assert.Equal(LintSamples.Summary(1, 0, 0, 1), result.ReportLines[2]);
	}

	/// <summary>The failing example of a template of format version 2 is a warning at the line of its <c>example</c> keyword.</summary>
	[Fact]
	public void Run_FailingExample_PrintsTheWarningOfTheExampleCheck()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource("a.textextract", LintSamples.FAILING_EXAMPLE);
		string path = Path.Combine(workspace.Source, "a.textextract");

		// Act
		ProbeResult result = workspace.RunWith(["lint", workspace.Source]);

		// Assert
		result.AssertExitCode(0);
		Assert.Equal(
			[
				LintSamples.Finding(path, 6, 1, "Warning", "TX1111", "Example 'bad cell': record 1, field 'MTU' expects 9000 and the input gives 1500."),
				LintSamples.CodeCount("TX1111", "Warning", 1),
				LintSamples.Summary(1, 0, 1, 0),
			],
			result.ReportLines);
	}

	/// <summary>The findings of reading and of the linter in one template are ordered together by line, then column, then code.</summary>
	[Fact]
	public void Run_FindingsOfReadingAndOfTheLinter_AreOrderedByLineColumnAndCode()
	{
		// Arrange
		const string Template = "textextract 1\nfield input `\\S+`\nfield B `\\S+`\nstate Start\n  match `{{input}}` then emit\n  match `{{input}}` then emit\n";
		using BundleWorkspace workspace = new();
		workspace.AddSource("a.textextract", Template);
		string path = Path.Combine(workspace.Source, "a.textextract");

		// Act
		ProbeResult result = workspace.RunWith(["lint", workspace.Source]);

		// Assert
		result.AssertExitCode(0);
		string[] findingLines = [.. result.ReportLines.Where(static line => line.Contains(": Warning ", StringComparison.Ordinal) || line.Contains(": Info ", StringComparison.Ordinal))];
		Assert.Equal(["Info TX0606:", "Warning TX0112:", "Warning TX0603:"], findingLines.Select(static line => string.Join(' ', line.Split(' ').Skip(1).Take(2))));
		Assert.StartsWith(path + ":2:7: Info TX0606:", findingLines[0], StringComparison.Ordinal);
		Assert.StartsWith(path + ":3:7: Warning TX0112:", findingLines[1], StringComparison.Ordinal);
		Assert.StartsWith(path + ":6:0: Warning TX0603:", findingLines[2], StringComparison.Ordinal);
		Assert.Equal(LintSamples.Summary(1, 0, 2, 1), result.ReportLines[^1]);
	}

	/// <summary>The counts by code list each code with each severity once, in the ordinal order of the code, and add up over the templates.</summary>
	[Fact]
	public void Run_SeveralTemplates_CountsByCodeAddUpInCodeOrder()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource("a.textextract", LintSamples.DUPLICATE_RULE);
		workspace.AddSource("b.textextract", LintSamples.UNUSED_FIELD);
		workspace.AddSource("c.textextract", LintSamples.DUPLICATE_RULE);
		workspace.AddSource("d.textextract", LintSamples.KEYWORD_NAME);

		// Act
		ProbeResult result = workspace.RunWith(["lint", workspace.Source]);

		// Assert
		result.AssertExitCode(0);
		Assert.Equal(
			[
				LintSamples.CodeCount("TX0112", "Warning", 1),
				LintSamples.CodeCount("TX0603", "Warning", 2),
				LintSamples.CodeCount("TX0606", "Info", 1),
				LintSamples.Summary(4, 0, 3, 1),
			],
			[.. result.ReportLines.TakeLast(4)]);
		Assert.Equal(8, result.ReportLines.Count);
	}

	/// <summary>The report is UTF-8 without a byte-order mark and with line feeds only, also for a path with characters outside ASCII.</summary>
	[Fact]
	public void Run_PathWithNonAsciiCharacters_WritesUtf8WithoutByteOrderMarkAndWithLineFeeds()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource("é-日本.textextract", LintSamples.DUPLICATE_RULE);

		// Act
		ProbeResult result = workspace.RunWith(["lint", workspace.Source]);

		// Assert
		result.AssertExitCode(0);
		byte[] bytes = result.StandardOutputBytes;
		Assert.NotEmpty(bytes);
		Assert.False(bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF, "Standard output starts with a byte-order mark.");
		Assert.DoesNotContain((byte)'\r', bytes);
		Assert.Equal((byte)'\n', bytes[^1]);
		Assert.Contains("é-日本.textextract:5:0: Warning TX0603: ", result.StandardOutput, StringComparison.Ordinal);
	}

	/// <summary>The same arguments and files give the same report, byte for byte.</summary>
	[Fact]
	public void Run_SameFilesTwice_GiveTheSameBytes()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource("a.textextract", LintSamples.DUPLICATE_RULE);
		workspace.AddSource("b.textextract", LintSamples.UNUSED_FIELD);
		workspace.AddSource("sub/c.textextract", LintSamples.FAILING_EXAMPLE);

		// Act
		ProbeResult first = workspace.RunWith(["lint", workspace.Source]);
		ProbeResult second = workspace.RunWith(["lint", workspace.Source]);

		// Assert
		first.AssertExitCode(0);
		Assert.Equal(first.StandardOutputBytes, second.StandardOutputBytes);
	}

	/// <summary>Linting changes nothing in the directory it reads.</summary>
	[Fact]
	public void Run_AnyTemplates_ChangesNothingInTheDirectory()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource("a.textextract", LintSamples.DUPLICATE_RULE);
		workspace.AddSource("b.textextract", LintSamples.INVALID_PATTERN);
		TreeSnapshot before = workspace.SnapshotSource();

		// Act
		ProbeResult result = workspace.RunWith(["lint", workspace.Source]);

		// Assert
		Assert.NotEqual(2, result.ExitCode);
		before.AssertSameAs(workspace.SnapshotSource(), "The source directory");
		Assert.False(Directory.Exists(workspace.Output), "The output directory was created.");
	}
}
