// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.TextExtract.Conformance;

namespace GoldBull.TextExtract.RunTime;

/// <summary>
/// Tests of the helpers behind the explicit throughput test: the median, the load average, the launch files, and the aggregation of several launches into the report. They run with every normal test run, because
/// they are fast and are the only evidence that the median of five launches is computed right without taking five launches.
/// </summary>
/// <remarks>
/// The launches here are synthetic. Launch <c>i</c> takes <c>i</c> milliseconds and <c>1,024 * i</c> bytes for the first fixture, <c>2 * i</c> milliseconds and <c>2,048 * i</c> bytes for the second, and
/// <c>0.5 * i</c> milliseconds and <c>512 * i</c> bytes for the one template, so every expected figure follows from <c>i</c> alone.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class EnginePerformanceReportTests
{
	private const string COMMIT = "c0ffee";

	private static PerfLaunch Launch(int launch, string commit = COMMIT, string build = "optimized")
	{
		return new PerfLaunch(
			launch,
			"2026-11-02 10:00:00Z",
			commit,
			".NET 10.0.0",
			"Linux test",
			8,
			build,
			"workstation GC",
			"0.10 0.20 0.30",
			"0.40 0.50 0.60",
			3,
			20,
			[
				new PerfItem("linux/show_version/a", 1_000, 10, 2, launch * 1.0, launch * 0.5, 1_024L * launch),
				new PerfItem("cisco_ios/show_ip_route/b", 3_000, 30, 4, launch * 2.0, launch * 1.5, 2_048L * launch),
			],
			[
				new PerfItem("linux_show_version", 500, 20, 0, launch * 0.5, launch * 0.25, 512L * launch),
			]);
	}

	private static List<PerfLaunch> Launches(int count)
	{
		List<PerfLaunch> launches = [];
		for (int launch = 1; launch <= count; launch++)
		{
			launches.Add(Launch(launch));
		}

		return launches;
	}

	/// <summary>The median of an odd number of values is the middle one, whatever the order of the input.</summary>
	[Fact]
	public void Median_OddNumberOfValues_IsTheMiddleValue()
	{
		// Arrange
		double[] values = [5, 1, 3];

		// Act
		double median = PerfStatistics.Median(values);

		// Assert
		Assert.Equal(3.0, median);
	}

	/// <summary>The median of an even number of values is the mean of the two middle ones.</summary>
	[Fact]
	public void Median_EvenNumberOfValues_IsTheMeanOfTheTwoMiddleValues()
	{
		// Arrange
		double[] values = [4, 1, 3, 2];

		// Act
		double median = PerfStatistics.Median(values);

		// Assert
		Assert.Equal(2.5, median);
	}

	/// <summary>The median of one value is that value.</summary>
	[Fact]
	public void Median_OneValue_IsThatValue()
	{
		// Arrange
		double[] values = [7.25];

		// Act
		double median = PerfStatistics.Median(values);

		// Assert
		Assert.Equal(7.25, median);
	}

	/// <summary>The median does not reorder the list that it was given.</summary>
	[Fact]
	public void Median_Values_LeavesTheInputInItsOrder()
	{
		// Arrange
		double[] values = [3, 1, 2];

		// Act
		_ = PerfStatistics.Median(values);

		// Assert
		Assert.Equal<double>([3, 1, 2], values);
	}

	/// <summary>There is no median of nothing.</summary>
	[Fact]
	public void Median_NoValue_Throws()
	{
		// Arrange
		double[] values = [];

		// Act & Assert
		Assert.Throws<ArgumentException>(() => PerfStatistics.Median(values));
	}

	/// <summary>A range is the median together with the smallest and the largest value.</summary>
	[Fact]
	public void RangeOf_Values_GivesTheMedianTheMinimumAndTheMaximum()
	{
		// Arrange
		double[] values = [9, 2, 4, 8, 6];

		// Act
		PerfRange range = PerfStatistics.RangeOf(values);

		// Assert
		Assert.Equal(new PerfRange(6, 2, 9), range);
	}

	/// <summary>The load average is the first three fields of the file of the kernel; anything else is reported as not available.</summary>
	/// <param name="text">The content of the file, or <see langword="null"/>.</param>
	/// <param name="expected">The expected text.</param>
	[Theory]
	[InlineData("0.04 0.02 0.00 1/345 6789\n", "0.04 0.02 0.00")]
	[InlineData("12.50  3.25 1.00 2/100 5", "12.50 3.25 1.00")]
	[InlineData(null, "n/a")]
	[InlineData("", "n/a")]
	[InlineData("   ", "n/a")]
	[InlineData("0.04 0.02", "n/a")]
	[InlineData("a b c 1/2 3", "n/a")]
	public void ParseLoadAverage_Text_GivesTheThreeAveragesOrNotAvailable(string? text, string expected)
	{
		// Arrange & Act
		string load = PerfStatistics.ParseLoadAverage(text);

		// Assert
		Assert.Equal(expected, load);
	}

	/// <summary>A file in the format of the load average file of the kernel gives its three averages. The test reads a file that it writes itself, so it does not depend on the host.</summary>
	[Fact]
	public void ReadLoadAverage_FileInTheFormatOfTheKernel_GivesTheThreeAverages()
	{
		// Arrange
		using TemporaryDirectory directory = new();
		string path = directory.WriteText("loadavg", "1.25 0.75 0.50 2/300 4242\n");

		// Act
		string load = PerfStatistics.ReadLoadAverage(path);

		// Assert
		Assert.Equal("1.25 0.75 0.50", load);
	}

	/// <summary>A file that does not exist, and a file that does not start with three numbers, give not available instead of an error.</summary>
	[Fact]
	public void ReadLoadAverage_MissingFileOrOtherContent_GivesNotAvailable()
	{
		// Arrange
		using TemporaryDirectory directory = new();
		string missing = Path.Combine(directory.FullPath, "absent");
		string other = directory.WriteText("other", "not a load average");

		// Act
		string fromMissing = PerfStatistics.ReadLoadAverage(missing);
		string fromOther = PerfStatistics.ReadLoadAverage(other);

		// Assert
		Assert.Equal("n/a", fromMissing);
		Assert.Equal("n/a", fromOther);
	}

	/// <summary>The launch index comes from the environment variable; it is one when the variable is not set, and it must be a positive whole number when it is.</summary>
	/// <param name="value">The value of the variable, or <see langword="null"/>.</param>
	/// <param name="expected">The expected index.</param>
	[Theory]
	[InlineData(null, 1)]
	[InlineData("", 1)]
	[InlineData("  ", 1)]
	[InlineData("1", 1)]
	[InlineData(" 3 ", 3)]
	[InlineData("5", 5)]
	public void ParseLaunch_Value_GivesTheIndex(string? value, int expected)
	{
		// Arrange & Act
		int launch = PerfFiles.ParseLaunch(value);

		// Assert
		Assert.Equal(expected, launch);
	}

	/// <summary>A launch index that is not a positive whole number is refused, and the message names the variable.</summary>
	/// <param name="value">The value of the variable.</param>
	[Theory]
	[InlineData("0")]
	[InlineData("-1")]
	[InlineData("x")]
	[InlineData("1.5")]
	public void ParseLaunch_NotAPositiveWholeNumber_Throws(string value)
	{
		// Arrange & Act
		InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => PerfFiles.ParseLaunch(value));

		// Assert
		Assert.Contains(PerfFiles.LAUNCH_VARIABLE, exception.Message, StringComparison.Ordinal);
	}

	/// <summary>The extraction benchmark is fed a reader only when the variable says so.</summary>
	/// <param name="value">The value of the variable, or <see langword="null"/>.</param>
	/// <param name="expected">Whether the benchmark reads a reader.</param>
	[Theory]
	[InlineData(null, false)]
	[InlineData("", false)]
	[InlineData("string", false)]
	[InlineData("reader", true)]
	[InlineData(" reader ", true)]
	public void ParseReaderInput_Value_GivesTheInputForm(string? value, bool expected)
	{
		// Arrange & Act
		bool fromReader = PerfFiles.ParseReaderInput(value);

		// Assert
		Assert.Equal(expected, fromReader);
	}

	/// <summary>An input form that is not known is refused, and the message names the variable.</summary>
	[Fact]
	public void ParseReaderInput_UnknownForm_Throws()
	{
		// Arrange & Act
		InvalidOperationException exception = Assert.Throws<InvalidOperationException>(static () => PerfFiles.ParseReaderInput("span"));

		// Assert
		Assert.Contains(PerfFiles.INPUT_VARIABLE, exception.Message, StringComparison.Ordinal);
	}

	/// <summary>The commit is the text of the variable without blanks around it, and <c>unknown</c> when the variable is not set.</summary>
	/// <param name="value">The value of the variable, or <see langword="null"/>.</param>
	/// <param name="expected">The expected commit.</param>
	[Theory]
	[InlineData(null, "unknown")]
	[InlineData("", "unknown")]
	[InlineData("   ", "unknown")]
	[InlineData(" 54cca990 ", "54cca990")]
	public void ParseCommit_Value_GivesTheCommitOrUnknown(string? value, string expected)
	{
		// Arrange & Act
		string commit = PerfFiles.ParseCommit(value);

		// Assert
		Assert.Equal(expected, commit);
	}

	/// <summary>The report directory is the configured one, or a folder next to the test assembly when none is configured.</summary>
	[Fact]
	public void ResolveReportDirectory_ConfiguredOrNot_GivesTheConfiguredOrTheDefaultFolder()
	{
		// Arrange & Act
		string configured = PerfFiles.ResolveReportDirectory("some-directory");
		string fallback = PerfFiles.ResolveReportDirectory(null);

		// Assert
		Assert.Equal("some-directory", configured);
		Assert.Equal(Path.Combine(AppContext.BaseDirectory, "perf-report"), fallback);
	}

	/// <summary>A launch that is written and read back is the same launch, and launches come back in the order of their index whatever the order they were written in.</summary>
	[Fact]
	public void ReadLaunches_WrittenLaunches_AreTheSameInTheOrderOfTheirIndex()
	{
		// Arrange
		using TemporaryDirectory directory = new();
		PerfLaunch third = Launch(3);
		PerfLaunch first = Launch(1);
		_ = PerfFiles.WriteLaunch(directory.FullPath, third);
		_ = PerfFiles.WriteLaunch(directory.FullPath, first);

		// Act
		IReadOnlyList<PerfLaunch> launches = PerfFiles.ReadLaunches(directory.FullPath);

		// Assert
		Assert.Equal(2, launches.Count);
		Assert.Equal(first.Launch, launches[0].Launch);
		Assert.Equal(first.Extraction, launches[0].Extraction);
		Assert.Equal(first.Reading, launches[0].Reading);
		Assert.Equal(third.Commit, launches[1].Commit);
		Assert.Equal(third.LoadAfter, launches[1].LoadAfter);
		Assert.Equal(third.Extraction, launches[1].Extraction);
	}

	/// <summary>Writing a launch creates the report directory when it does not exist yet.</summary>
	[Fact]
	public void WriteLaunch_MissingDirectory_CreatesIt()
	{
		// Arrange
		using TemporaryDirectory directory = new();
		string nested = Path.Combine(directory.FullPath, "a", "b");

		// Act
		string path = PerfFiles.WriteLaunch(nested, Launch(2));

		// Assert
		Assert.True(File.Exists(path));
		Assert.Equal("launch-2.json", Path.GetFileName(path));
	}

	/// <summary>A directory without launch files has no launch, and files of another name are not read.</summary>
	[Fact]
	public void ReadLaunches_NoLaunchFile_GivesNoLaunch()
	{
		// Arrange
		using TemporaryDirectory directory = new();
		_ = directory.WriteText("notes.json", "{}");

		// Act
		IReadOnlyList<PerfLaunch> launches = PerfFiles.ReadLaunches(directory.FullPath);

		// Assert
		Assert.Empty(launches);
	}

	/// <summary>Two files that claim the same launch are refused, because the aggregate would count one launch twice.</summary>
	[Fact]
	public void ReadLaunches_TwoFilesOfTheSameLaunch_Throws()
	{
		// Arrange
		using TemporaryDirectory directory = new();
		string path = PerfFiles.WriteLaunch(directory.FullPath, Launch(1));
		_ = directory.WriteText("launch-9.json", File.ReadAllText(path));

		// Act & Assert
		Assert.Throws<InvalidDataException>(() => PerfFiles.ReadLaunches(directory.FullPath));
	}

	/// <summary>Writing the report writes the Markdown and the two tables, and gives back the text of the Markdown.</summary>
	[Fact]
	public void WriteReport_Summary_WritesTheReportAndTheTwoTables()
	{
		// Arrange
		using TemporaryDirectory directory = new();
		PerfSummary summary = PerfReport.Summarize(Launches(5));

		// Act
		string text = PerfFiles.WriteReport(directory.FullPath, summary);

		// Assert
		Assert.Equal(text, File.ReadAllText(Path.Combine(directory.FullPath, PerfFiles.REPORT_FILE)));
		Assert.Equal(PerfReport.FormatFixturesCsv(summary), File.ReadAllText(Path.Combine(directory.FullPath, PerfFiles.FIXTURES_FILE)));
		Assert.Equal(PerfReport.FormatTemplatesCsv(summary), File.ReadAllText(Path.Combine(directory.FullPath, PerfFiles.TEMPLATES_FILE)));
	}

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
