// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.Reading;

/// <summary>
/// One token of a line with its position.
/// </summary>
/// <param name="Kind">The kind of token.</param>
/// <param name="Column">The 1-based column of the first character, counted in UTF-16 code units.</param>
/// <param name="Length">The number of characters of the token as written, delimiters included.</param>
/// <param name="Text">
/// The decoded text: the word, the content of a pattern literal with doubled backticks reduced to one, the content of a
/// string literal with its escapes resolved, or the comma.
/// </param>
internal readonly record struct Token(TokenKind Kind, int Column, int Length, string Text)
{
	/// <summary>
	/// Gets the column just after the token.
	/// </summary>
	internal int EndColumn => Column + Length;

	/// <summary>
	/// Determines whether the token is the given word.
	/// </summary>
	/// <param name="word">The word to compare with, case-sensitively.</param>
	/// <returns><see langword="true"/> when the token is a word with exactly that text.</returns>
	internal bool IsWord(string word) => Kind == TokenKind.Word && string.Equals(Text, word, StringComparison.Ordinal);

	/// <summary>
	/// Gets the token as it was written in the line.
	/// </summary>
	/// <param name="line">The line the token was read from.</param>
	/// <returns>The characters of the token, delimiters included.</returns>
	internal string GetRaw(string line) => line.Substring(Column - 1, Length);
}
