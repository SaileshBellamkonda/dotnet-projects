// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.Reading;

/// <summary>
/// The kinds of token that the lexer finds on a line.
/// </summary>
internal enum TokenKind
{
	/// <summary>
	/// A maximal run of word characters: a keyword, a name, an option, an action or a number.
	/// </summary>
	Word,

	/// <summary>
	/// A pattern literal delimited by backticks.
	/// </summary>
	Pattern,

	/// <summary>
	/// A string literal delimited by double quotes.
	/// </summary>
	String,

	/// <summary>
	/// A comma between actions.
	/// </summary>
	Comma,
}
