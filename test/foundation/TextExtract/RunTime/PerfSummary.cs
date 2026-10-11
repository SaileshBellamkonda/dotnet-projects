// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.RunTime;

/// <summary>
/// The aggregate of the launches of a measurement: the figures of both benchmarks, and the reasons the figures may not be comparable with another measurement.
/// </summary>
/// <param name="Launches">The launches, in the order of their index.</param>
/// <param name="Extraction">The figures of the extraction benchmark.</param>
/// <param name="Reading">The figures of the reading benchmark.</param>
/// <param name="Warnings">The warnings: a launch count other than the planned one, launches taken at different commits or in different environments, or a build without the optimizer; empty when there is none.</param>
internal sealed record PerfSummary(
	IReadOnlyList<PerfLaunch> Launches,
	PerfBenchmarkSummary Extraction,
	PerfBenchmarkSummary Reading,
	IReadOnlyList<string> Warnings);
