// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DataSources;

/// <summary>The kind of a cell value.</summary>
[SuppressMessage("Naming", "CA1720:Identifiers should not contain type names", Justification = "The members name the kinds of value, so a type name is the right word.")]
public enum DataValueType
{
	/// <summary>No value.</summary>
	Empty = 0,

	/// <summary>A text.</summary>
	Text = 1,

	/// <summary>A whole number.</summary>
	Integer = 2,

	/// <summary>A finite floating-point number.</summary>
	Number = 3,

	/// <summary>True or false.</summary>
	Boolean = 4,

	/// <summary>A point in time.</summary>
	Instant = 5,

	/// <summary>A length of time.</summary>
	Duration = 6,
}
