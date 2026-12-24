// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory.Lifecycle;

/// <summary>
/// Device text is untrusted. In CSV it may not become a formula of a spreadsheet or break out of its cell, in Markdown it may not add a table cell or a line,
/// and JSON has to give it back as it was.
/// </summary>
public sealed partial class LifecycleReportWriterTests
{
	// The fields that SampleReports.WithText fills.
	private const int FIELDS_WITH_TEXT = 11;

	[Theory]
	[InlineData("=")]
	[InlineData("+")]
	[InlineData("-")]
	[InlineData("@")]
	[InlineData("\t")]
	[InlineData("\r")]
	public async Task WriteCsvAsync_TextThatStartsAFormula_GetsAnApostrophe(string start)
	{
		string text = start + "HYPERLINK(1)";

		List<string> cells = CsvCells.Read(await WriteAsync(CSV, SampleReports.WithText(text)));

		Assert.DoesNotContain(cells, cell => cell.Length > 0 && cell[0] is '=' or '+' or '-' or '@' or '\t' or '\r');
		Assert.True(cells.Count(cell => cell == "'" + text) >= FIELDS_WITH_TEXT, "A field with the text is missing or was changed in another way.");
	}

	[Fact]
	public async Task WriteCsvAsync_CommasQuotesAndLineBreaks_StayInTheirCell()
	{
		const string text = "a,b \"c\"\r\nd\ne";

		List<string> cells = CsvCells.Read(await WriteAsync(CSV, SampleReports.WithText(text)));

		Assert.Contains(text, cells);
	}

	/// <summary>A backslash before a pipe would undo an escape that only handles the pipe.</summary>
	[Fact]
	public async Task WriteMarkdownAsync_Pipes_AreEscaped()
	{
		string output = await WriteAsync(MARKDOWN, SampleReports.WithText(@"edge|zzfirst back\|zzsecond"));

		AssertNoRawPipeBefore(output, "zzfirst");
		AssertNoRawPipeBefore(output, "zzsecond");
	}

	[Fact]
	public async Task WriteMarkdownAsync_LineBreaks_StartNoLine()
	{
		string output = await WriteAsync(MARKDOWN, SampleReports.WithText("edge\r\nzzfirst\nzzsecond\rzzthird"));

		Assert.Contains("zzthird", output, StringComparison.Ordinal);
		string[] lines = output.Split(["\r\n", "\n", "\r"], StringSplitOptions.None);
		Assert.DoesNotContain(lines, line => line.TrimStart().StartsWith("zz", StringComparison.Ordinal));
	}

	[Fact]
	public async Task WriteJsonAsync_Text_ComesBackAsItWas()
	{
		const string text = "=a|b \"c\"\\\r\nd</script>";

		List<string> values = Values(JSON, await WriteAsync(JSON, SampleReports.WithText(text)));

		Assert.True(values.Count(value => value == text) >= FIELDS_WITH_TEXT, "A field with the text is missing or was changed.");
	}

	// A pipe splits a table cell unless an odd number of backslashes stands before it. A writer may also write it as an entity, which leaves no pipe at all.
	private static void AssertNoRawPipeBefore(string output, string marker)
	{
		int found = output.IndexOf(marker, StringComparison.Ordinal);
		Assert.True(found >= 0, $"The text {marker} is missing.");
		for (; found >= 0; found = output.IndexOf(marker, found + 1, StringComparison.Ordinal))
		{
			if (found > 0 && output[found - 1] == '|')
			{
				ReadOnlySpan<char> before = output.AsSpan(0, found - 1);
				int backslashes = before.Length - before.TrimEnd('\\').Length;
				Assert.True(backslashes % 2 == 1, $"A pipe before {marker} splits a table cell.");
			}
		}
	}
}
