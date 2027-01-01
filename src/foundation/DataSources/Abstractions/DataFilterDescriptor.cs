// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DataSources;

/// <summary>Describes a field a query can filter on.</summary>
public sealed record DataFilterDescriptor
{
	/// <summary>Gets the name of the field.</summary>
	/// <value>A stable identifier.</value>
	public required string Field { get; init; }

	/// <summary>Gets the name shown to users.</summary>
	/// <value>A display name.</value>
	public required string Title { get; init; }

	/// <summary>Gets the operators the field accepts.</summary>
	/// <value>At least one operator.</value>
	public required IReadOnlyList<DataFilterOperator> Operators { get; init; }

	/// <summary>Gets the values a filter may use.</summary>
	/// <value>Empty when any text is accepted.</value>
	public IReadOnlyList<string> AllowedValues { get; init; } = [];

	/// <summary>Gets whether a query has to filter on the field.</summary>
	/// <value><see langword="false"/> by default.</value>
	public bool IsRequired { get; init; }
}
