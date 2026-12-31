// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Reading;

/// <summary>
/// One token of a document.
/// </summary>
/// <param name="Kind">The kind.</param>
/// <param name="Start">Where the token starts.</param>
/// <param name="End">The offset after the token.</param>
/// <param name="SpaceBefore">Whether whitespace, a comment or a line ending precedes the token.</param>
/// <param name="LineBreakBefore">Whether a line ending, also one inside a block comment, precedes the token.</param>
/// <param name="ByteLength">The UTF-8 length of the text of an identifier, directive name or string.</param>
/// <param name="Value">The value of a literal, or the <see cref="TextRange"/> of a string.</param>
internal readonly record struct Token(
	TokenKind Kind,
	TextPosition Start,
	int End,
	bool SpaceBefore,
	bool LineBreakBefore,
	int ByteLength = 0,
	object? Value = null)
{
	/// <summary>Gets the offset of the first documentation comment before the token.</summary>
	/// <value>The offset in bytes; meaningful only when <see cref="DocumentationLength"/> is not zero.</value>
	public int DocumentationStart { get; init; }

	/// <summary>Gets the bytes from the first to the last documentation comment before the token.</summary>
	/// <value><c>0</c> without a documentation comment.</value>
	public int DocumentationLength { get; init; }

	/// <summary>Gets the value of a literal.</summary>
	/// <typeparam name="T">The type that the kind of the token gives the value.</typeparam>
	/// <returns>The value.</returns>
	/// <exception cref="InvalidOperationException">Thrown when the token has no value.</exception>
	public T Literal<T>()
		=> (T)(Value ?? throw new InvalidOperationException("The token has no value."));
}
