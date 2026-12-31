// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DataSources;

/// <summary>What a data source offers the current user.</summary>
public sealed record DataCatalog
{
	/// <summary>Gets the datasets.</summary>
	/// <value>Empty when the status is not <see cref="DataStatus.Ok"/>.</value>
	public IReadOnlyList<DatasetDescriptor> Datasets { get; init; } = [];

	/// <summary>Gets the starter dashboards.</summary>
	/// <value>Empty when the source offers none.</value>
	public IReadOnlyList<DataTemplate> Templates { get; init; } = [];

	/// <summary>Gets whether the catalog could be read.</summary>
	/// <value><see cref="DataStatus.Ok"/> by default.</value>
	public DataStatus Status { get; init; } = DataStatus.Ok;
}
