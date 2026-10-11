// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.RunTime;

/// <summary>
/// One measured unit of a benchmark of the throughput test: a curated fixture of the extraction benchmark, or a template of the reading benchmark.
/// </summary>
/// <param name="Name">The name of the unit: the fixture identifier <c>platform/command_directory/name</c>, or the template name.</param>
/// <param name="Chars">The number of decoded UTF-16 characters of the input text (extraction) or of the template text (reading); bytes are not counted because some inputs are not ASCII.</param>
/// <param name="Lines">The lines the engine read in one extraction, or the lines of the template text.</param>
/// <param name="Records">The records one extraction emitted; zero for a template.</param>
/// <param name="MedianMilliseconds">The median, over the timed repetitions, of the time of one call in milliseconds.</param>
/// <param name="MinimumMilliseconds">The shortest time of one call in milliseconds.</param>
/// <param name="AllocatedBytes">The bytes the current thread allocated during one call, measured once after the timed repetitions.</param>
internal sealed record PerfItem(string Name, int Chars, long Lines, long Records, double MedianMilliseconds, double MinimumMilliseconds, long AllocatedBytes);
