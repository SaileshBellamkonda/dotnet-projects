// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.TextExtract.Conformance;

namespace GoldBull.TextExtract.RunTime;

/// <summary>
/// The throughput and the allocation of the engine over the curated fixtures: extraction of every fixture through the template set of its catalog entry (benchmark X), and the uncached reading of the templates that the fixtures reach (benchmark R).
/// </summary>
/// <remarks>
/// <para>
/// This is a measurement, not a check, so it is an <em>explicit</em> test: a normal run, including CI, lists it as not run. It asserts only that the corpus reproduces its expected records before anything is timed, and that the report was written.
/// The numbers are meant to be compared with a later measurement on the same machine under a similar load, for example before and after a change of the engine. Compare two commits in one session, launch by launch, because a single run against
/// a stored file is not decisive on a shared host.
/// </para>
/// <para>
/// One run of the test is one launch, which is one process invocation. A launch runs an untimed conformance pass over all curated fixtures (any fixture that does not reproduce stops the launch), then 3 warm-up passes over all items, then 20 timed
/// repetitions of every item, and then one untimed call of every item whose allocation is read. It writes <c>launch-N.json</c> into the report directory, aggregates every launch file that the directory holds, and writes the report
/// (<c>engine-perf-report.md</c>) and the tables of the items (<c>engine-perf-fixtures.csv</c>, <c>engine-perf-templates.csv</c>). The aggregate is the median over the launches of each figure, with the smallest and the largest value; it is meant for five launches
/// and warns when the directory holds another number.
/// </para>
/// <para>
/// The environment variables are <c>TEXTEXTRACT_PERF_REPORT_DIR</c> (the report directory; default <c>perf-report</c> next to the test assembly; use an empty directory for each measurement), <c>TEXTEXTRACT_PERF_LAUNCH</c> (the one-based index of
/// the launch; default 1), <c>TEXTEXTRACT_PERF_INPUT</c> (<c>string</c>, the default, hands benchmark X the decoded text; <c>reader</c> makes it read a <see cref="StringReader"/> over that text, which the report names in its runtime settings; use a separate directory for each input form) and <c>TEXTEXTRACT_PERF_COMMIT</c> (the commit that was built, written into the report; default <c>unknown</c>, which the report flags with a warning because the figures then cannot be tied to a build). Build once in the release configuration, then take the five launches on a quiet host:
/// </para>
/// <code>
/// export TEXTEXTRACT_PERF_REPORT_DIR=/path/to/an/empty/directory
/// export TEXTEXTRACT_PERF_COMMIT=$(git rev-parse HEAD)
/// for launch in 1 2 3 4 5; do TEXTEXTRACT_PERF_LAUNCH=$launch dotnet test --project test/foundation/TextExtract/TextExtract.Tests.csproj -c Release --no-build --filter-trait "Category=Perf" --explicit only; done
/// cat "$TEXTEXTRACT_PERF_REPORT_DIR/engine-perf-report.md"
/// </code>
/// <para>
/// The test runner shows the output of a passing test only on request, so the report is read from the file. The helpers (<see cref="PerfStatistics"/>, <see cref="PerfFiles"/>, <see cref="PerfReport"/>, <see cref="EnginePerfMeasurement"/>) are private to this
/// test project and are tested by <see cref="EnginePerformanceReportTests"/>, which runs with every normal test run.
/// </para>
/// </remarks>
[Trait("Category", "Perf")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class EnginePerformanceTests
{
	private const int WARMUPS = 3;

	private const int REPETITIONS = 20;

	private const int MAX_LISTED_FAILURES = 10;

	/// <summary>
	/// Runs one launch: the conformance pass over the curated fixtures, benchmark X and benchmark R, the launch file, and the report over all launch files of the report directory.
	/// </summary>
	[Fact(Explicit = true)]
	public void Launch_OverTheCuratedFixtures_WritesTheLaunchFileAndTheReport()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		int launchIndex = PerfFiles.ParseLaunch(Environment.GetEnvironmentVariable(PerfFiles.LAUNCH_VARIABLE));
		string commit = PerfFiles.ParseCommit(Environment.GetEnvironmentVariable(PerfFiles.COMMIT_VARIABLE));
		string directory = PerfFiles.ResolveReportDirectory(Environment.GetEnvironmentVariable(PerfFiles.REPORT_DIRECTORY_VARIABLE));
		bool fromReader = PerfFiles.ParseReaderInput(Environment.GetEnvironmentVariable(PerfFiles.INPUT_VARIABLE));
		ConformanceBundle bundle = new();
		IReadOnlyList<ConformanceFixture> fixtures = FixtureEnumerator.Enumerate(ConformanceLocations.CuratedFixturesDirectory);
		Assert.NotEmpty(fixtures);

		// Act
		RequireConformance(bundle, fixtures, cancellationToken);
		(List<EnginePerfMeasurement.ExtractionCase> extractionCases, List<EnginePerfMeasurement.ReadingCase> readingCases) = PrepareCases(bundle, fixtures);
		string startedUtc = DateTimeOffset.UtcNow.ToString("u", CultureInfo.InvariantCulture);
		string loadBefore = PerfStatistics.ReadLoadAverage();
		IReadOnlyList<PerfItem> extraction = EnginePerfMeasurement.MeasureExtraction(extractionCases, WARMUPS, REPETITIONS, fromReader, cancellationToken);
		IReadOnlyList<PerfItem> reading = EnginePerfMeasurement.MeasureReading(readingCases, WARMUPS, REPETITIONS);
		string loadAfter = PerfStatistics.ReadLoadAverage();
		PerfLaunch launch = new(
			launchIndex,
			startedUtc,
			commit,
			EnginePerfMeasurement.DescribeRuntime(),
			EnginePerfMeasurement.DescribeOperatingSystem(),
			Environment.ProcessorCount,
			EnginePerfMeasurement.DescribeBuild(),
			EnginePerfMeasurement.DescribeSettings() + (fromReader ? "; extraction input TextReader" : string.Empty),
			loadBefore,
			loadAfter,
			WARMUPS,
			REPETITIONS,
			extraction,
			reading);
		string launchPath = PerfFiles.WriteLaunch(directory, launch);
		PerfSummary summary = PerfReport.Summarize(PerfFiles.ReadLaunches(directory));
		string report = PerfFiles.WriteReport(directory, summary);
		TestContext.Current.TestOutputHelper?.WriteLine(report);
		TestContext.Current.SendDiagnosticMessage("Engine performance launch " + launchIndex.ToString(CultureInfo.InvariantCulture) + " written to " + launchPath + "; report " + Path.Combine(directory, PerfFiles.REPORT_FILE));

		// Assert
		Assert.Equal(fixtures.Count, extraction.Count);
		Assert.Equal(extractionCases.Count, summary.Extraction.Items.Count);
		Assert.NotEmpty(reading);
		Assert.Equal(readingCases.Count, summary.Reading.Items.Count);
		Assert.True(File.Exists(launchPath));
		Assert.True(File.Exists(Path.Combine(directory, PerfFiles.REPORT_FILE)));
		Assert.Contains(summary.Launches, existing => existing.Launch == launchIndex && string.Equals(existing.Commit, commit, StringComparison.Ordinal));
	}

	private static void RequireConformance(ConformanceBundle bundle, IReadOnlyList<ConformanceFixture> fixtures, CancellationToken cancellationToken)
	{
		List<string> failures = [];
		foreach (ConformanceFixture fixture in fixtures)
		{
			string? failure = FixtureRunner.Run(bundle.LibraryFor(fixture), fixture, cancellationToken);
			if (failure is not null)
			{
				failures.Add(failure);
			}
		}

		if (failures.Count > 0)
		{
			Assert.Fail(string.Create(CultureInfo.InvariantCulture, $"{failures.Count} of {fixtures.Count} curated fixtures did not reproduce their expected records, so nothing was measured: ") + string.Join(" | ", failures.Take(MAX_LISTED_FAILURES)));
		}
	}

	private static (List<EnginePerfMeasurement.ExtractionCase> Extraction, List<EnginePerfMeasurement.ReadingCase> Reading) PrepareCases(ConformanceBundle bundle, IReadOnlyList<ConformanceFixture> fixtures)
	{
		List<EnginePerfMeasurement.ExtractionCase> extractionCases = [];
		SortedSet<string> templateNames = new(StringComparer.Ordinal);
		foreach (ConformanceFixture fixture in fixtures)
		{
			LibraryLookup? lookup = bundle.Find(fixture.Platform, fixture.Command);
			Assert.NotNull(lookup);
			Assert.NotNull(lookup.Set);
			extractionCases.Add(new EnginePerfMeasurement.ExtractionCase(fixture.Id, lookup.Set, Utf8Text.ReadAllText(fixture.RawPath)));
			templateNames.UnionWith(lookup.Entry.TemplateNames);
		}

		Func<string, string?> source = bundle.Source;
		List<EnginePerfMeasurement.ReadingCase> readingCases = [];
		foreach (string name in templateNames)
		{
			string? text = source(name);
			Assert.NotNull(text);
			readingCases.Add(new EnginePerfMeasurement.ReadingCase(name, text));
		}

		return (extractionCases, readingCases);
	}
}
