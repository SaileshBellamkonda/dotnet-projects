// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DataSources;

/// <summary>How a filter compares a field with its values.</summary>
public enum DataFilterOperator
{
	/// <summary>The field equals the value.</summary>
	Equals = 0,

	/// <summary>The field equals one of the values.</summary>
	In = 1,

	/// <summary>The field starts with the value.</summary>
	StartsWith = 2,
}
