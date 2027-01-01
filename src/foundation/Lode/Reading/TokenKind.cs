// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Reading;

/// <summary>
/// The kind of a <see cref="Token"/>.
/// </summary>
internal enum TokenKind
{
	/// <summary>The end of the document.</summary>
	EndOfInput = 0,

	/// <summary>A diagnostic was reported; the lexer returns nothing else after it.</summary>
	Error,

	/// <summary>The <c>{</c> character.</summary>
	LeftBrace,

	/// <summary>The <c>}</c> character.</summary>
	RightBrace,

	/// <summary>The <c>[</c> character.</summary>
	LeftBracket,

	/// <summary>The <c>]</c> character.</summary>
	RightBracket,

	/// <summary>The <c>(</c> character.</summary>
	LeftParenthesis,

	/// <summary>The <c>)</c> character.</summary>
	RightParenthesis,

	/// <summary>The <c>:</c> character.</summary>
	Colon,

	/// <summary>The <c>,</c> character.</summary>
	Comma,

	/// <summary>The <c>;</c> character.</summary>
	Semicolon,

	/// <summary>A single <c>.</c>.</summary>
	Dot,

	/// <summary>The <c>@</c> of a tag.</summary>
	At,

	/// <summary>The <c>/-</c> that removes an entry.</summary>
	Removal,

	/// <summary>A <c>%</c> with the name of a directive.</summary>
	Directive,

	/// <summary>An operator of the full profile.</summary>
	Operator,

	/// <summary>An identifier, reserved words included.</summary>
	Identifier,

	/// <summary>A quoted string.</summary>
	QuotedString,

	/// <summary>A raw string.</summary>
	RawString,

	/// <summary>A multi-line string.</summary>
	MultilineString,

	/// <summary>An interpolated string of the full profile.</summary>
	TemplateString,

	/// <summary>An integer literal; the value is a <see cref="System.Numerics.BigInteger"/>.</summary>
	Integer,

	/// <summary>A number with a fraction or exponent; the value is its normalized text.</summary>
	Number,

	/// <summary>A duration literal; the value is a <see cref="TimeSpan"/>.</summary>
	Duration,

	/// <summary>A date literal; the value is a <see cref="DateOnly"/>.</summary>
	Date,

	/// <summary>A time literal; the value is a <see cref="TimeOnly"/>.</summary>
	Time,

	/// <summary>A timestamp literal; the value is a <see cref="DateTimeOffset"/>.</summary>
	Timestamp,

	/// <summary>A base64 or hexadecimal literal; the value is its octets.</summary>
	Bytes,
}
