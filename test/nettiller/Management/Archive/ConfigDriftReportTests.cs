// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Archive;

/// <summary>
/// Tests of the writers of a drift report with names and lines that try to become a formula, markup or a second row.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConfigDriftReportTests
{
	// The expected fields follow RFC 4180 quoting and the apostrophe that keeps a spreadsheet from running a formula.
	[Theory]
	[InlineData(null, "")]
	[InlineData("edge-1", "edge-1")]
	[InlineData("=1+1", "'=1+1")]
	[InlineData("+1", "'+1")]
	[InlineData("-1", "'-1")]
	[InlineData("@SUM(A1)", "'@SUM(A1)")]
	[InlineData("\t=1", "\"'\t=1\"")]
	[InlineData("\uFF1D1", "'\uFF1D1")]
	// A spreadsheet can drop leading spaces and control characters before it looks for a formula.
	[InlineData("  =1+1", "'  =1+1")]
	[InlineData("\u00A0@SUM(A1)", "'\u00A0@SUM(A1)")]
	[InlineData("\u0001+1", "'\u0001+1")]
	[InlineData("\uFEFF-1", "'\uFEFF-1")]
	[InlineData("  edge-1", "  edge-1")]
	[InlineData("   ", "   ")]
	[InlineData("a,b", "\"a,b\"")]
	[InlineData("a;=b", "\"a;=b\"")]
	[InlineData("say \"x\"", "\"say \"\"x\"\"\"")]
	[InlineData("two\r\nlines", "\"two\r\nlines\"")]
	public void Field_OfAValue_IsSafeForASpreadsheet(string? value, string expected)
	{
		// Act
		string field = ConfigReportCsv.Field(value);

		// Assert
		Assert.Equal(expected, field);
	}

	[Fact]
	public void ToMarkdown_OfHostileNamesAndLines_KeepsThemAsText()
	{
		// Arrange
		ConfigDriftReport report = Report(new ConfigDrift
		{
			DeviceKey = "a|b\n# title",
			Name = "<img src=x>",
			Source = ConfigSource.Running,
			Status = ConfigDriftStatus.Changed,
			AddedCount = 1,
			Hunks = [new ConfigDiffHunk(0, 0, 1, 1, [new ConfigDiffLine(ConfigDiffLineKind.Added, "``` <b>", null, 1)])],
			IsTruncated = true,
		});

		// Act
		string markdown = report.ToMarkdown();

		// Assert
		Assert.Contains("| a\\|b \\# title | \\<img src=x\\> | Changed | 1 | 0 |", markdown, StringComparison.Ordinal);
		Assert.Contains("````diff\n", markdown, StringComparison.Ordinal);
		Assert.Contains("+``` <b>\n````\n", markdown, StringComparison.Ordinal);
		Assert.Contains("Not every change is shown.", markdown, StringComparison.Ordinal);
	}

	[Fact]
	public void ToCsv_OfAHostileName_WritesOneRowWithAnEscapedFormula()
	{
		// Arrange
		ConfigDriftReport report = Report(new ConfigDrift
		{
			DeviceKey = "cmdb-100",
			Name = "=HYPERLINK(\"x\")",
			Source = ConfigSource.Startup,
			Status = ConfigDriftStatus.NoBaseline,
		});

		// Act
		string csv = report.ToCsv();

		// Assert
		Assert.Equal(
			"deviceKey,name,source,deviceType,status,added,removed,truncated,currentVersionId,baselineVersionId\r\n"
			+ "cmdb-100,\"'=HYPERLINK(\"\"x\"\")\",Startup,,NoBaseline,0,0,false,,\r\n",
			csv);
	}

	private static ConfigDriftReport Report(ConfigDrift drift) => new()
	{
		CreatedAt = new DateTimeOffset(2026, 3, 1, 8, 0, 0, TimeSpan.Zero),
		Source = drift.Source,
		Drifts = [drift],
	};
}
