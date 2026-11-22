// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Apps.Cli.TextExtract.Harness;

namespace GoldBull.Apps.Cli.TextExtract.CommandLine;

/// <summary>
/// Tests of the formula neutralisation of the CSV that <c>run</c> prints: a cell a spreadsheet would run as a formula starts with a
/// single quote, and a signed number of a numeric column does not.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RunCsvFormulaTests
{
	private const string NOTE = "textextract 1\nfield NOTE `.+`\nstate Start\n  match `note {{NOTE}}$` then emit\n";

	private const string NUMBERS =
		"textextract 3\n"
		+ "field I `\\S+` as int\n"
		+ "field N `\\S+` as decimal\n"
		+ "state Start\n"
		+ "  match `{{I}} {{N}}$` then emit\n";

	private const string TAGS = "textextract 1\nfield TAG `\\S+` collect\nstate Start\n  match `tag {{TAG}}$`\n  match `end$` then emit\n";

	/// <summary>A text cell that starts with a formula character is written with a leading single quote.</summary>
	/// <param name="value">The text of the cell.</param>
	[Theory]
	[InlineData("=1+1")]
	[InlineData("+cmd")]
	[InlineData("@SUM(A1)")]
	[InlineData("-2+3")]
	[InlineData("\tindented")]
	public void Run_CsvTextCellStartingAFormula_IsPrefixedWithAQuote(string value)
	{
		// Act
		ProbeResult result = RunCsv(NOTE, $"note {value}\n");

		// Assert
		result.AssertExitCode(0);
		Assert.Equal($"NOTE\n'{value}\n", result.StandardOutput);
	}

	/// <summary>The quote goes inside the quotes of a cell that RFC 4180 quotes.</summary>
	[Fact]
	public void Run_CsvQuotedCellStartingAFormula_IsPrefixedInsideTheQuotes()
	{
		// Act
		ProbeResult result = RunCsv(NOTE, "note =HYPERLINK(\"x\",\"y\")\n");

		// Assert
		result.AssertExitCode(0);
		Assert.Equal("NOTE\n\"'=HYPERLINK(\"\"x\"\",\"\"y\"\")\"\n", result.StandardOutput);
	}

	/// <summary>A signed number of an <c>int</c> or a <c>decimal</c> column stays a number.</summary>
	[Fact]
	public void Run_CsvSignedNumbersOfNumericColumns_AreUnchanged()
	{
		// Act
		ProbeResult result = RunCsv(NUMBERS, "-5 -0.25\n");

		// Assert
		result.AssertExitCode(0);
		Assert.Equal("I,N\n-5,-0.25\n", result.StandardOutput);
	}

	/// <summary>A list cell whose first item starts a formula gets one quote at its start.</summary>
	[Fact]
	public void Run_CsvListCellStartingAFormula_IsPrefixedOnce()
	{
		// Act
		ProbeResult result = RunCsv(TAGS, "tag =a\ntag =b\nend\n");

		// Assert
		result.AssertExitCode(0);
		Assert.Equal("TAG\n\"'=a\n=b\"\n", result.StandardOutput);
	}

	/// <summary>A cell that does not start with a formula character is written as it is.</summary>
	[Fact]
	public void Run_CsvOrdinaryCell_IsUnchanged()
	{
		// Act
		ProbeResult result = RunCsv(NOTE, "note a=b-c+d@e\n");

		// Assert
		result.AssertExitCode(0);
		Assert.Equal("NOTE\na=b-c+d@e\n", result.StandardOutput);
	}

	private static ProbeResult RunCsv(string template, string input)
	{
		using BundleWorkspace workspace = new();
		workspace.AddSource("t.textextract", template);
		workspace.AddSource("input.txt", input);
		return workspace.RunWith(["run", Path.Combine(workspace.Source, "t.textextract"), Path.Combine(workspace.Source, "input.txt"), "--format", "csv"]);
	}
}
