// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DataSources;

/// <summary>One field of a dataset or column of a result.</summary>
public sealed record DataField
{
	/// <summary>Gets the name that filters and results use.</summary>
	/// <value>A stable identifier.</value>
	public required string Name { get; init; }

	/// <summary>Gets the name shown to users.</summary>
	/// <value>A display name.</value>
	public required string Title { get; init; }

	/// <summary>Gets the kind of the values.</summary>
	/// <value>The kind every non-empty cell of the field has.</value>
	public required DataValueType Type { get; init; }

	/// <summary>Gets what the field stands for.</summary>
	/// <value>One of the roles.</value>
	public required DataFieldRole Role { get; init; }
}
