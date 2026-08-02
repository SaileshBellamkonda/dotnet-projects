// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.JmesPath.Internal;

/// <summary>
/// Specifies what a token of a JMESPath expression is.
/// </summary>
internal enum TokenKind
{
	/// <summary>The end of the expression.</summary>
	End = 0,

	/// <summary>An unquoted identifier.</summary>
	Identifier,

	/// <summary>A quoted identifier, <c>"name"</c>.</summary>
	QuotedIdentifier,

	/// <summary>A raw string, <c>'text'</c>.</summary>
	RawString,

	/// <summary>A JSON literal between backticks.</summary>
	Literal,

	/// <summary>An integer, with its sign when a hyphen touches the digits.</summary>
	Number,

	/// <summary>A variable, <c>$name</c>.</summary>
	Variable,

	/// <summary><c>$</c></summary>
	Root,

	/// <summary><c>@</c></summary>
	Current,

	/// <summary><c>.</c></summary>
	Dot,

	/// <summary><c>,</c></summary>
	Comma,

	/// <summary><c>:</c></summary>
	Colon,

	/// <summary><c>*</c>, a wildcard or a multiplication by its position.</summary>
	Star,

	/// <summary><c>&amp;</c></summary>
	Ampersand,

	/// <summary><c>&amp;&amp;</c></summary>
	And,

	/// <summary><c>|</c></summary>
	Pipe,

	/// <summary><c>||</c></summary>
	Or,

	/// <summary><c>!</c></summary>
	Not,

	/// <summary><c>=</c>, which binds a variable.</summary>
	Assign,

	/// <summary><c>==</c></summary>
	Equal,

	/// <summary><c>!=</c></summary>
	NotEqual,

	/// <summary><c>&lt;</c></summary>
	Less,

	/// <summary><c>&lt;=</c></summary>
	LessOrEqual,

	/// <summary><c>&gt;</c></summary>
	Greater,

	/// <summary><c>&gt;=</c></summary>
	GreaterOrEqual,

	/// <summary><c>+</c></summary>
	Plus,

	/// <summary><c>-</c> or the minus sign U+2212.</summary>
	Minus,

	/// <summary>The multiplication sign U+00D7.</summary>
	Multiply,

	/// <summary><c>/</c> or the division sign U+00F7.</summary>
	Divide,

	/// <summary><c>//</c></summary>
	IntegerDivide,

	/// <summary><c>%</c></summary>
	Modulo,

	/// <summary><c>[</c></summary>
	LeftBracket,

	/// <summary><c>]</c></summary>
	RightBracket,

	/// <summary><c>[?</c></summary>
	Filter,

	/// <summary><c>[]</c></summary>
	Flatten,

	/// <summary><c>{</c></summary>
	LeftBrace,

	/// <summary><c>}</c></summary>
	RightBrace,

	/// <summary><c>(</c></summary>
	LeftParen,

	/// <summary><c>)</c></summary>
	RightParen,
}
