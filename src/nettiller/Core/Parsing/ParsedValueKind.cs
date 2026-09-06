// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Parsing;

/// <summary>
/// Specifies which typed form a <see cref="ParsedValue"/> holds.
/// </summary>
/// <remarks>
/// <para>
/// A parser that declares a type for a column reports one <see cref="ParsedValue"/> for the column in every record. The kind says what the value of that record is: a number, a flag, the canonical text of a
/// type that has no number (an address, a hardware address, a duration), or <see cref="None"/> when the record has no typed value for the column (the cell is empty or its text is not valid for the type). The
/// default of <see cref="ParsedValue"/> is <see cref="None"/>.
/// </para>
/// </remarks>
public enum ParsedValueKind
{
	/// <summary>
	/// The column is typed and the record has no typed value for it: the cell is empty, or its text is not valid for the type. The text that the parser captured is still in
	/// <see cref="ParsedRecord.Values"/>.
	/// </summary>
	None = 0,

	/// <summary>
	/// The value is the canonical text of a typed value that has no number or flag, for example an address, a hardware address or a duration.
	/// </summary>
	Text = 1,

	/// <summary>
	/// The value is a signed 64-bit integer.
	/// </summary>
	[SuppressMessage("Naming", "CA1720:Identifier contains type name", Justification = "The member names the typed form of a value, an integer; the name is part of the public contract of the typed values.")]
	Integer = 2,

	/// <summary>
	/// The value is an unsigned 64-bit integer (an unsigned integer, or a count of bytes).
	/// </summary>
	UnsignedInteger = 3,

	/// <summary>
	/// The value is a Boolean.
	/// </summary>
	Boolean = 4,
}
