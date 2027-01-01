// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Model;

/// <summary>
/// The outcome of parsing the text of a literal or of a tag argument.
/// </summary>
internal enum LiteralStatus
{
	/// <summary>The text is a value.</summary>
	Valid = 0,

	/// <summary>The text does not have the form.</summary>
	Malformed = 1,

	/// <summary>The form is right and names a date, time or timestamp that does not exist.</summary>
	Nonexistent = 2,

	/// <summary>A duration is not a whole number of 100 nanosecond ticks.</summary>
	NotWholeTicks = 3,

	/// <summary>A duration does not fit a signed 64 bit tick count.</summary>
	OutOfRange = 4,
}
