// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.TextExtract.Conformance;

namespace GoldBull.TextExtract.RunTime;

public sealed partial class EnginePerformanceReportTests
{
	/// <summary>Each figure is computed for every launch and then reduced to the median, the smallest and the largest value over the five launches.</summary>
	[Fact]
	public void Summarize_FiveLaunches_ReducesEachFigureToMedianMinimumAndMaximum()
	{
		// Arrange
		List<PerfLaunch> launches = Launches(5);

		// Act
		PerfSummary summary = PerfReport.Summarize(launches);

		// Assert
		PerfBenchmarkSummary extraction = summary.Extraction;
		Assert.Equal(4_000, extraction.Chars);
		AssertRange(extraction.SumOfMedians, 9.0, 3.0, 15.0);
		AssertRange(extraction.Throughput, 4.0 / 9.0, 4.0 / 15.0, 4.0 / 3.0);
		AssertRange(extraction.AllocatedKibibytes, 9.0, 3.0, 15.0);
		AssertRange(extraction.BytesPerChar, 3_072.0 * 3 / 4_000, 3_072.0 / 4_000, 3_072.0 * 5 / 4_000);
		PerfBenchmarkSummary reading = summary.Reading;
		Assert.Equal(500, reading.Chars);
		AssertRange(reading.SumOfMedians, 1.5, 0.5, 2.5);
		AssertRange(reading.Throughput, 1.0 / 3.0, 1.0 / 5.0, 1.0);
		AssertRange(reading.AllocatedKibibytes, 1.5, 0.5, 2.5);
		AssertRange(reading.BytesPerChar, 1.024 * 3, 1.024, 1.024 * 5);
	}

	/// <summary>With an even number of launches the median of a figure is the mean of the two middle launches.</summary>
	[Fact]
	public void Summarize_EvenNumberOfLaunches_TakesTheMeanOfTheTwoMiddleValues()
	{
		// Arrange
		List<PerfLaunch> launches = Launches(4);

		// Act
		PerfSummary summary = PerfReport.Summarize(launches);

		// Assert
		AssertRange(summary.Extraction.SumOfMedians, 7.5, 3.0, 12.0);
		AssertRange(summary.Extraction.AllocatedKibibytes, 7.5, 3.0, 12.0);
	}

	/// <summary>The launches may be given in any order; they are listed, and the figures taken, by their index.</summary>
	[Fact]
	public void Summarize_LaunchesOutOfOrder_AreListedByIndex()
	{
		// Arrange
		List<PerfLaunch> launches = [Launch(4), Launch(2), Launch(5), Launch(1), Launch(3)];

		// Act
		PerfSummary summary = PerfReport.Summarize(launches);

		// Assert
		Assert.Equal([1, 2, 3, 4, 5], summary.Launches.Select(static launch => launch.Launch));
		Assert.Empty(summary.Warnings);
	}

	/// <summary>An item has the median of its medians and of its allocations over the launches, and the smallest time that any launch saw.</summary>
	[Fact]
	public void Summarize_Items_AreTheMedianOfTheLaunchesAndTheSmallestMinimum()
	{
		// Arrange
		List<PerfLaunch> launches = Launches(5);

		// Act
		PerfSummary summary = PerfReport.Summarize(launches);

		// Assert
		PerfItem first = summary.Extraction.Items[0];
		Assert.Equal(new PerfItem("linux/show_version/a", 1_000, 10, 2, 3.0, 0.5, 3_072), first);
		PerfItem second = summary.Extraction.Items[1];
		Assert.Equal(new PerfItem("cisco_ios/show_ip_route/b", 3_000, 30, 4, 6.0, 1.5, 6_144), second);
		Assert.Equal(new PerfItem("linux_show_version", 500, 20, 0, 1.5, 0.25, 1_536), Assert.Single(summary.Reading.Items));
	}

	/// <summary>Five launches at one commit, in one environment, with the optimizer on, give no warning.</summary>
	[Fact]
	public void Summarize_FiveLaunchesAtOneCommit_HasNoWarning()
	{
		// Arrange
		List<PerfLaunch> launches = Launches(5);

		// Act
		PerfSummary summary = PerfReport.Summarize(launches);

		// Assert
		Assert.Empty(summary.Warnings);
	}

	/// <summary>Fewer launches than planned still give figures, with a warning that they are not the median of five.</summary>
	[Fact]
	public void Summarize_FewerLaunchesThanPlanned_WarnsThatTheFiguresAreNotOverFive()
	{
		// Arrange
		List<PerfLaunch> launches = Launches(2);

		// Act
		PerfSummary summary = PerfReport.Summarize(launches);

		// Assert
		string warning = Assert.Single(summary.Warnings);
		Assert.Contains("2 of 5", warning, StringComparison.Ordinal);
	}

	/// <summary>Launches that were taken at different commits are flagged, and both commits are named.</summary>
	[Fact]
	public void Summarize_LaunchesAtDifferentCommits_WarnsNamingBothCommits()
	{
		// Arrange
		List<PerfLaunch> launches = [Launch(1, "aaaa"), Launch(2, "aaaa"), Launch(3, "bbbb"), Launch(4, "aaaa"), Launch(5, "aaaa")];

		// Act
		PerfSummary summary = PerfReport.Summarize(launches);

		// Assert
		string warning = Assert.Single(summary.Warnings);
		Assert.Contains("aaaa", warning, StringComparison.Ordinal);
		Assert.Contains("bbbb", warning, StringComparison.Ordinal);
	}

	/// <summary>A launch built without the optimizer is flagged, because its numbers say nothing about a release build.</summary>
	[Fact]
	public void Summarize_LaunchWithoutTheOptimizer_Warns()
	{
		// Arrange
		List<PerfLaunch> launches = [Launch(1), Launch(2), Launch(3, build: "not optimized"), Launch(4), Launch(5)];

		// Act
		PerfSummary summary = PerfReport.Summarize(launches);

		// Assert
		string warning = Assert.Single(summary.Warnings);
		Assert.Contains("optimizer", warning, StringComparison.Ordinal);
	}

	/// <summary>Launches that were taken without a commit are flagged and the launches are named, because a baseline that cannot be tied to a build cannot be compared with a later one; the warning names the variable that sets the commit.</summary>
	[Fact]
	public void Summarize_LaunchesWithoutACommit_WarnsNamingTheLaunchesAndTheVariable()
	{
		// Arrange
		string noCommit = PerfFiles.ParseCommit(null);
		List<PerfLaunch> launches = [Launch(1, noCommit), Launch(2, noCommit), Launch(3, noCommit), Launch(4, noCommit), Launch(5, noCommit)];

		// Act
		PerfSummary summary = PerfReport.Summarize(launches);

		// Assert
		string warning = Assert.Single(summary.Warnings);
		Assert.Contains("1, 2, 3, 4, 5", warning, StringComparison.Ordinal);
		Assert.Contains(PerfFiles.COMMIT_VARIABLE, warning, StringComparison.Ordinal);
	}

	/// <summary>When only one launch lacks the commit, that launch is named, and the difference of the commits is flagged as well.</summary>
	[Fact]
	public void Summarize_OneLaunchWithoutACommit_NamesThatLaunchAndFlagsTheDifferenceOfCommits()
	{
		// Arrange
		List<PerfLaunch> launches = [Launch(1), Launch(2), Launch(3, PerfFiles.ParseCommit(null)), Launch(4), Launch(5)];

		// Act
		PerfSummary summary = PerfReport.Summarize(launches);

		// Assert
		Assert.Equal(2, summary.Warnings.Count);
		Assert.Contains(summary.Warnings, static warning => warning.Contains("launch 3:", StringComparison.Ordinal) && warning.Contains(PerfFiles.COMMIT_VARIABLE, StringComparison.Ordinal));
		Assert.Contains(summary.Warnings, static warning => warning.Contains("different commits", StringComparison.Ordinal));
	}

	/// <summary>Launches over different fixtures cannot be reduced to one figure and are refused.</summary>
	[Fact]
	public void Summarize_LaunchesOverDifferentFixtures_Throws()
	{
		// Arrange
		PerfLaunch other = Launch(2) with { Extraction = [new PerfItem("linux/show_version/other", 1_000, 10, 2, 1.0, 0.5, 1_024)] };

		// Act & Assert
		Assert.Throws<InvalidDataException>(() => PerfReport.Summarize([Launch(1), other]));
	}

	/// <summary>A report needs at least one launch.</summary>
	[Fact]
	public void Summarize_NoLaunch_Throws()
	{
		// Arrange
		List<PerfLaunch> launches = [];

		// Act & Assert
		Assert.Throws<ArgumentException>(() => PerfReport.Summarize(launches));
	}

	/// <summary>The Markdown names the environment, lists every launch with its load averages, and gives the four figures of each benchmark with their median, minimum and maximum.</summary>
	[Fact]
	public void FormatMarkdown_FiveLaunches_ListsTheEnvironmentTheLaunchesAndTheFigures()
	{
		// Arrange
		PerfSummary summary = PerfReport.Summarize(Launches(5));

		// Act
		string text = PerfReport.FormatMarkdown(summary);

		// Assert
		Assert.Contains("5 of 5", text, StringComparison.Ordinal);
		Assert.Contains("| commit | c0ffee |", text, StringComparison.Ordinal);
		Assert.Contains("| runtime | .NET 10.0.0 |", text, StringComparison.Ordinal);
		Assert.Contains("| operating system | Linux test |", text, StringComparison.Ordinal);
		Assert.Contains("| logical CPUs | 8 |", text, StringComparison.Ordinal);
		Assert.Contains("| 3 | 2026-11-02 10:00:00Z | c0ffee | 0.10 0.20 0.30 | 0.40 0.50 0.60 | 9.000 | 1.500 |", text, StringComparison.Ordinal);
		Assert.Contains("## Benchmark X", text, StringComparison.Ordinal);
		Assert.Contains("## Benchmark R", text, StringComparison.Ordinal);
		Assert.Contains("| sum of medians (ms) | 9.000 | 3.000 | 15.000 |", text, StringComparison.Ordinal);
		Assert.Contains("| throughput (million decoded chars per second) | 0.444 | 0.267 | 1.333 |", text, StringComparison.Ordinal);
		Assert.Contains("| allocated (KiB) | 9.0 | 3.0 | 15.0 |", text, StringComparison.Ordinal);
		Assert.Contains("| allocated bytes per decoded char | 2.304 | 0.768 | 3.840 |", text, StringComparison.Ordinal);
		Assert.Contains("| sum of medians (ms) | 1.500 | 0.500 | 2.500 |", text, StringComparison.Ordinal);
		Assert.DoesNotContain("Warnings", text, StringComparison.Ordinal);
	}

	/// <summary>The Markdown lists the warnings of the summary.</summary>
	[Fact]
	public void FormatMarkdown_SummaryWithWarnings_ListsThem()
	{
		// Arrange
		PerfSummary summary = PerfReport.Summarize(Launches(2));

		// Act
		string text = PerfReport.FormatMarkdown(summary);

		// Assert
		Assert.Contains("Warnings", text, StringComparison.Ordinal);
		Assert.Contains("- " + summary.Warnings[0], text, StringComparison.Ordinal);
	}

	/// <summary>Numbers are written with the invariant culture, whatever the culture of the machine: a decimal point, and no separator of thousands in the tables.</summary>
	[Fact]
	public void FormatMarkdown_CultureWithDecimalComma_StillWritesDecimalPoints()
	{
		// Arrange
		PerfSummary summary = PerfReport.Summarize(Launches(5));
		CultureInfo original = CultureInfo.CurrentCulture;

		// Act
		string text;
		string fixtures;
		try
		{
			CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
			text = PerfReport.FormatMarkdown(summary);
			fixtures = PerfReport.FormatFixturesCsv(summary);
		}
		finally
		{
			CultureInfo.CurrentCulture = original;
		}

		// Assert
		Assert.Contains("| sum of medians (ms) | 9.000 | 3.000 | 15.000 |", text, StringComparison.Ordinal);
		Assert.Contains("linux/show_version/a,1000,10,2,3.0000,0.5000,3072", fixtures, StringComparison.Ordinal);
	}

	/// <summary>The table of the extraction benchmark has a header and one row per fixture, with the medians over the launches.</summary>
	[Fact]
	public void FormatFixturesCsv_Summary_HasOneRowPerFixture()
	{
		// Arrange
		PerfSummary summary = PerfReport.Summarize(Launches(5));

		// Act
		string text = PerfReport.FormatFixturesCsv(summary);

		// Assert
		string[] lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries);
		Assert.Equal(
			[
				"fixture,decoded_chars,lines_read,records,median_ms,min_ms,allocated_bytes",
				"linux/show_version/a,1000,10,2,3.0000,0.5000,3072",
				"cisco_ios/show_ip_route/b,3000,30,4,6.0000,1.5000,6144",
			],
			lines);
	}

	/// <summary>The table of the reading benchmark has a header and one row per template.</summary>
	[Fact]
	public void FormatTemplatesCsv_Summary_HasOneRowPerTemplate()
	{
		// Arrange
		PerfSummary summary = PerfReport.Summarize(Launches(5));

		// Act
		string text = PerfReport.FormatTemplatesCsv(summary);

		// Assert
		string[] lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries);
		Assert.Equal(
			[
				"template,decoded_chars,lines,median_ms,min_ms,allocated_bytes",
				"linux_show_version,500,20,1.5000,0.2500,1536",
			],
			lines);
	}

	/// <summary>A name with a comma or a quote is quoted in the table, with the quote doubled.</summary>
	[Fact]
	public void FormatFixturesCsv_NameWithCommaAndQuote_IsQuoted()
	{
		// Arrange
		PerfLaunch launch = Launch(1) with { Extraction = [new PerfItem("a,b\"c", 10, 1, 1, 1.0, 1.0, 100)] };
		PerfSummary summary = PerfReport.Summarize([launch]);

		// Act
		string text = PerfReport.FormatFixturesCsv(summary);

		// Assert
		Assert.Contains("\n\"a,b\"\"c\",10,1,1,1.0000,1.0000,100", text, StringComparison.Ordinal);
	}

	private static void AssertRange(PerfRange range, double median, double minimum, double maximum)
	{
		Assert.Equal(median, range.Median, 9);
		Assert.Equal(minimum, range.Minimum, 9);
		Assert.Equal(maximum, range.Maximum, 9);
	}
}
