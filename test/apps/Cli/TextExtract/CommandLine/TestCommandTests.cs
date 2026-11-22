// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;
using GoldBull.Apps.Cli.TextExtract.Harness;

namespace GoldBull.Apps.Cli.TextExtract.CommandLine;

/// <summary>
/// Tests of the <c>test</c> command: each fixture input is run with the templates that the catalog of a bundle selects for its
/// platform and command, and the records are compared with the expected ones.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TestCommandTests
{
	private const string CATALOG = "catalog 1\nentry `lab` `show int(erfaces)?` uses names, sizes\nentry `lab` `show broken` uses broken\nentry `lab` `show gone` uses gone\nentry `lab` `show abort` uses abort\n";

	private const string NAMES = "textextract 1\nfield ID `\\d+` key\nfield NAME `eth\\d+`\nstate Start\n  match `{{ID}} {{NAME}}$` then emit\n";

	private const string SIZES = "textextract 2\nfield ID `\\d+` key\nfield MTU `\\d+` as int\nstate Start\n  match `{{ID}} mtu {{MTU}}$` then emit\n";

	private const string RAW = "1 eth0\n1 mtu 1500\n2 eth1\n";

	private const string EXPECTED = """[{"ID": "1", "NAME": "eth0", "MTU": 1500}, {"ID": "2", "NAME": "eth1"}]""";

	/// <summary>Gets the labels of the command lines of <c>test</c> that are usage errors.</summary>
	public static TheoryData<string, string> UsageErrors =>
	new()
	{
		{ "nothing", "missing argument; usage: test <bundle-dir> <fixtures-dir>" },
		{ "one", "missing argument; usage: test <bundle-dir> <fixtures-dir>" },
		{ "surplus", "surplus argument 'extra'" },
		{ "option", "unknown option '--stats'" },
		{ "no-bundle", "the catalog directory '" },
		{ "no-catalog", "has no 'index.textextract-catalog' file" },
		{ "no-fixtures-directory", "none' does not exist" },
		{ "catalog-not-utf8", "index.textextract-catalog' is not valid UTF-8" },
		{ "no-fixtures", "holds no fixture" },
	};

	/// <summary>
	/// Every case passes: the exit code is 0 and the summary counts the cases; layout, key order, string escapes and a byte-order
	/// mark of the expected file do not matter.
	/// </summary>
	[Fact]
	public void Run_MatchingFixtures_ExitsZero()
	{
		// Arrange
		using BundleWorkspace workspace = Bundle();
		Fixture(workspace, "lab/show_interfaces/basic", RAW, EXPECTED);
		Fixture(workspace, "lab/show_int/reordered", RAW, """[ {"MTU": 1500, "NAME": "eth\u0030", "ID": "1"},{"NAME":"eth1","ID":"2"} ]""");
		workspace.AddSource("fixtures/lab/show_int/marked.raw", RAW);
		workspace.AddSourceBytes("fixtures/lab/show_int/marked.json", [0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes(EXPECTED)]);

		// Act
		ProbeResult result = Run(workspace);

		// Assert
		result.AssertExitCode(0);
		Assert.Equal(["tested 3 cases; 0 failed."], result.ReportLines);
		Assert.Empty(result.StandardErrorBytes);
	}

	/// <summary>Each failing case has one line that names it and says why, in the order of the paths; passing cases have none.</summary>
	[Fact]
	public void Run_FailingFixtures_WritesOneLineForEach()
	{
		// Arrange
		using BundleWorkspace workspace = Bundle();
		Fixture(workspace, "lab/show_abort/abort", "stop\n", "[]");
		Fixture(workspace, "lab/show_broken/broken", "x\n", "[]");
		Fixture(workspace, "lab/show_gone/gone", "x\n", "[]");
		Fixture(workspace, "lab/show_interfaces/extra", RAW, """[{"ID": "1", "NAME": "eth0", "MTU": 1500, "X": 1}, {"ID": "2", "NAME": "eth1"}]""");
		Fixture(workspace, "lab/show_interfaces/fewer", RAW, """[{"ID": "1", "NAME": "eth0", "MTU": 1500}]""");
		Fixture(workspace, "lab/show_interfaces/other", RAW, """[{"ID": "1", "NAME": "eth0", "MTU": 1500}, {"ID": "2", "NAME": "eth2"}]""");
		Fixture(workspace, "lab/show_interfaces/passes", RAW, EXPECTED);
		Fixture(workspace, "lab/show_interfaces/spelling", RAW, """[{"ID": "1", "NAME": "eth0", "MTU": 1500.0}, {"ID": "2", "NAME": "eth1"}]""");
		Fixture(workspace, "lab/show_interfaces/text", RAW, """{"records": []}""");
		Fixture(workspace, "lab/show_interfaces/unreadable", RAW, "[1,");
		Fixture(workspace, "lab/show_version/nothing", "x\n", "[]");
		Fixture(workspace, "router/show_interfaces/platform", RAW, EXPECTED);

		// Act
		ProbeResult result = Run(workspace);

		// Assert
		result.AssertExitCode(1);
		IReadOnlyList<string> lines = result.ReportLines;
		Assert.Equal(12, lines.Count);
		Assert.Equal("lab/show_abort/abort: the extraction failed: TX1001 Extraction aborted by the rule at template line 4 in state 'Start' (no): input line 1 is 'stop'.", lines[0]);
		Assert.StartsWith("lab/show_broken/broken: the templates cannot be read: TX2015 ", lines[1], StringComparison.Ordinal);
		Assert.StartsWith("lab/show_gone/gone: the templates cannot be read: TX2014 ", lines[2], StringComparison.Ordinal);
		Assert.Equal("lab/show_interfaces/extra: record 1 differs", lines[3]);
		Assert.Equal("lab/show_interfaces/fewer: expected 1 records, got 2", lines[4]);
		Assert.Equal("lab/show_interfaces/other: record 2 differs", lines[5]);
		Assert.Equal("lab/show_interfaces/spelling: record 1 differs", lines[6]);
		Assert.Equal("lab/show_interfaces/text: the expected file does not hold an array", lines[7]);
		Assert.StartsWith("lab/show_interfaces/unreadable: the expected file is not valid JSON: ", lines[8], StringComparison.Ordinal);
		Assert.Equal("lab/show_version/nothing: no entry of the catalog matches the platform 'lab' and the command 'show version'", lines[9]);
		Assert.Equal("router/show_interfaces/platform: no entry of the catalog matches the platform 'router' and the command 'show interfaces'", lines[10]);
		Assert.Equal("tested 12 cases; 11 failed.", lines[11]);
	}

	/// <summary>Lists are compared item by item and in order, and a value of another kind is a difference.</summary>
	[Fact]
	public void Run_ListAndBooleanValues_AreComparedExactly()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource("bundle/index.textextract-catalog", "catalog 1\nentry `lab` `show tags` uses tags\n");
		workspace.AddSource("bundle/tags.textextract", "textextract 2\nfield UP `true|false` as bool\nfield TAG `\\w+` collect\nstate Start\n  match `up {{UP}}$`\n  match `tag {{TAG}}$`\n  match `end$` then emit\n");
		string raw = "up true\ntag a\ntag b\nend\n";
		Fixture(workspace, "lab/show_tags/equal", raw, """[{"UP": true, "TAG": ["a", "b"]}]""");
		Fixture(workspace, "lab/show_tags/false", raw, """[{"UP": false, "TAG": ["a", "b"]}]""");
		Fixture(workspace, "lab/show_tags/reordered", raw, """[{"UP": true, "TAG": ["b", "a"]}]""");
		Fixture(workspace, "lab/show_tags/short", raw, """[{"UP": true, "TAG": ["a"]}]""");

		// Act
		ProbeResult result = Run(workspace);

		// Assert
		result.AssertExitCode(1);
		Assert.Equal(
			[
				"lab/show_tags/false: record 1 differs",
				"lab/show_tags/reordered: record 1 differs",
				"lab/show_tags/short: record 1 differs",
				"tested 4 cases; 3 failed.",
			],
			result.ReportLines);
	}

	/// <summary>An expected string whose escapes are not valid UTF-16 fails its case and ends nothing else.</summary>
	[Fact]
	public void Run_ExpectedStringThatIsNotText_FailsTheCase()
	{
		// Arrange
		using BundleWorkspace workspace = Bundle();
		Fixture(workspace, "lab/show_interfaces/broken-escape", RAW, """[{"ID": "\ud800", "NAME": "eth0", "MTU": 1500}, {"ID": "2", "NAME": "eth1"}]""");
		Fixture(workspace, "lab/show_interfaces/passes", RAW, EXPECTED);

		// Act
		ProbeResult result = Run(workspace);

		// Assert
		result.AssertExitCode(1);
		Assert.Equal(
			[
				"lab/show_interfaces/broken-escape: record 1 holds a string that is not valid text",
				"tested 2 cases; 1 failed.",
			],
			result.ReportLines);
	}

	/// <summary>An input without its expected file, and an expected file without its input, are failing cases.</summary>
	[Fact]
	public void Run_HalfAFixture_Fails()
	{
		// Arrange
		using BundleWorkspace workspace = Bundle();
		workspace.AddSource("fixtures/lab/show_interfaces/input-only.raw", RAW);
		workspace.AddSource("fixtures/lab/show_interfaces/json-only.json", EXPECTED);

		// Act
		ProbeResult result = Run(workspace);

		// Assert
		result.AssertExitCode(1);
		Assert.Equal(
			[
				"lab/show_interfaces/input-only: the expected file 'input-only.json' does not exist",
				"lab/show_interfaces/json-only: the input file 'json-only.raw' does not exist",
				"tested 2 cases; 2 failed.",
			],
			result.ReportLines);
	}

	/// <summary>The reason of a failed case names the first error, and does not fail itself when there is none.</summary>
	/// <param name="severity">The severity of the only diagnostic, or <see langword="null"/> for no diagnostic.</param>
	/// <param name="expected">The reason.</param>
	[Theory]
	[InlineData(null, "the extraction failed without a diagnostic")]
	[InlineData(DiagnosticSeverity.Warning, "the extraction failed without a diagnostic")]
	[InlineData(DiagnosticSeverity.Error, "the extraction failed: TX1010 No rule matched.")]
	public void Reason_FailureWithOrWithoutAnError_IsAMessage(DiagnosticSeverity? severity, string expected)
	{
		// Arrange
		Diagnostic[] diagnostics = severity is { } value ? [new Diagnostic("TX1010", value, "No rule matched.", 1, 1)] : [];

		// Act
		string reason = TestCommand.Reason("the extraction failed", diagnostics);

		// Assert
		Assert.Equal(expected, reason);
	}

	/// <summary>A template of the bundle that cannot be read is a usage error, as it is for run.</summary>
	[Fact]
	public void Run_UnreadableTemplate_ExitsTwo()
	{
		// Arrange
		using BundleWorkspace workspace = Bundle();
		workspace.AddSourceBytes("bundle/names.textextract", [0xFF, 0x0A]);
		Fixture(workspace, "lab/show_interfaces/basic", RAW, EXPECTED);

		// Act
		ProbeResult result = Run(workspace);

		// Assert
		BundleAssert.UsageError(result);
		Assert.Empty(result.StandardOutputBytes);
		Assert.Contains("names.textextract' is not valid UTF-8", result.StandardError, StringComparison.Ordinal);
	}

	/// <summary>A catalog with an error ends the run with its diagnostics.</summary>
	[Fact]
	public void Run_BrokenCatalog_ExitsOne()
	{
		// Arrange
		using BundleWorkspace workspace = Bundle();
		workspace.AddSource("bundle/index.textextract-catalog", "catalog 1\nentry `lab`\n");
		Fixture(workspace, "lab/show_interfaces/basic", RAW, EXPECTED);

		// Act
		ProbeResult result = Run(workspace);

		// Assert
		result.AssertExitCode(1);
		Assert.Empty(result.StandardOutputBytes);
		Assert.Contains("TX2012", result.StandardError, StringComparison.Ordinal);
	}

	/// <summary>Every command-line and directory error of <c>test</c> is one line on standard error and exit code 2.</summary>
	/// <param name="label">Which command line to use.</param>
	/// <param name="reason">A part of the line that says why.</param>
	[Theory]
	[MemberData(nameof(UsageErrors))]
	public void Run_UsageError_ExitsTwoWithOneLine(string label, string reason)
	{
		// Arrange
		using BundleWorkspace workspace = Bundle();
		string bundle = Path.Combine(workspace.Source, "bundle");
		string fixtures = Path.Combine(workspace.Source, "fixtures");
		workspace.AddSourceDirectory("fixtures/lab/show_interfaces");
		workspace.AddSource("fixtures/lab/show_interfaces/notes.txt", "x\n");
		workspace.AddSourceDirectory("empty");
		workspace.AddSourceBytes("latin/index.textextract-catalog", [0xFF, 0x0A]);
		string[] arguments = label switch
		{
			"nothing" => ["test"],
			"one" => ["test", bundle],
			"surplus" => ["test", bundle, fixtures, "extra"],
			"option" => ["test", bundle, fixtures, "--stats"],
			"no-bundle" => ["test", Path.Combine(workspace.Source, "none"), fixtures],
			"no-catalog" => ["test", Path.Combine(workspace.Source, "empty"), fixtures],
			"no-fixtures-directory" => ["test", bundle, Path.Combine(workspace.Source, "none")],
			"no-fixtures" => ["test", bundle, fixtures],
			"catalog-not-utf8" => ["test", Path.Combine(workspace.Source, "latin"), fixtures],
			_ => throw new ArgumentOutOfRangeException(nameof(label), label, "Unknown case."),
		};

		// Act
		ProbeResult result = workspace.RunWith(arguments);

		// Assert
		BundleAssert.UsageError(result);
		Assert.Empty(result.StandardOutputBytes);
		Assert.Contains(reason, result.StandardError, StringComparison.Ordinal);
	}

	/// <summary>A cancelled run ends with 130 and writes no report.</summary>
	[Fact]
	public void Run_Cancelled_Exits130()
	{
		// Arrange
		using BundleWorkspace workspace = Bundle();
		Fixture(workspace, "lab/show_interfaces/basic", RAW, EXPECTED);
		using CancellationTokenSource cancellation = new();
		cancellation.Cancel();
		using MemoryStream output = new();
		using MemoryStream error = new();

		// Act
		int exitCode = ConverterApplication.Run(["test", Path.Combine(workspace.Source, "bundle"), Path.Combine(workspace.Source, "fixtures")], output, error, cancellation.Token);

		// Assert
		Assert.Equal(130, exitCode);
		Assert.Empty(output.ToArray());
		Assert.Equal("error: cancelled\n", Encoding.UTF8.GetString(error.ToArray()));
	}

	private static BundleWorkspace Bundle()
	{
		BundleWorkspace workspace = new();
		workspace.AddSource("bundle/index.textextract-catalog", CATALOG);
		workspace.AddSource("bundle/names.textextract", NAMES);
		workspace.AddSource("bundle/sizes.textextract", SIZES);
		workspace.AddSource("bundle/broken.textextract", "textextract 1\nfield A `(`\nstate Start\n  match `{{A}}` then emit\n");
		workspace.AddSource("bundle/abort.textextract", "textextract 1\nfield A `\\S+`\nstate Start\n  match `stop` then abort \"no\"\n  match `{{A}}$` then emit\n");
		return workspace;
	}

	private static void Fixture(BundleWorkspace workspace, string name, string raw, string expected)
	{
		workspace.AddSource("fixtures/" + name + ".raw", raw);
		workspace.AddSource("fixtures/" + name + ".json", expected);
	}

	private static ProbeResult Run(BundleWorkspace workspace) =>
		workspace.RunWith(["test", Path.Combine(workspace.Source, "bundle"), Path.Combine(workspace.Source, "fixtures")]);
}
