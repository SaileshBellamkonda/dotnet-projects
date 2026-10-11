// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.RunTime;

/// <summary>
/// Aggregates the launches of the throughput test and writes them as text.
/// </summary>
/// <remarks>
/// <para>
/// The figures of a benchmark are computed launch by launch (the sum of the medians of the items, the throughput, the allocation in KiB and per decoded character) and then reduced across the launches to the median with the smallest and the largest value.
/// A launch is one process invocation, so the state of the JIT compiler and of the heap is the same for every launch and the spread between launches shows how noisy the host is.
/// </para>
/// <para>
/// Every number is written with the invariant culture, and every line ends with a line feed, so reports taken on different machines can be compared as text.
/// </para>
/// </remarks>
internal static class PerfReport
{
	/// <summary>The number of launches that a complete measurement has.</summary>
	internal const int PLANNED_LAUNCHES = 5;

	/// <summary>The description of a build whose assemblies were compiled with the optimizer on.</summary>
	internal const string OPTIMIZED_BUILD = "optimized";

	/// <summary>The description of a build with an assembly that was compiled without the optimizer.</summary>
	internal const string UNOPTIMIZED_BUILD = "not optimized";

	private const double MILLISECONDS_PER_SECOND = 1000.0;
	private const double KIBIBYTE = 1024.0;

	/// <summary>Reduces the launches to the figures of the report.</summary>
	/// <param name="launches">The launches; at least one, all over the same fixtures and templates.</param>
	/// <returns>The summary, with the launches in the order of their index.</returns>
	/// <exception cref="ArgumentException"><paramref name="launches"/> is empty.</exception>
	/// <exception cref="InvalidDataException">The launches are over different fixtures or templates.</exception>
	internal static PerfSummary Summarize(IReadOnlyList<PerfLaunch> launches)
	{
		ArgumentNullException.ThrowIfNull(launches);
		if (launches.Count == 0)
		{
			throw new ArgumentException("A report needs at least one launch.", nameof(launches));
		}

		List<PerfLaunch> ordered = [.. launches.OrderBy(static launch => launch.Launch)];
		PerfBenchmarkSummary extraction = SummarizeBenchmark("extraction", [.. ordered.Select(static launch => launch.Extraction)]);
		PerfBenchmarkSummary reading = SummarizeBenchmark("reading", [.. ordered.Select(static launch => launch.Reading)]);
		return new PerfSummary(ordered, extraction, reading, FindWarnings(ordered));
	}

	/// <summary>Formats the summary as Markdown.</summary>
	/// <param name="summary">The summary.</param>
	/// <returns>The report text.</returns>
	internal static string FormatMarkdown(PerfSummary summary)
	{
		ArgumentNullException.ThrowIfNull(summary);

		PerfLaunch first = summary.Launches[0];
		StringBuilder text = new();
		Line(text, "# Engine throughput and allocation report");
		Line(text);
		Line(text, string.Create(CultureInfo.InvariantCulture, $"Launches: {summary.Launches.Count} of {PLANNED_LAUNCHES} planned (launch {IndicesOf(summary.Launches)}). Each launch is a separate process invocation. Every figure below is the median over the launches, followed by the smallest and the largest value of any launch."));
		Line(text);
		if (summary.Warnings.Count > 0)
		{
			Line(text, "**Warnings**");
			Line(text);
			foreach (string warning in summary.Warnings)
			{
				Line(text, "- " + warning);
			}

			Line(text);
		}

		Line(text, "## Environment");
		Line(text);
		Line(text, "| item | value |");
		Line(text, "|---|---|");
		Line(text, "| commit | " + Distinct(summary.Launches, static launch => launch.Commit, ", ") + " |");
		Line(text, "| runtime | " + Distinct(summary.Launches, static launch => launch.Runtime, "; ") + " |");
		Line(text, "| operating system | " + Distinct(summary.Launches, static launch => launch.OperatingSystem, "; ") + " |");
		Line(text, "| logical CPUs | " + Distinct(summary.Launches, static launch => launch.Processors.ToString(CultureInfo.InvariantCulture), "; ") + " |");
		Line(text, "| build | " + Distinct(summary.Launches, static launch => launch.Build, "; ") + " |");
		Line(text, "| runtime settings | " + Distinct(summary.Launches, static launch => launch.Settings, " / ") + " |");
		Line(text, "| warm-up passes per launch | " + Distinct(summary.Launches, static launch => launch.Warmups.ToString(CultureInfo.InvariantCulture), "; ") + " |");
		Line(text, "| timed repetitions per launch | " + Distinct(summary.Launches, static launch => launch.Repetitions.ToString(CultureInfo.InvariantCulture), "; ") + " |");
		Line(text);
		Line(text, "## Launches");
		Line(text);
		Line(text, "| launch | started (UTC) | commit | load average before | load average after | X sum of medians (ms) | R sum of medians (ms) |");
		Line(text, "|---|---|---|---|---|---|---|");
		foreach (PerfLaunch launch in summary.Launches)
		{
			string extractionSum = launch.Extraction.Sum(static item => item.MedianMilliseconds).ToString("F3", CultureInfo.InvariantCulture);
			string readingSum = launch.Reading.Sum(static item => item.MedianMilliseconds).ToString("F3", CultureInfo.InvariantCulture);
			Line(text, string.Create(CultureInfo.InvariantCulture, $"| {launch.Launch} | {launch.StartedUtc} | {launch.Commit} | {launch.LoadBefore} | {launch.LoadAfter} | {extractionSum} | {readingSum} |"));
		}

		Line(text);
		Line(text, "The load averages are the values of 1, 5 and 15 minutes that the kernel reports, read just before and just after the measured part of the launch.");
		Line(text);
		Line(text, "## Method");
		Line(text);
		Line(text, "Every launch first runs an untimed conformance pass over all curated fixtures and stops before measuring when a fixture does not reproduce its expected records. It then runs the warm-up passes over all items, then the timed repetitions, round-robin over the items.");
		Line(text, "The time of an item is the median over the timed repetitions of one call; the sum of medians adds the items. The allocation of an item is what the thread allocated during one more call after the timed repetitions.");
		Line(text, "Throughput is the decoded characters of the input text (extraction) or of the template text (reading) per second of the sum of medians. Characters are UTF-16 code units after decoding, not bytes.");
		Line(text);
		AppendBenchmark(text, "## Benchmark X: extraction of the curated fixtures", "fixtures", "Each repetition runs `TemplateSet.Extract` once for every curated fixture, on the decoded text, through the template set of its catalog entry. The catalog lookup, the compilation of the templates, the reading of the files and the comparison with the expected records are outside the timing.", summary.Extraction, includeRecords: true);
		AppendBenchmark(text, "## Benchmark R: reading of the templates", "templates", "Each repetition runs `TextExtractTemplate.Parse` once for every distinct template that the fixtures reach, with the default options and without the cache of the template library. Reading the template file is outside the timing.", summary.Reading, includeRecords: false);
		return text.ToString();
	}

	/// <summary>Formats the items of the extraction benchmark as comma-separated values.</summary>
	/// <param name="summary">The summary.</param>
	/// <returns>The table: a header and one row per fixture, with the median over the launches of the median time, the smallest time of any launch, and the median allocation.</returns>
	internal static string FormatFixturesCsv(PerfSummary summary)
	{
		ArgumentNullException.ThrowIfNull(summary);

		StringBuilder text = new();
		Line(text, "fixture,decoded_chars,lines_read,records,median_ms,min_ms,allocated_bytes");
		foreach (PerfItem item in summary.Extraction.Items)
		{
			Line(text, string.Create(CultureInfo.InvariantCulture, $"{Csv(item.Name)},{item.Chars},{item.Lines},{item.Records},{item.MedianMilliseconds:F4},{item.MinimumMilliseconds:F4},{item.AllocatedBytes}"));
		}

		return text.ToString();
	}

	/// <summary>Formats the items of the reading benchmark as comma-separated values.</summary>
	/// <param name="summary">The summary.</param>
	/// <returns>The table: a header and one row per template, with the median over the launches of the median time, the smallest time of any launch, and the median allocation.</returns>
	internal static string FormatTemplatesCsv(PerfSummary summary)
	{
		ArgumentNullException.ThrowIfNull(summary);

		StringBuilder text = new();
		Line(text, "template,decoded_chars,lines,median_ms,min_ms,allocated_bytes");
		foreach (PerfItem item in summary.Reading.Items)
		{
			Line(text, string.Create(CultureInfo.InvariantCulture, $"{Csv(item.Name)},{item.Chars},{item.Lines},{item.MedianMilliseconds:F4},{item.MinimumMilliseconds:F4},{item.AllocatedBytes}"));
		}

		return text.ToString();
	}

	private static PerfBenchmarkSummary SummarizeBenchmark(string benchmark, IReadOnlyList<IReadOnlyList<PerfItem>> perLaunch)
	{
		IReadOnlyList<PerfItem> first = perLaunch[0];
		foreach (IReadOnlyList<PerfItem> items in perLaunch)
		{
			RequireSameItems(benchmark, first, items);
		}

		long chars = first.Sum(static item => (long)item.Chars);
		List<double> sums = [];
		List<double> throughputs = [];
		List<double> kibibytes = [];
		List<double> bytesPerChar = [];
		foreach (IReadOnlyList<PerfItem> items in perLaunch)
		{
			double sum = items.Sum(static item => item.MedianMilliseconds);
			long bytes = items.Sum(static item => item.AllocatedBytes);
			sums.Add(sum);
			throughputs.Add(sum > 0 ? chars / (sum * MILLISECONDS_PER_SECOND) : 0);
			kibibytes.Add(bytes / KIBIBYTE);
			bytesPerChar.Add(chars > 0 ? (double)bytes / chars : 0);
		}

		List<PerfItem> medians = [];
		for (int index = 0; index < first.Count; index++)
		{
			List<double> times = [.. perLaunch.Select(items => items[index].MedianMilliseconds)];
			List<double> minimums = [.. perLaunch.Select(items => items[index].MinimumMilliseconds)];
			List<double> allocations = [.. perLaunch.Select(items => (double)items[index].AllocatedBytes)];
			PerfItem reference = first[index];
			medians.Add(new PerfItem(reference.Name, reference.Chars, reference.Lines, reference.Records, PerfStatistics.Median(times), minimums.Min(), (long)Math.Round(PerfStatistics.Median(allocations))));
		}

		return new PerfBenchmarkSummary(
			chars,
			PerfStatistics.RangeOf(sums),
			PerfStatistics.RangeOf(throughputs),
			PerfStatistics.RangeOf(kibibytes),
			PerfStatistics.RangeOf(bytesPerChar),
			medians);
	}

	private static void RequireSameItems(string benchmark, IReadOnlyList<PerfItem> expected, IReadOnlyList<PerfItem> actual)
	{
		if (actual.Count != expected.Count)
		{
			throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture, $"The launches of the {benchmark} benchmark are not over the same items: one has {expected.Count} and another {actual.Count}."));
		}

		for (int index = 0; index < expected.Count; index++)
		{
			if (!string.Equals(expected[index].Name, actual[index].Name, StringComparison.Ordinal) || expected[index].Chars != actual[index].Chars)
			{
				throw new InvalidDataException("The launches of the " + benchmark + " benchmark are not over the same items: '" + expected[index].Name + "' and '" + actual[index].Name + "' are at the same place.");
			}
		}
	}

	private static List<string> FindWarnings(List<PerfLaunch> launches)
	{
		List<string> warnings = [];
		string indices = IndicesOf(launches);
		if (launches.Count < PLANNED_LAUNCHES)
		{
			warnings.Add(string.Create(CultureInfo.InvariantCulture, $"{launches.Count} of {PLANNED_LAUNCHES} planned launches are present (launch {indices}): the figures are not the median of {PLANNED_LAUNCHES} launches."));
		}
		else if (launches.Count > PLANNED_LAUNCHES)
		{
			warnings.Add(string.Create(CultureInfo.InvariantCulture, $"{launches.Count} launches are present where {PLANNED_LAUNCHES} are planned (launch {indices}): files of an earlier measurement may be mixed in."));
		}
		else if (!launches.Select(static launch => launch.Launch).SequenceEqual(Enumerable.Range(1, PLANNED_LAUNCHES)))
		{
			warnings.Add(string.Create(CultureInfo.InvariantCulture, $"The launches are numbered {indices}, not 1 to {PLANNED_LAUNCHES}: files of an earlier measurement may be mixed in."));
		}

		List<string> withoutCommit = [.. launches.Where(static launch => string.Equals(launch.Commit, PerfFiles.UNKNOWN_COMMIT, StringComparison.Ordinal)).Select(static launch => launch.Launch.ToString(CultureInfo.InvariantCulture))];
		if (withoutCommit.Count > 0)
		{
			warnings.Add("No commit is recorded for launch " + string.Join(", ", withoutCommit) + ": " + PerfFiles.COMMIT_VARIABLE + " was not set, so the figures cannot be tied to a build.");
		}

		List<string> commits = [.. launches.Select(static launch => launch.Commit).Distinct(StringComparer.Ordinal)];
		if (commits.Count > 1)
		{
			warnings.Add("The launches were taken at different commits: " + string.Join(", ", commits) + ".");
		}

		List<string> unoptimized = [.. launches.Where(static launch => !string.Equals(launch.Build, OPTIMIZED_BUILD, StringComparison.Ordinal)).Select(static launch => launch.Launch.ToString(CultureInfo.InvariantCulture))];
		if (unoptimized.Count > 0)
		{
			warnings.Add("Launch " + string.Join(", ", unoptimized) + " ran without the optimizer: the figures say nothing about a release build.");
		}

		List<string> differing = [];
		AddIfDiffers(differing, "runtime", launches, static launch => launch.Runtime);
		AddIfDiffers(differing, "operating system", launches, static launch => launch.OperatingSystem);
		AddIfDiffers(differing, "logical CPUs", launches, static launch => launch.Processors.ToString(CultureInfo.InvariantCulture));
		AddIfDiffers(differing, "runtime settings", launches, static launch => launch.Settings);
		AddIfDiffers(differing, "warm-up passes", launches, static launch => launch.Warmups.ToString(CultureInfo.InvariantCulture));
		AddIfDiffers(differing, "timed repetitions", launches, static launch => launch.Repetitions.ToString(CultureInfo.InvariantCulture));
		if (differing.Count > 0)
		{
			warnings.Add("The launches differ in: " + string.Join(", ", differing) + ".");
		}

		return warnings;
	}

	private static void AddIfDiffers(List<string> differing, string name, List<PerfLaunch> launches, Func<PerfLaunch, string> selector)
	{
		if (launches.Select(selector).Distinct(StringComparer.Ordinal).Skip(1).Any())
		{
			differing.Add(name);
		}
	}

	private static string IndicesOf(IReadOnlyList<PerfLaunch> launches)
	{
		return string.Join(", ", launches.Select(static launch => launch.Launch.ToString(CultureInfo.InvariantCulture)));
	}

	private static string Distinct(IReadOnlyList<PerfLaunch> launches, Func<PerfLaunch, string> selector, string separator)
	{
		return string.Join(separator, launches.Select(selector).Distinct(StringComparer.Ordinal));
	}

	private static void AppendBenchmark(StringBuilder text, string heading, string items, string description, PerfBenchmarkSummary benchmark, bool includeRecords)
	{
		long lines = benchmark.Items.Sum(static item => item.Lines);
		long records = benchmark.Items.Sum(static item => item.Records);
		string corpus = string.Create(CultureInfo.InvariantCulture, $"Corpus: {benchmark.Items.Count:N0} {items}, {benchmark.Chars:N0} decoded characters, {lines:N0} lines");
		Line(text, heading);
		Line(text);
		Line(text, description);
		Line(text);
		Line(text, includeRecords ? string.Create(CultureInfo.InvariantCulture, $"{corpus}, {records:N0} records.") : corpus + ".");
		Line(text);
		Line(text, "| metric | median of launches | minimum | maximum |");
		Line(text, "|---|---|---|---|");
		AppendRow(text, "sum of medians (ms)", benchmark.SumOfMedians, "F3");
		AppendRow(text, "throughput (million decoded chars per second)", benchmark.Throughput, "F3");
		AppendRow(text, "allocated (KiB)", benchmark.AllocatedKibibytes, "F1");
		AppendRow(text, "allocated bytes per decoded char", benchmark.BytesPerChar, "F3");
		Line(text);
	}

	private static void AppendRow(StringBuilder text, string metric, PerfRange range, string format)
	{
		Line(text, "| " + metric + " | " + range.Median.ToString(format, CultureInfo.InvariantCulture) + " | " + range.Minimum.ToString(format, CultureInfo.InvariantCulture) + " | " + range.Maximum.ToString(format, CultureInfo.InvariantCulture) + " |");
	}

	private static string Csv(string value)
	{
		return value.AsSpan().IndexOfAny(',', '"') >= 0 || value.Contains('\n', StringComparison.Ordinal) ? "\"" + value.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"" : value;
	}

	private static void Line(StringBuilder text, string line = "")
	{
		_ = text.Append(line).Append('\n');
	}
}
