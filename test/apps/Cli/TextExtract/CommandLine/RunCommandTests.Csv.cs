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
}
