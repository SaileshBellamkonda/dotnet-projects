// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.RunTime;

/// <summary>
/// The median, the smallest and the largest of one figure over the launches of a measurement.
/// </summary>
/// <param name="Median">The median over the launches; for an even number of launches the mean of the two middle values.</param>
/// <param name="Minimum">The smallest value of any launch.</param>
/// <param name="Maximum">The largest value of any launch.</param>
internal readonly record struct PerfRange(double Median, double Minimum, double Maximum);
