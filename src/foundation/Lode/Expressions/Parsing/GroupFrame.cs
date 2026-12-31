// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Diagnostics;
using GoldBull.Lode.Model;
using GoldBull.Lode.Reading;

namespace GoldBull.Lode.Expressions.Parsing;

/// <summary>
/// A parenthesized expression.
/// </summary>
/// <param name="document">What the parts are given to.</param>
/// <param name="operators">The count of the outermost expression.</param>
internal sealed class GroupFrame(DocumentParser document, OperatorCount operators) : SyntaxFrame
{
	private bool _read;
	private TextPosition _open;
	private TextPosition _content;

	/// <summary>Gets where the group ends.</summary>
	/// <value>The offset of the byte after <c>)</c>, once the frame has returned.</value>
	public int End { get; private set; }

	/// <inheritdoc/>
	public override void Run(ref Parser parser)
	{
		if (!_read)
		{
			if (parser.CheckDepth(Depth, parser.Token.Start))
			{
				_read = true;
				_open = parser.Token.Start;
				parser.Advance();
				_content = parser.Token.Start;
				parser.Push(new ExpressionParser(document, operators) { Depth = Depth + 1 });
			}
		}
		else if (parser.Token.Kind == TokenKind.RightParenthesis)
		{
			if (parser.Value is LodeDeferred part)
			{
				part.Groups++;
				part.Begin = _content;
				part.ExpressionStart = _open;
			}

			End = parser.Token.End;
			parser.Advance();
			parser.Return(parser.Value);
		}
		else
		{
			parser.Expected("')'");
		}
	}
}
