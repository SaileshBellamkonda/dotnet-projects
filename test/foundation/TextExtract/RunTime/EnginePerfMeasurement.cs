// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections;
using System.Runtime;
using System.Runtime.InteropServices;

namespace GoldBull.TextExtract.RunTime;

/// <summary>
/// The measuring loops of the throughput test, and the description of the machine and the runtime it ran on.
/// </summary>
/// <remarks>
/// <para>
/// Both loops have the same shape: the warm-up passes over all items, a collection of the garbage, the timed repetitions round-robin over the items (one call timed with the high-resolution counter), and one more untimed call per item whose allocation is
/// read from the allocation counter of the thread. Nothing runs in parallel, so the counter is exact.
/// </para>
/// <para>
/// The result of a call is checked after its time is taken, so a call that failed is an error and not a fast measurement.
/// </para>
/// </remarks>
internal static class EnginePerfMeasurement
{
	private const string DOTNET_PREFIX = "DOTNET_";
	private const string COMPLUS_PREFIX = "COMPlus_";
	private const string RUNTIME_KEY_PREFIX = "System.Runtime.";

	private static readonly string[] _tieringKeys =
	[
		"System.Runtime.TieredCompilation",
		"System.Runtime.TieredCompilation.QuickJitForLoops",
		"System.Runtime.TieredPGO",
	];

	/// <summary>One call of the extraction benchmark.</summary>
	/// <param name="Name">The name of the fixture.</param>
	/// <param name="Set">The template set of the catalog entry of the fixture.</param>
	/// <param name="Input">The decoded text of the device output.</param>
	internal sealed record ExtractionCase(string Name, TemplateSet Set, string Input);

	/// <summary>One call of the reading benchmark.</summary>
	/// <param name="Name">The name of the template.</param>
	/// <param name="Text">The text of the template.</param>
	internal sealed record ReadingCase(string Name, string Text);

	/// <summary>Measures the extraction of every case.</summary>
	/// <param name="cases">The cases; every one must extract without an error.</param>
	/// <param name="warmups">The warm-up passes over all cases.</param>
	/// <param name="repetitions">The timed repetitions of every case; at least one.</param>
	/// <param name="fromReader">Whether every extraction reads a <see cref="StringReader"/> over the input instead of being handed the string. The reader is created inside the timed and counted call.</param>
	/// <param name="cancellationToken">The token that is passed to every extraction.</param>
	/// <returns>One item per case, in the order of the cases.</returns>
	/// <exception cref="InvalidOperationException">An extraction failed.</exception>
	internal static IReadOnlyList<PerfItem> MeasureExtraction(IReadOnlyList<ExtractionCase> cases, int warmups, int repetitions, bool fromReader, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(cases);
		ArgumentOutOfRangeException.ThrowIfNegative(warmups);
		ArgumentOutOfRangeException.ThrowIfLessThan(repetitions, 1);

		for (int pass = 0; pass < warmups; pass++)
		{
			foreach (ExtractionCase measured in cases)
			{
				RequireSuccess(measured, Extract(measured, fromReader, cancellationToken));
			}
		}

		CollectGarbage();
		double[][] timings = CreateTimings(cases.Count, repetitions);
		for (int repetition = 0; repetition < repetitions; repetition++)
		{
			for (int index = 0; index < cases.Count; index++)
			{
				ExtractionCase measured = cases[index];
				long started = Stopwatch.GetTimestamp();
				ExtractResult result = Extract(measured, fromReader, cancellationToken);
				long finished = Stopwatch.GetTimestamp();
				timings[index][repetition] = Stopwatch.GetElapsedTime(started, finished).TotalMilliseconds;
				RequireSuccess(measured, result);
			}
		}

		List<PerfItem> items = [];
		for (int index = 0; index < cases.Count; index++)
		{
			ExtractionCase measured = cases[index];
			long before = GC.GetAllocatedBytesForCurrentThread();
			ExtractResult result = Extract(measured, fromReader, cancellationToken);
			long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
			RequireSuccess(measured, result);
			items.Add(new PerfItem(measured.Name, measured.Input.Length, result.Statistics.LinesRead, result.Records.Count, PerfStatistics.Median(timings[index]), timings[index].Min(), allocated));
		}

		return items;
	}

	/// <summary>Measures the uncached reading of every template.</summary>
	/// <param name="cases">The cases; every template must parse without an error.</param>
	/// <param name="warmups">The warm-up passes over all cases.</param>
	/// <param name="repetitions">The timed repetitions of every case; at least one.</param>
	/// <returns>One item per case, in the order of the cases.</returns>
	/// <exception cref="InvalidOperationException">A template did not parse.</exception>
	internal static IReadOnlyList<PerfItem> MeasureReading(IReadOnlyList<ReadingCase> cases, int warmups, int repetitions)
	{
		ArgumentNullException.ThrowIfNull(cases);
		ArgumentOutOfRangeException.ThrowIfNegative(warmups);
		ArgumentOutOfRangeException.ThrowIfLessThan(repetitions, 1);

		for (int pass = 0; pass < warmups; pass++)
		{
			foreach (ReadingCase measured in cases)
			{
				RequireParsed(measured, TextExtractTemplate.Parse(measured.Text));
			}
		}

		CollectGarbage();
		double[][] timings = CreateTimings(cases.Count, repetitions);
		for (int repetition = 0; repetition < repetitions; repetition++)
		{
			for (int index = 0; index < cases.Count; index++)
			{
				ReadingCase measured = cases[index];
				long started = Stopwatch.GetTimestamp();
				TemplateParseResult result = TextExtractTemplate.Parse(measured.Text);
				long finished = Stopwatch.GetTimestamp();
				timings[index][repetition] = Stopwatch.GetElapsedTime(started, finished).TotalMilliseconds;
				RequireParsed(measured, result);
			}
		}

		List<PerfItem> items = [];
		for (int index = 0; index < cases.Count; index++)
		{
			ReadingCase measured = cases[index];
			long before = GC.GetAllocatedBytesForCurrentThread();
			TemplateParseResult result = TextExtractTemplate.Parse(measured.Text);
			long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
			RequireParsed(measured, result);
			items.Add(new PerfItem(measured.Name, measured.Text.Length, CountLines(measured.Text), 0, PerfStatistics.Median(timings[index]), timings[index].Min(), allocated));
		}

		return items;
	}

	/// <summary>Counts the lines of a text; a last line without a line feed counts.</summary>
	/// <param name="text">The text.</param>
	/// <returns>The number of lines; zero for the empty text.</returns>
	internal static long CountLines(string text)
	{
		ArgumentNullException.ThrowIfNull(text);

		long lines = text.AsSpan().Count('\n');
		return text.Length > 0 && text[^1] != '\n' ? lines + 1 : lines;
	}

	/// <summary>Tells whether the engine and the harness were built with the optimizer on.</summary>
	/// <returns><see cref="PerfReport.OPTIMIZED_BUILD"/>, or <see cref="PerfReport.UNOPTIMIZED_BUILD"/> when either assembly has the optimizer disabled.</returns>
	internal static string DescribeBuild()
	{
		return IsOptimized(typeof(TemplateSet).Assembly) && IsOptimized(typeof(EnginePerfMeasurement).Assembly) ? PerfReport.OPTIMIZED_BUILD : PerfReport.UNOPTIMIZED_BUILD;
	}

	/// <summary>Describes the settings of the runtime that change what a measurement means.</summary>
	/// <returns>The garbage collector mode and latency mode, the tiered-compilation settings of the runtime configuration, and the <c>DOTNET_</c> variables that are set, except those that hold a path.</returns>
	internal static string DescribeSettings()
	{
		List<string> parts =
		[
			GCSettings.IsServerGC ? "server GC" : "workstation GC",
			"GC latency mode " + GCSettings.LatencyMode.ToString(),
		];
		foreach (string key in _tieringKeys)
		{
			parts.Add(key[RUNTIME_KEY_PREFIX.Length..] + "=" + (AppContext.GetData(key)?.ToString() ?? "default"));
		}

		List<string> variables = [];
		foreach (DictionaryEntry variable in Environment.GetEnvironmentVariables())
		{
			string name = (string)variable.Key;
			string value = variable.Value as string ?? string.Empty;
			bool isRuntimeVariable = name.StartsWith(DOTNET_PREFIX, StringComparison.OrdinalIgnoreCase) || name.StartsWith(COMPLUS_PREFIX, StringComparison.OrdinalIgnoreCase);
			if (isRuntimeVariable && value.AsSpan().IndexOfAny('/', '\\') < 0)
			{
				variables.Add(name + "=" + value);
			}
		}

		variables.Sort(StringComparer.Ordinal);
		parts.AddRange(variables);
		return string.Join("; ", parts);
	}

	/// <summary>Describes the runtime that the test ran on.</summary>
	/// <returns>The framework description.</returns>
	internal static string DescribeRuntime()
	{
		return RuntimeInformation.FrameworkDescription;
	}

	/// <summary>Describes the operating system that the test ran on.</summary>
	/// <returns>The operating system description.</returns>
	internal static string DescribeOperatingSystem()
	{
		return RuntimeInformation.OSDescription;
	}

	private static ExtractResult Extract(ExtractionCase measured, bool fromReader, CancellationToken cancellationToken)
	{
		if (!fromReader)
		{
			return measured.Set.Extract(measured.Input, null, cancellationToken);
		}

		using StringReader reader = new(measured.Input);
		return measured.Set.Extract(reader, null, cancellationToken);
	}

	private static bool IsOptimized(Assembly assembly)
	{
		DebuggableAttribute? debuggable = assembly.GetCustomAttribute<DebuggableAttribute>();
		return debuggable is null || !debuggable.IsJITOptimizerDisabled;
	}

	private static double[][] CreateTimings(int cases, int repetitions)
	{
		double[][] timings = new double[cases][];
		for (int index = 0; index < cases; index++)
		{
			timings[index] = new double[repetitions];
		}

		return timings;
	}

	private static void CollectGarbage()
	{
		GC.Collect();
		GC.WaitForPendingFinalizers();
		GC.Collect();
	}

	private static void RequireSuccess(ExtractionCase measured, ExtractResult result)
	{
		if (!result.Succeeded)
		{
			throw new InvalidOperationException("The extraction of '" + measured.Name + "' failed, so its time is not a measurement.");
		}
	}

	private static void RequireParsed(ReadingCase measured, TemplateParseResult result)
	{
		if (!result.Succeeded)
		{
			throw new InvalidOperationException("The template '" + measured.Name + "' did not parse, so its time is not a measurement.");
		}
	}
}
