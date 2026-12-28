// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Utils.Csv;

/// <summary>Why <see cref="CsvReader"/> or <see cref="CsvWriter"/> refused a row.</summary>
public enum CsvError
{
	/// <summary>A quotation mark stands inside a field that does not start with one.</summary>
	UnexpectedQuote,

	/// <summary>A closing quotation mark is followed by something other than a delimiter or a line break.</summary>
	TextAfterClosingQuote,

	/// <summary>The input ends inside a quoted field.</summary>
	UnterminatedQuotedField,

	/// <summary>A field is longer than the limit.</summary>
	FieldTooLong,

	/// <summary>A row has more fields than the limit.</summary>
	TooManyFields,

	/// <summary>A row is longer than the limit.</summary>
	RowTooLong,

	/// <summary>There are more rows than the limit.</summary>
	TooManyRows,

	/// <summary>The content as a whole is longer than the limit.</summary>
	ContentTooLong,
}
