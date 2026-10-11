// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.RunTime;

/// <summary>
/// The figures of one benchmark over all launches: each figure is computed per launch first and then reduced to its median, minimum and maximum.
/// </summary>
/// <param name="Chars">The decoded characters of all items; the same in every launch.</param>
/// <param name="SumOfMedians">The sum, over the items, of the median time of one call, in milliseconds.</param>
/// <param name="Throughput">The decoded characters per second of the sum of medians, in millions.</param>
/// <param name="AllocatedKibibytes">The bytes allocated by one call of every item, in KiB.</param>
/// <param name="BytesPerChar">The allocated bytes per decoded character.</param>
/// <param name="Items">The items with the median of their times and of their allocations over the launches and the smallest time of any launch.</param>
internal sealed record PerfBenchmarkSummary(
	long Chars,
	PerfRange SumOfMedians,
	PerfRange Throughput,
	PerfRange AllocatedKibibytes,
	PerfRange BytesPerChar,
	IReadOnlyList<PerfItem> Items);
