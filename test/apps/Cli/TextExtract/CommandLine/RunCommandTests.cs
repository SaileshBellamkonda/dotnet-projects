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

/// <summary>
/// Tests of the <c>run</c> command: a template, or the templates that a catalog selects, over one input, printed as JSON or CSV.
/// The tests start the program as a process, except those of cancellation and culture, which need the process of the test.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RunCommandTests
{
	private const string PORTS = "textextract 1\nfield NAME `\\S+`\nfield MTU `\\d+`\nstate Start\n  match `{{NAME}}\\s+{{MTU}}$` then emit\n";

	private const string TYPED =
		"textextract 3\n"
		+ "field I `\\S+` as int\n"
		+ "field U `\\S+` as uint\n"
		+ "field B `\\S+` as bool\n"
		+ "field A `\\S+` as ipv4\n"
		+ "field V `\\S+` as ipv6\n"
		+ "field M `\\S+` as mac\n"
		+ "field D `\\S+` as duration\n"
		+ "field Y `\\S+` as bytes\n"
		+ "field N `\\S+` as decimal\n"
		+ "field P `\\S+` as cidr4\n"
		+ "field Q `\\S+` as cidr6\n"
		+ "field T `\\S*`\n"
		+ "state Start\n"
		+ "  match `{{I}} {{U}} {{B}} {{A}} {{V}} {{M}} {{D}} {{Y}} {{N}} {{P}} {{Q}} {{T}}$` then emit\n";

	private const string TYPED_INPUT =
		"-5 7 Yes 10.0.0.1 2001:DB8::1 AABB.CCDD.EEFF 1h30m 2K 007.50 10.0.0.0/8 2001:DB8::/32 hi\n"
		+ "x y z a b c d e f g h \n";

	private const string LISTS =
		"textextract 1\nfield HOST `\\S+`\nfield PORT `\\d+` collect\nstate Start\n  match `host {{HOST}}$`\n  match `port {{PORT}}$`\n  match `end$` then emit\n";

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

	/// <summary>The JSON form is indented by two spaces with line feeds, lists the records and the diagnostics, and nothing else.</summary>
	[Fact]
	public void Run_Template_PrintsRecordsAndDiagnosticsAsJson()
	{
		// Arrange
		using BundleWorkspace workspace = Ports("eth0 1500\neth1 9000\n");

		// Act
		ProbeResult result = workspace.RunWith(["run", Template(workspace), Input(workspace)]);

		// Assert
		result.AssertExitCode(0);
		Assert.Empty(result.StandardErrorBytes);
		Assert.Equal(
			"{\n  \"records\": [\n    {\n      \"NAME\": \"eth0\",\n      \"MTU\": \"1500\"\n    },\n    {\n      \"NAME\": \"eth1\",\n      \"MTU\": \"9000\"\n    }\n  ],\n  \"diagnostics\": []\n}\n",
			result.StandardOutput);
	}

	/// <summary>An input that gives no record is a success with an empty list.</summary>
	[Fact]
	public void Run_InputWithoutRecords_ExitsZeroWithAnEmptyList()
	{
		// Arrange
		using BundleWorkspace workspace = Ports("nothing here\n");

		// Act
		ProbeResult result = workspace.RunWith(["run", Template(workspace), Input(workspace)]);

		// Assert
		result.AssertExitCode(0);
		Assert.Empty(Json(result).GetProperty("records").EnumerateArray());
	}

	/// <summary>
	/// A typed cell is a number, a Boolean or its canonical text, and an empty or invalid typed cell has no key; a text cell stays,
	/// empty or not. The values that did not convert are listed among the diagnostics.
	/// </summary>
	[Fact]
	public void Run_TypedFields_PrintsEachTypeAndOmitsInvalidCells()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource("t.textextract", TYPED);
		workspace.AddSource("input.txt", TYPED_INPUT);

		// Act
		ProbeResult result = workspace.RunWith(["run", Path.Combine(workspace.Source, "t.textextract"), Path.Combine(workspace.Source, "input.txt")]);

		// Assert
		result.AssertExitCode(0);
		AssertEqualJson(
			"""
			[
			{"I": -5, "U": 7, "B": true, "A": "10.0.0.1", "V": "2001:db8::1", "M": "aa:bb:cc:dd:ee:ff", "D": "01:30:00", "Y": 2048, "N": 7.5, "P": "10.0.0.0/8", "Q": "2001:db8::/32", "T": "hi"},
			{"T": ""}
			]
			""",
			Json(result).GetProperty("records"));
		Assert.Contains("\"N\": 7.5,", result.StandardOutput, StringComparison.Ordinal);
		Assert.Contains(Json(result).GetProperty("diagnostics").EnumerateArray(), static item => item.GetProperty("code").GetString() == "TX1101");
	}

	/// <summary>A list cell is an array, empty when nothing was collected.</summary>
	[Fact]
	public void Run_ListFields_PrintsArrays()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource("t.textextract", LISTS);
		workspace.AddSource("input.txt", "host a\nport 1\nport 2\nend\nhost b\nend\n");

		// Act
		ProbeResult result = workspace.RunWith(["run", Path.Combine(workspace.Source, "t.textextract"), Path.Combine(workspace.Source, "input.txt")]);

		// Assert
		result.AssertExitCode(0);
		AssertEqualJson("""[{"HOST": "a", "PORT": ["1", "2"]}, {"HOST": "b", "PORT": []}]""", Json(result).GetProperty("records"));
	}

	/// <summary>A diagnostic of reading comes with its code, severity, position and message; the run goes on past a warning.</summary>
	[Fact]
	public void Run_TemplateWithAWarning_ListsTheDiagnosticAndExtracts()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource("t.textextract", "textextract 1\nfield A `\\S+`\nfield UNUSED `\\S+`\nstate Start\n  match `{{A}}$` then emit\n");
		workspace.AddSource("input.txt", "x\n");

		// Act
		ProbeResult result = workspace.RunWith(["run", Path.Combine(workspace.Source, "t.textextract"), Path.Combine(workspace.Source, "input.txt")]);

		// Assert
		result.AssertExitCode(0);
		AssertEqualJson(
			"""[{"code": "TX0112", "severity": "Warning", "line": 3, "column": 7, "message": "Field 'UNUSED' is never referenced by a rule; its value is always empty."}]""",
			Json(result).GetProperty("diagnostics"));
		AssertEqualJson("""[{"A": "x", "UNUSED": ""}]""", Json(result).GetProperty("records"));
	}

	/// <summary><c>--stats</c> adds the counts of the run.</summary>
	[Fact]
	public void Run_Stats_AddsTheStatistics()
	{
		// Arrange
		using BundleWorkspace workspace = Ports("eth0 1500\nother\n");

		// Act
		ProbeResult result = workspace.RunWith(["run", Template(workspace), Input(workspace), "--stats"]);

		// Assert
		result.AssertExitCode(0);
		AssertEqualJson(
			"""{"linesRead": 2, "linesUnmatched": 1, "ruleMatches": 1, "recordsEmitted": 1, "recordsSuppressed": 0}""",
			Json(result).GetProperty("statistics"));
		Assert.False(Json(result).TryGetProperty("trace", out _));
	}

	/// <summary><c>--trace</c> adds what happened to each line, captured text included.</summary>
	[Fact]
	public void Run_Trace_AddsTheTraceOfEachLine()
	{
		// Arrange
		using BundleWorkspace workspace = Ports("eth0 1500\n");

		// Act
		ProbeResult result = workspace.RunWith(["run", Template(workspace), Input(workspace), "--trace"]);

		// Assert
		result.AssertExitCode(0);
		AssertEqualJson(
			"""
			{"truncated": false, "lines": [{"line": 1, "state": "Start", "rules": [{"ruleLine": 5, "captures": [{"field": "NAME", "text": "eth0"}, {"field": "MTU", "text": "1500"}], "recordAction": "emit", "flowAction": "", "nextState": "Start"}]}]}
			""",
			Json(result).GetProperty("trace"));
		Assert.False(Json(result).TryGetProperty("statistics", out _));
	}

	/// <summary>With <c>--strict-types</c> a value that does not convert fails the run.</summary>
	[Fact]
	public void Run_StrictTypes_FailsOnAnInvalidTypedValue()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource("t.textextract", "textextract 2\nfield N `\\S+` as int\nstate Start\n  match `{{N}}$` then emit\n");
		workspace.AddSource("input.txt", "abc\n");
		string template = Path.Combine(workspace.Source, "t.textextract");
		string input = Path.Combine(workspace.Source, "input.txt");

		// Act
		ProbeResult lenient = workspace.RunWith(["run", template, input]);
		ProbeResult strict = workspace.RunWith(["run", template, input, "--strict-types"]);

		// Assert
		lenient.AssertExitCode(0);
		strict.AssertExitCode(1);
		Assert.Empty(Json(strict).GetProperty("records").EnumerateArray());
		Assert.Contains(Json(strict).GetProperty("diagnostics").EnumerateArray(), static item => item.GetProperty("code").GetString() == "TX1102");
	}

	/// <summary>An extraction that fails exits with 1, without records.</summary>
	[Fact]
	public void Run_AbortingExtraction_ExitsOne()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource("t.textextract", "textextract 1\nfield A `\\S+`\nstate Start\n  match `bad` then abort \"stop here\"\n  match `{{A}}$` then emit\n");
		workspace.AddSource("input.txt", "good\nbad\n");

		// Act
		ProbeResult result = workspace.RunWith(["run", Path.Combine(workspace.Source, "t.textextract"), Path.Combine(workspace.Source, "input.txt")]);

		// Assert
		result.AssertExitCode(1);
		Assert.Empty(Json(result).GetProperty("records").EnumerateArray());
		JsonElement diagnostic = Assert.Single(Json(result).GetProperty("diagnostics").EnumerateArray());
		Assert.Equal("TX1001", diagnostic.GetProperty("code").GetString());
		Assert.Equal("Error", diagnostic.GetProperty("severity").GetString());
		Assert.Equal(2, diagnostic.GetProperty("line").GetInt32());
	}

	/// <summary>A template that does not read exits with 1 and says why; the input is not read.</summary>
	[Fact]
	public void Run_TemplateWithAReadingError_ExitsOne()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource("t.textextract", "textextract 1\nfield A `(`\nstate Start\n  match `{{A}}` then emit\n");
		workspace.AddSource("input.txt", "x\n");

		// Act
		ProbeResult result = workspace.RunWith(["run", Path.Combine(workspace.Source, "t.textextract"), Path.Combine(workspace.Source, "input.txt")]);

		// Assert
		result.AssertExitCode(1);
		Assert.Empty(Json(result).GetProperty("records").EnumerateArray());
		Assert.Contains(Json(result).GetProperty("diagnostics").EnumerateArray(), static item => item.GetProperty("code").GetString() == "TX0309");
		Assert.False(Json(result).TryGetProperty("statistics", out _));
	}

	/// <summary>
	/// The CSV form has the column names as its header, quotes a cell that holds a comma, a quote or a line feed, joins the items of a
	/// list in one quoted cell, and ends every line with a line feed.
	/// </summary>
	[Fact]
	public void Run_CsvFormat_QuotesAndJoinsLists()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource("t.textextract", "textextract 1\nfield NOTE `.+`\nfield TAG `\\S+` collect\nfield N `\\d+`\nstate Start\n  match `note {{NOTE}}$`\n  match `tag {{TAG}}$`\n  match `n {{N}}$`\n  match `end$` then emit\n");
		workspace.AddSource("input.txt", "note a,\"b\"\ntag x\ntag y\nn 1\nend\nnote plain\ntag z\nend\nnote two words\nend\n");

		// Act
		ProbeResult result = workspace.RunWith(["run", Path.Combine(workspace.Source, "t.textextract"), Path.Combine(workspace.Source, "input.txt"), "--format", "csv"]);

		// Assert
		result.AssertExitCode(0);
		Assert.Empty(result.StandardErrorBytes);
		Assert.Equal("NOTE,TAG,N\n\"a,\"\"b\"\"\",\"x\ny\",1\nplain,\"z\",\ntwo words,,\n", result.StandardOutput);
	}

	/// <summary>A typed cell of a CSV is its canonical text, and a cell without a typed value is empty.</summary>
	[Fact]
	public void Run_CsvTypedCells_AreCanonicalOrEmpty()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource("t.textextract", TYPED);
		workspace.AddSource("input.txt", TYPED_INPUT);

		// Act
		ProbeResult result = workspace.RunWith(["run", Path.Combine(workspace.Source, "t.textextract"), Path.Combine(workspace.Source, "input.txt"), "--format", "csv"]);

		// Assert
		result.AssertExitCode(0);
		Assert.Equal(
			"I,U,B,A,V,M,D,Y,N,P,Q,T\n-5,7,true,10.0.0.1,2001:db8::1,aa:bb:cc:dd:ee:ff,01:30:00,2048,7.5,10.0.0.0/8,2001:db8::/32,hi\n,,,,,,,,,,,\n",
			result.StandardOutput);
		Assert.Contains("TX1101", result.StandardError, StringComparison.Ordinal);
	}

	/// <summary>With CSV, the statistics and the trace go to standard error as one JSON object, after the diagnostics.</summary>
	[Fact]
	public void Run_CsvWithStatsAndTrace_WritesThemToStandardError()
	{
		// Arrange
		using BundleWorkspace workspace = Ports("eth0 1500\n");

		// Act
		ProbeResult result = workspace.RunWith(["run", Template(workspace), Input(workspace), "--format", "csv", "--stats", "--trace"]);

		// Assert
		result.AssertExitCode(0);
		Assert.Equal("NAME,MTU\neth0,1500\n", result.StandardOutput);
		JsonElement extra = JsonDocument.Parse(result.StandardError).RootElement;
		Assert.Equal(1, extra.GetProperty("statistics").GetProperty("recordsEmitted").GetInt32());
		Assert.Single(extra.GetProperty("trace").GetProperty("lines").EnumerateArray());
		Assert.False(extra.TryGetProperty("records", out _));
	}

	/// <summary>A CSV run that fails writes no table and names the error with the file it is about.</summary>
	[Fact]
	public void Run_CsvReadingError_WritesNoTable()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource("t.textextract", "textextract 1\nfield A `(`\nstate Start\n  match `{{A}}` then emit\n");
		workspace.AddSource("input.txt", "x\n");
		string template = Path.Combine(workspace.Source, "t.textextract");

		// Act
		ProbeResult result = workspace.RunWith(["run", template, Path.Combine(workspace.Source, "input.txt"), "--format", "csv"]);

		// Assert
		result.AssertExitCode(1);
		Assert.Empty(result.StandardOutputBytes);
		Assert.StartsWith(template + ":2:9: Error TX0309: ", result.ErrorLines[0], StringComparison.Ordinal);
	}

	/// <summary>The input <c>-</c> is standard input, and its byte-order mark is not part of the first line.</summary>
	[Fact]
	public void Run_StandardInput_IsRead()
	{
		// Arrange
		using BundleWorkspace workspace = Ports(string.Empty);
		byte[] input = [0xEF, 0xBB, 0xBF, .. "eth9 1400\r\n"u8];

		// Act
		ProbeResult result = RunWithInput(["run", Template(workspace), "-"], input, workspace.Root);

		// Assert
		result.AssertExitCode(0);
		AssertEqualJson("""[{"NAME": "eth9", "MTU": "1400"}]""", Json(result).GetProperty("records"));
	}

	/// <summary>The catalog of a directory selects the templates by platform and command, and their rows are joined.</summary>
	[Fact]
	public void Run_Catalog_SelectsTheTemplatesOfTheCommand()
	{
		// Arrange
		using BundleWorkspace workspace = Catalog();
		workspace.AddSource("input.txt", "1 eth0\n1 mtu 1500\n2 eth1\n");

		// Act
		ProbeResult result = workspace.RunWith(["run", "--catalog", workspace.Source, "--platform", "lab", "--command", "show interfaces", Path.Combine(workspace.Source, "input.txt")]);

		// Assert
		result.AssertExitCode(0);
		AssertEqualJson("""[{"ID": "1", "NAME": "eth0", "MTU": 1500}, {"ID": "2", "NAME": "eth1"}]""", Json(result).GetProperty("records"));
	}

	/// <summary>The diagnostics and the trace of a set name the template each is about.</summary>
	[Fact]
	public void Run_CatalogWithTrace_NamesTheTemplates()
	{
		// Arrange
		using BundleWorkspace workspace = Catalog();
		workspace.AddSource("sizes.textextract", "textextract 2\nfield ID `\\d+` key\nfield MTU `\\d+` as int\nfield UNUSED `x`\nstate Start\n  match `{{ID}} mtu {{MTU}}$` then emit\n");
		workspace.AddSource("input.txt", "1 eth0\n1 mtu 1500\n");

		// Act
		ProbeResult result = workspace.RunWith(["run", "--catalog", workspace.Source, "--platform", "lab", "--command", "show interfaces", Path.Combine(workspace.Source, "input.txt"), "--trace"]);

		// Assert
		result.AssertExitCode(0);
		JsonElement warning = Assert.Single(Json(result).GetProperty("diagnostics").EnumerateArray(), static item => item.GetProperty("code").GetString() == "TX0112");
		Assert.Equal("sizes", warning.GetProperty("source").GetString());
		Assert.Equal(
			["names", "names", "sizes", "sizes"],
			Json(result).GetProperty("trace").GetProperty("lines").EnumerateArray().Select(static line => line.GetProperty("source").GetString()));
	}

	/// <summary>A command that no entry of the catalog matches is a usage error that names the platform and the command.</summary>
	[Fact]
	public void Run_CatalogWithoutAMatch_ExitsTwo()
	{
		// Arrange
		using BundleWorkspace workspace = Catalog();
		workspace.AddSource("input.txt", "x\n");

		// Act
		ProbeResult result = workspace.RunWith(["run", "--catalog", workspace.Source, "--platform", "lab", "--command", "show version", Path.Combine(workspace.Source, "input.txt")]);

		// Assert
		BundleAssert.UsageError(result);
		Assert.Empty(result.StandardOutputBytes);
		Assert.Contains("'show version'", result.StandardError, StringComparison.Ordinal);
		Assert.Contains("'lab'", result.StandardError, StringComparison.Ordinal);
	}

	/// <summary>A catalog with an error, and an entry that names a missing template, fail the run with 1.</summary>
	/// <param name="catalog">The text of the catalog.</param>
	/// <param name="code">The code of the error.</param>
	[Theory]
	[InlineData("catalog 1\nentry `lab`\n", "TX2012")]
	[InlineData("catalog 1\nentry `lab` `show x` uses absent\n", "TX2014")]
	public void Run_BrokenCatalog_ExitsOne(string catalog, string code)
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource("index.textextract-catalog", catalog);
		workspace.AddSource("input.txt", "x\n");

		// Act
		ProbeResult result = workspace.RunWith(["run", "--catalog", workspace.Source, "--platform", "lab", "--command", "show x", Path.Combine(workspace.Source, "input.txt")]);

		// Assert
		result.AssertExitCode(1);
		Assert.Contains(Json(result).GetProperty("diagnostics").EnumerateArray(), item => item.GetProperty("code").GetString() == code);
	}

	/// <summary>A directory without a catalog is a usage error.</summary>
	[Fact]
	public void Run_DirectoryWithoutCatalog_ExitsTwo()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource("input.txt", "x\n");

		// Act
		ProbeResult result = workspace.RunWith(["run", "--catalog", workspace.Source, "--platform", "lab", "--command", "show x", Path.Combine(workspace.Source, "input.txt")]);

		// Assert
		BundleAssert.UsageError(result);
		Assert.Contains("has no 'index.textextract-catalog' file", result.StandardError, StringComparison.Ordinal);
	}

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

	/// <summary>A CSV run whose extraction fails writes no table; the diagnostic goes to standard error with the input's name.</summary>
	[Fact]
	public void Run_CsvFailingExtraction_WritesNoTable()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource("t.textextract", "textextract 1\nfield A `\\S+`\nstate Start\n  match `bad` then abort \"stop here\"\n  match `{{A}}$` then emit\n");
		workspace.AddSource("input.txt", "good\nbad\n");

		// Act
		ProbeResult result = workspace.RunWith(["run", Path.Combine(workspace.Source, "t.textextract"), Path.Combine(workspace.Source, "input.txt"), "--format", "csv"]);

		// Assert
		result.AssertExitCode(1);
		Assert.Empty(result.StandardOutputBytes);
		string line = Assert.Single(result.ErrorLines);
		Assert.StartsWith(Path.Combine(workspace.Source, "input.txt") + ":2:", line, StringComparison.Ordinal);
		Assert.Contains(": Error TX1001: ", line, StringComparison.Ordinal);
	}

	/// <summary>A column name with a line break is quoted in the header, as RFC 4180 asks.</summary>
	[Fact]
	public void Render_ColumnNameWithALineBreak_IsQuoted()
	{
		// Arrange
		ColumnDefinition[] columns =
		[
			new("a\rb", FieldType.Text, false, false, false, 0),
			new("c\nd", FieldType.Text, false, false, false, 0),
		];

		// Act
		string text = RecordCsvWriter.Render(columns, []);

		// Assert
		Assert.Equal("\"a\rb\",\"c\nd\"\n", text);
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

	/// <summary>A culture that writes decimals with a comma changes nothing in either form.</summary>
	/// <param name="format">The output form.</param>
	[Theory]
	[InlineData("json")]
	[InlineData("csv")]
	public void Run_CultureWithCommaDecimals_ChangesNothing(string format)
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource("t.textextract", TYPED);
		workspace.AddSource("input.txt", TYPED_INPUT);
		string[] arguments = ["run", Path.Combine(workspace.Source, "t.textextract"), Path.Combine(workspace.Source, "input.txt"), "--format", format, "--stats"];
		CultureInfo comma = CultureInfo.GetCultureInfo("de-DE");
		Assert.Equal(",", comma.NumberFormat.NumberDecimalSeparator);
		string expected = RunInProcess(arguments);
		CultureInfo before = CultureInfo.CurrentCulture;

		// Act
		string actual;
		try
		{
			CultureInfo.CurrentCulture = comma;
			actual = RunInProcess(arguments);
		}
		finally
		{
			CultureInfo.CurrentCulture = before;
		}

		// Assert
		Assert.Equal(expected, actual);
		Assert.Contains("7.5", actual, StringComparison.Ordinal);
	}

	// Gives its bytes and cancels the run while it does.
	private sealed class CancellingStream(CancellationTokenSource cancellation, byte[] bytes) : MemoryStream(bytes)
	{
		public override int Read(byte[] buffer, int offset, int count)
		{
			cancellation.Cancel();
			return base.Read(buffer, offset, count);
		}

		public override int Read(Span<byte> buffer)
		{
			cancellation.Cancel();
			return base.Read(buffer);
		}
	}

	// Fails every read.
	private sealed class FailingStream : MemoryStream
	{
		public override int Read(byte[] buffer, int offset, int count) => throw new IOException("the pipe broke");

		public override int Read(Span<byte> buffer) => throw new IOException("the pipe broke");
	}

	private static BundleWorkspace Ports(string input)
	{
		BundleWorkspace workspace = new();
		workspace.AddSource("t.textextract", PORTS);
		workspace.AddSource("input.txt", input);
		return workspace;
	}

	private static BundleWorkspace Catalog()
	{
		BundleWorkspace workspace = new();
		workspace.AddSource("index.textextract-catalog", "catalog 1\nentry `lab` `show int(erfaces)?` uses names, sizes\n");
		workspace.AddSource("names.textextract", "textextract 1\nfield ID `\\d+` key\nfield NAME `eth\\d+`\nstate Start\n  match `{{ID}} {{NAME}}$` then emit\n");
		workspace.AddSource("sizes.textextract", "textextract 2\nfield ID `\\d+` key\nfield MTU `\\d+` as int\nstate Start\n  match `{{ID}} mtu {{MTU}}$` then emit\n");
		return workspace;
	}

	private static string Template(BundleWorkspace workspace) => Path.Combine(workspace.Source, "t.textextract");

	private static string Input(BundleWorkspace workspace) => Path.Combine(workspace.Source, "input.txt");

	private static JsonElement Json(ProbeResult result) => JsonDocument.Parse(result.StandardOutput).RootElement;

	private static void AssertEqualJson(string expected, JsonElement actual) =>
		Assert.True(JsonElement.DeepEquals(JsonDocument.Parse(expected).RootElement, actual), "The JSON differs: " + actual.GetRawText());

	private static string RunInProcess(string[] arguments)
	{
		using MemoryStream output = new();
		using MemoryStream error = new();
		int exitCode = ConverterApplication.Run(arguments, output, error, TestContext.Current.CancellationToken);
		Assert.Equal(0, exitCode);
		return Encoding.UTF8.GetString(output.ToArray()) + Encoding.UTF8.GetString(error.ToArray());
	}

	// Starts the program with the given bytes on its standard input; the probe of the other tests closes it at once.
	private static ProbeResult RunWithInput(string[] arguments, byte[] input, string workingDirectory)
	{
		string host = Path.GetFullPath(Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", "..", OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet"));
		ProcessStartInfo startInfo = new()
		{
			FileName = File.Exists(host) ? host : "dotnet",
			UseShellExecute = false,
			CreateNoWindow = true,
			RedirectStandardInput = true,
			RedirectStandardOutput = true,
			RedirectStandardError = true,
			WorkingDirectory = workingDirectory,
		};
		startInfo.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "GoldBull.Apps.Cli.TextExtract.dll"));
		foreach (string argument in arguments)
		{
			startInfo.ArgumentList.Add(argument);
		}

		using Process process = new() { StartInfo = startInfo };
		using MemoryStream output = new();
		using MemoryStream error = new();
		process.Start();
		Thread outputReader = new(() => process.StandardOutput.BaseStream.CopyTo(output)) { IsBackground = true };
		Thread errorReader = new(() => process.StandardError.BaseStream.CopyTo(error)) { IsBackground = true };
		outputReader.Start();
		errorReader.Start();
		process.StandardInput.BaseStream.Write(input);
		process.StandardInput.Close();
		if (!process.WaitForExit(TimeSpan.FromMinutes(2)))
		{
			process.Kill(entireProcessTree: true);
			Assert.Fail("The converter did not end within two minutes.");
		}

		outputReader.Join();
		errorReader.Join();
		return new ProbeResult(process.ExitCode, output.ToArray(), error.ToArray());
	}
}
