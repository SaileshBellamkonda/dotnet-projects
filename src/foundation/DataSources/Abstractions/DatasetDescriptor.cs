// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DataSources;

/// <summary>Describes one dataset: what a query of it may ask and what it returns.</summary>
public sealed record DatasetDescriptor
{
	/// <summary>Gets the identifier that queries and definitions name.</summary>
	/// <value>Such as <c>instances.byStatus</c>.</value>
	public required string Id { get; init; }

	/// <summary>Gets the name shown to users.</summary>
	/// <value>A display name.</value>
	public required string Title { get; init; }

	/// <summary>Gets the shape of the result.</summary>
	/// <value>One of the shapes.</value>
	public required DataShape Shape { get; init; }

	/// <summary>Gets the fields a result can have.</summary>
	/// <value>At least one field.</value>
	public required IReadOnlyList<DataField> Fields { get; init; }

	/// <summary>Gets the fields a query can filter on.</summary>
	/// <value>Empty when the dataset takes no filter.</value>
	public IReadOnlyList<DataFilterDescriptor> Filters { get; init; } = [];

	/// <summary>Gets the fields a query can group by.</summary>
	/// <value>Empty when grouping cannot be chosen.</value>
	public IReadOnlyList<string> GroupBy { get; init; } = [];

	/// <summary>Gets the measures a query can ask for.</summary>
	/// <value>Empty when the measures cannot be chosen.</value>
	public IReadOnlyList<string> Measures { get; init; } = [];

	/// <summary>Gets the largest number of rows a query returns.</summary>
	/// <value>A positive number.</value>
	public required int MaximumRows { get; init; }

	/// <summary>Gets the longest time range of a query.</summary>
	/// <value><see langword="null"/> when the dataset has no limit or takes no range.</value>
	public TimeSpan? MaximumTimeRange { get; init; }

	/// <summary>Gets the shortest interval at which the dataset may be read again.</summary>
	/// <value>A positive duration.</value>
	public required TimeSpan MinimumRefreshInterval { get; init; }
}
