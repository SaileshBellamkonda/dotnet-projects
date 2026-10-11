// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.RunTime;

/// <summary>
/// Everything one launch of the throughput test measured, and the environment it ran in. One launch is one process invocation; the record is stored as one JSON file per launch and read back by the aggregation.
/// </summary>
/// <param name="Launch">The one-based index of the launch.</param>
/// <param name="StartedUtc">The moment the measurement started, as a universal sortable date and time.</param>
/// <param name="Commit">The commit that was built, as the caller named it, or <c>unknown</c>.</param>
/// <param name="Runtime">The description of the runtime.</param>
/// <param name="OperatingSystem">The description of the operating system.</param>
/// <param name="Processors">The number of logical processors.</param>
/// <param name="Build">Whether the engine and the harness assemblies were built with the optimizer on: <c>optimized</c> or <c>not optimized</c>.</param>
/// <param name="Settings">The garbage collector mode, the tiered-compilation settings of the runtime configuration and the <c>DOTNET_</c> variables that are set.</param>
/// <param name="LoadBefore">The load average (1, 5 and 15 minutes) just before the measurement, or <c>n/a</c>.</param>
/// <param name="LoadAfter">The load average just after the measurement, or <c>n/a</c>.</param>
/// <param name="Warmups">The warm-up passes over all items before the timed repetitions.</param>
/// <param name="Repetitions">The timed repetitions of every item.</param>
/// <param name="Extraction">The items of the extraction benchmark, one per curated fixture.</param>
/// <param name="Reading">The items of the reading benchmark, one per distinct template the fixtures reach.</param>
internal sealed record PerfLaunch(
	int Launch,
	string StartedUtc,
	string Commit,
	string Runtime,
	string OperatingSystem,
	int Processors,
	string Build,
	string Settings,
	string LoadBefore,
	string LoadAfter,
	int Warmups,
	int Repetitions,
	IReadOnlyList<PerfItem> Extraction,
	IReadOnlyList<PerfItem> Reading);
