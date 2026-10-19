// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DTFx.Activities.Data;

/// <summary>
/// A <see cref="DbColumn"/> that only carries the name of a column of a canned result set.
/// </summary>
internal sealed class CapturingDbColumn : DbColumn
{
	/// <summary>
	/// Initializes a new instance of the <see cref="CapturingDbColumn"/> class.
	/// </summary>
	/// <param name="name">The column name.</param>
	public CapturingDbColumn(string name) => ColumnName = name;
}
