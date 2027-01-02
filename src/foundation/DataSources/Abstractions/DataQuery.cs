// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DataSources;

/// <summary>A read of one dataset. All filters apply together; a query holds no nested condition and no expression.</summary>
public sealed record DataQuery
{
	/// <summary>Gets the identifier of the dataset.</summary>
	/// <value>A dataset of the catalog.</value>
	public required string Dataset { get; init; }

	/// <summary>Gets the scope to read.</summary>
	/// <value><see langword="null"/> for the source default.</value>
	public string? Scope { get; init; }

	/// <summary>Gets the time range.</summary>
	/// <value><see langword="null"/> when the query has none.</value>
	public DataTimeRange? TimeRange { get; init; }

	/// <summary>Gets the filters, combined with AND.</summary>
	/// <value>Empty for no filter.</value>
	public IReadOnlyList<DataFilter> Filters { get; init; } = [];

	/// <summary>Gets the fields to group by.</summary>
	/// <value>Empty for the default of the dataset.</value>
	public IReadOnlyList<string> GroupBy { get; init; } = [];

	/// <summary>Gets the measures to return.</summary>
	/// <value>Empty for the default of the dataset.</value>
	public IReadOnlyList<string> Measures { get; init; } = [];

	/// <summary>Gets the sort order.</summary>
	/// <value><see langword="null"/> for the order of the dataset.</value>
	public DataSort? Sort { get; init; }

	/// <summary>Gets the largest number of rows to return.</summary>
	/// <value><see langword="null"/> for the limit of the dataset.</value>
	public int? Limit { get; init; }

	/// <summary>Gets the width of the intervals of a series.</summary>
	/// <value><see langword="null"/> for the width the source picks.</value>
	public TimeSpan? Bucket { get; init; }
}
