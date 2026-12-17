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
public sealed partial class RunCommandTests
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
