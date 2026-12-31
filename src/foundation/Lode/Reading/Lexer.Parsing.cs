// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Diagnostics;

namespace GoldBull.Lode.Reading;

/// <content>What a parser asks of the lexer beyond its tokens.</content>
internal ref partial struct Lexer
{
	/// <summary>Gets the bytes of a token.</summary>
	/// <param name="token">The token.</param>
	/// <returns>The bytes from its start to its end.</returns>
	public readonly ReadOnlySpan<byte> Raw(Token token)
		=> _input[token.Start.Offset..token.End];

	/// <summary>Gets the position after a token that stands on one line.</summary>
	/// <param name="token">The token.</param>
	/// <returns>The position.</returns>
	public readonly TextPosition After(Token token)
		=> new(token.Start.Line, token.Start.Column + Encoding.UTF8.GetCharCount(Raw(token)), token.End);

	/// <summary>Gets the text of the documentation comments before a token.</summary>
	/// <param name="token">The token.</param>
	/// <returns>
	/// The lines without <c>///</c> and one space after it, joined by line feeds, or <see langword="null"/> when there is
	/// no documentation comment.
	/// </returns>
	public readonly string? GetDocumentation(Token token)
	{
		if (token.DocumentationLength == 0)
		{
			return null;
		}

		StringBuilder documentation = new();
		ReadOnlySpan<byte> block = _input.Slice(token.DocumentationStart, token.DocumentationLength);
		foreach (Range range in block.Split((byte)'\n'))
		{
			ReadOnlySpan<byte> line = block[range].TrimStart(" \t"u8).TrimEnd((byte)'\r');
			if (!line.StartsWith("///"u8) || line.StartsWith("////"u8))
			{
				continue;
			}

			line = line[3..];
			if (documentation.Length > 0)
			{
				documentation.Append('\n');
			}

			documentation.Append(Encoding.UTF8.GetString(line.StartsWith(" "u8) ? line[1..] : line));
		}

		return documentation.ToString();
	}

	/// <summary>Reads the next word of a directive line, after spaces and tabs.</summary>
	/// <param name="at">Where the word starts.</param>
	/// <returns>The printable ASCII characters up to a space or a comment; empty when none stands there.</returns>
	public ReadOnlySpan<byte> ReadDirectiveWord(out TextPosition at)
	{
		at = SkipBlanks();
		int start = _offset;
		while (!_failed && Peek(0) is > 0x20 and < 0x7F && !(Peek(0) == '/' && Peek(1) is (byte)'/' or (byte)'*'))
		{
			Advance(1);
		}

		return _input[start.._offset];
	}

	/// <summary>Skips spaces and tabs.</summary>
	/// <returns>The position after them.</returns>
	public TextPosition SkipBlanks()
	{
		while (Peek(0) is (byte)' ' or (byte)'\t')
		{
			Advance(1);
		}

		return Position;
	}

	/// <summary>Makes a diagnostic at a position of the document.</summary>
	/// <param name="code">A constant of <see cref="DiagnosticCodes"/>.</param>
	/// <param name="at">The position.</param>
	/// <param name="values">The values of the placeholders of the message.</param>
	/// <returns>The diagnostic with its excerpt.</returns>
	public readonly LodeDiagnostic Report(string code, TextPosition at, params ReadOnlySpan<string> values)
		=> DiagnosticFactory.Create(code, at.Line, at.Column, at.Offset, Excerpt(_input, at.Offset), _diagnostics.Source, values);
}
