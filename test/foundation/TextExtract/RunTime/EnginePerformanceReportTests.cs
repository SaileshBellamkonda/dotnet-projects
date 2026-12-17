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
public sealed partial class EnginePerformanceReportTests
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
}
