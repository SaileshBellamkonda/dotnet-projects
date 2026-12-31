// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DataSources;

/// <summary>The shape of the result of a dataset.</summary>
public enum DataShape
{
	/// <summary>One value.</summary>
	Scalar = 0,

	/// <summary>Values over time.</summary>
	Series = 1,

	/// <summary>Values by category.</summary>
	Categories = 2,

	/// <summary>Rows and columns.</summary>
	Table = 3,
}
