// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DataSources;

/// <summary>A half-open range of time: it holds its start and not its end.</summary>
public sealed record DataTimeRange
{
	/// <summary>Initializes a new instance of the <see cref="DataTimeRange"/> class.</summary>
	/// <param name="from">The start, which the range holds.</param>
	/// <param name="to">The end, which the range does not hold; after <paramref name="from"/>.</param>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="to"/> is not after <paramref name="from"/>.</exception>
	public DataTimeRange(DateTimeOffset from, DateTimeOffset to)
	{
		ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(to, from);
		From = from;
		To = to;
	}

	/// <summary>Gets the start.</summary>
	/// <value>The first instant of the range.</value>
	public DateTimeOffset From { get; }

	/// <summary>Gets the end.</summary>
	/// <value>The first instant after the range.</value>
	public DateTimeOffset To { get; }
}
